using System.Diagnostics;

namespace DungeonCrawler;

/// <summary>The window: decides which screen is showing, passes on input, and animates movement.</summary>
sealed class MainForm : Form
{
    const double MoveTime = 0.2;
    readonly string levels, savePath;
    readonly Screen screen = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    readonly Game backdrop;
    List<(RectangleF Area, Action Click)> spots = [];

    Game? game;                 // null on the title and creation screens
    CreateScreen? creating, draft;      // the draft survives going back to the title
    string notice = "";
    Overlay overlay;
    int member;

    Camera from, to;
    double started = -1;
    bool strafing;
    Keys queued;
    int tick;

    public MainForm(string levels, string savePath)
    {
        (this.levels, this.savePath) = (levels, savePath);
        backdrop = new Game(levels, Party.ReadyMade());
        Text = "Dungeon Crawler";
        ClientSize = new Size(1280, 800);
        MinimumSize = new Size(900, 640);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = ResizeRedraw = true;
        timer.Tick += (_, _) => Step();
        timer.Start();
    }

    public static Camera CameraFor(Game g) => new(g.X + 0.5, g.Y + 0.5, (int)g.Facing * Math.PI / 2);

    double Now => clock.Elapsed.TotalSeconds;
    bool Moving => started >= 0;

    void Play(Game g)
    {
        (game, creating, overlay, started, queued, notice) = (g, null, Overlay.None, -1, Keys.None, "");
        from = to = CameraFor(g);
    }

    void StartNew(List<Character> party)
    {
        try { SaveGame.KeepBackup(savePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Play(new Game(levels, party));
        draft = null;
    }

    void Continue()
    {
        try { var save = SaveGame.Read(savePath); Play(new Game(levels, save.Party, save)); }
        catch (Exception e) { notice = $"That save can't be opened: {e.Message}"; }
    }

    bool Save()
    {
        if (game == null) return true;
        try { game.Save().Write(savePath); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { game.Say($"Saving failed: {e.Message}"); return false; }
    }

    void ShowSheet(int who)
    {
        overlay = who < 0 || (overlay == Overlay.Sheet && who == member) ? Overlay.None : Overlay.Sheet;
        if (who >= 0) member = who;
    }

    void Step()
    {
        if (Moving && Now - started >= MoveTime)
        {
            started = -1;
            from = to;
            var key = queued;
            queued = Keys.None;
            if (key != Keys.None) GameKey(key);
            Invalidate();
        }
        else if (Moving || (++tick % 4 == 0 && creating == null)) Invalidate();      // idle frames only flicker the torches
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        bool used = creating != null ? creating.Key(key) : game != null ? QueueOrPlay(key) : TitleKey(key);
        if (used) Invalidate();
        return used || base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (creating == null) return;
        creating.Type(e.KeyChar);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        foreach (var (area, click) in spots)
            if (area.Contains(e.Location)) { click(); Invalidate(); return; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Save() && e.CloseReason == CloseReason.UserClosing)
            e.Cancel = MessageBox.Show("Your game couldn't be saved. Close anyway?", Text, MessageBoxButtons.YesNo) == DialogResult.No;
        base.OnFormClosing(e);
    }

    void NewParty() => creating = draft ??= new CreateScreen(StartNew, () => creating = null);

    bool TitleKey(Keys key)
    {
        switch (key)
        {
            case Keys.N: NewParty(); return true;
            case Keys.C or Keys.Enter when File.Exists(savePath): Continue(); return true;
            case Keys.Enter: NewParty(); return true;
            default: return false;
        }
    }

    bool QueueOrPlay(Keys key)
    {
        if (!Moving) return GameKey(key);
        queued = key;
        return true;
    }

    bool GameKey(Keys key)
    {
        if (game == null) return false;
        int number = key is >= Keys.D1 and <= Keys.D4 ? key - Keys.D1 : key is >= Keys.NumPad1 and <= Keys.NumPad4 ? key - Keys.NumPad1 : -1;
        switch (key)
        {
            case Keys.F5: if (Save()) game.Say("Game saved."); return true;
            case Keys.M: overlay = overlay == Overlay.Map ? Overlay.None : Overlay.Map; return true;
            case Keys.C: ShowSheet(member); return true;
            case Keys.Escape:
                if (overlay != Overlay.None) overlay = Overlay.None;
                else if (Save()) game = null;
                return true;
        }
        if (overlay == Overlay.Sheet)
        {
            if (number >= 0) member = number;
            else if (key == Keys.Left) member = (member + Party.Size - 1) % Party.Size;
            else if (key == Keys.Right) member = (member + 1) % Party.Size;
            else return false;
            return true;
        }
        if (number >= 0) { game.PassTorch(number); return true; }

        int depth = game.Depth;
        double turn = 0;
        strafing = false;
        switch (key)
        {
            case Keys.Up or Keys.W: game.Move(0); break;
            case Keys.Down or Keys.S: game.Move(2); break;
            case Keys.D: strafing = true; game.Move(1); break;
            case Keys.A: strafing = true; game.Move(3); break;
            case Keys.Left or Keys.Q: turn = -Math.PI / 2; game.Turn(-1); break;
            case Keys.Right or Keys.E: turn = Math.PI / 2; game.Turn(1); break;
            case Keys.Space: game.Use(); break;
            case Keys.F: game.Search(); break;
            case Keys.T: game.ToggleTorch(); break;
            default: return false;
        }
        to = CameraFor(game);
        if (turn != 0) from = to with { Angle = to.Angle - turn };
        if (game.Depth != depth) from = to;
        if (from != to) started = Now;
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        using var ui = new Ui(e.Graphics, ClientSize);
        if (creating != null) creating.Draw(ui);
        else if (game == null) DrawTitle(ui, screen, backdrop, Now, File.Exists(savePath), notice, NewParty, Continue);
        else
        {
            var cam = to;
            if (Moving)
            {
                double t = Math.Clamp((Now - started) / MoveTime, 0, 1);
                cam = new Camera(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Angle + (to.Angle - from.Angle) * t,
                    strafing ? 0.4 * Math.Abs(1 - 2 * t) : 0.4);    // slip through the middle of doorways
            }
            screen.Draw(ui, game, cam, Now, overlay, member, ShowSheet);
        }
        spots = ui.Spots;
    }

    public static void DrawTitle(Ui ui, Screen screen, Game backdrop, double time, bool canContinue, string notice, Action newParty, Action resume)
    {
        int w = ui.Size.Width, h = ui.Size.Height;
        screen.DrawView(ui.G, new Rectangle(0, 0, w, h), backdrop, CameraFor(backdrop), time);
        using var shade = new SolidBrush(Color.FromArgb(165, 10, 9, 12));
        ui.G.FillRectangle(shade, 0, 0, w, h);
        using var big = new Font("Georgia", h / 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        ui.Centre("Dungeon Crawler", big, ui.Gold, new RectangleF(0, h * 0.2f, w, h * 0.16f));
        float bw = ui.Body.Size * 18, bh = ui.Body.Height * 2, x = (w - bw) / 2, y = h * 0.48f;
        if (canContinue) { ui.Button("Continue (C)", new RectangleF(x, y, bw, bh), resume); y += bh + ui.Pad; }
        ui.Button("New party (N)", new RectangleF(x, y, bw, bh), newParty);
        ui.Centre(notice, ui.Body, ui.Ink, new RectangleF(0, y + bh + ui.Pad, w, bh));
    }
}
