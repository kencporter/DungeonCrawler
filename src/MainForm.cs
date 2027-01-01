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
    CreateScreen? creating, draft;      // the draft survives going back
    bool starting;              // choosing between the ready-made party and a new one
    BattleView? battle;
    TrainView? training;
    LevelEditor? editor;        // while this is open, any game being played is only a test
    string notice = "";
    Overlay overlay;
    bool sure;                  // loading from the menu has to be chosen twice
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
        Icon = GameIcon();
        ClientSize = StartSize(System.Windows.Forms.Screen.FromPoint(Cursor.Position).WorkingArea.Size);
        MinimumSize = new Size(900, 640);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = ResizeRedraw = true;
        timer.Tick += (_, _) => Step();
        timer.Start();
    }

    public static Icon GameIcon() => new(typeof(MainForm).Assembly.GetManifestResourceStream("icon.ico")!);

    /// <summary>Big enough to read on a large screen, but never more than nine tenths of a small one.</summary>
    public static Size StartSize(Size screen)
    {
        double scale = Math.Min(1, Math.Min(screen.Width * 0.9 / 2560, screen.Height * 0.9 / 1600));
        return new Size((int)(2560 * scale), (int)(1600 * scale));
    }

    public static Camera CameraFor(Game g) => new(g.X + 0.5, g.Y + 0.5, (int)g.Facing * Math.PI / 2);

    double Now => clock.Elapsed.TotalSeconds;
    bool Moving => started >= 0;

    void Play(Game g)
    {
        (game, creating, starting, overlay, started, queued, notice, battle) = (g, null, false, Overlay.None, -1, Keys.None, "", null);
        from = to = CameraFor(g);
    }

    void StartNew(List<Character> party)
    {
        try { SaveGame.KeepBackup(savePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Play(Game.Begin(levels, party));
        draft = null;
    }

    void Continue()
    {
        try { var save = SaveGame.Read(savePath); Play(new Game(levels, save.Party, save)); }
        catch (Exception e) { notice = $"That save can't be opened: {e.Message}"; }
    }

    bool Save()
    {
        if (game == null || editor != null) return true;
        if (game.Battle is { Outcome: not Outcome.None }) SettleBattle();
        try { game.Save().Write(savePath); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { game.Say($"Saving failed: {e.Message}"); return false; }
    }

    void ShowSheet(int who)
    {
        overlay = who < 0 || (overlay == Overlay.Sheet && who == member) ? Overlay.None : Overlay.Sheet;
        if (who >= 0) member = who;
    }

    /// <summary>Moves someone in the marching order. An open sheet stays with the same person.</summary>
    void March(int who, int by)
    {
        if (game == null || !game.March(who, by)) return;
        if (member == who) member += by; else if (member == who + by) member = who;
    }

    void OpenMenu() => (overlay, sure, notice) = (Overlay.Menu, false, "");

    void MenuKey(Keys key)
    {
        bool wasSure = sure;
        (sure, notice) = (false, "");
        switch (key)
        {
            case Keys.Escape: overlay = Overlay.None; break;
            case Keys.S when game!.Battle == null: if (Save()) game.Say("Game saved."); overlay = Overlay.None; break;
            case Keys.L when File.Exists(savePath):
                if (!wasSure) sure = true;
                else { Continue(); if (notice == "") game!.Say("You pick up where you last saved."); }
                break;
            case Keys.T: overlay = Overlay.None; if (Save()) (game, battle) = (null, null); break;
        }
    }

    void ShowLog() => overlay = overlay == Overlay.Log ? Overlay.None : Overlay.Log;

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (game == null || (game.Battle == null && overlay != Overlay.Log)) return;
        screen.Scroll(Math.Sign(e.Delta) * 3, game);
        Invalidate();
    }

    void Step()
    {
        if (game?.Battle != null) { RunBattle(); return; }
        if (Moving && Now - started >= MoveTime)
        {
            started = -1;
            from = to;
            var key = queued;
            queued = Keys.None;
            if (key != Keys.None) GameKey(key);
            Invalidate();
        }
        else if (Moving || (++tick % 4 == 0 && creating == null && (editor == null || game != null))) Invalidate();      // idle frames only flicker the torches
    }

    void RunBattle()
    {
        // Let the step that led here finish first.
        if (Moving && Now - started < MoveTime) { Invalidate(); return; }
        (started, queued, from) = (-1, Keys.None, to);
        if (overlay == Overlay.Menu) { if (++tick % 4 == 0) Invalidate(); return; }     // the fight waits
        if (battle == null || !battle.For(game!.Battle)) { battle = new BattleView(game!); overlay = Overlay.None; }
        if (battle.Tick(Now)) SettleBattle();
        if (++tick % 2 == 0) Invalidate();
    }

    void SettleBattle()
    {
        game!.FinishBattle();
        battle = null;
        from = to = CameraFor(game);
    }

    bool Editing => editor != null && game == null && creating == null;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        battle?.Hover(e.Location);
        if (!Editing) return;
        editor!.MouseMove(e.Location);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!Editing) return;
        editor!.MouseUp(e.Location, e.Button);
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        bool used = creating != null ? creating.Key(key) : editor != null && game == null ? editor.Key(key) : game != null ? QueueOrPlay(key) : TitleKey(key);
        if (used) Invalidate();
        return used || base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (creating != null) creating.Type(e.KeyChar);
        else if (editor != null && game == null) editor.Type(e.KeyChar);
        else return;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Editing && !spots.Any(s => s.Area.Contains(e.Location))) { editor!.MouseDown(e.Location, e.Button); Invalidate(); return; }
        if (e.Button != MouseButtons.Left) return;
        battle?.Hover(e.Location);
        foreach (var (area, click) in spots)
            if (area.Contains(e.Location)) { click(); Invalidate(); return; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (editor != null && e.CloseReason == CloseReason.UserClosing && !MayLeaveEditor()) { e.Cancel = true; return; }
        if (!Save() && e.CloseReason == CloseReason.UserClosing)
            e.Cancel = MessageBox.Show("Your game couldn't be saved. Close anyway?", Text, MessageBoxButtons.YesNo) == DialogResult.No;
        base.OnFormClosing(e);
    }

    void NewGame() => (starting, notice) = (true, "");
    void PlayReadyMade() => StartNew(Party.ReadyMade());
    void CreateParty() => creating = draft ??= new CreateScreen(StartNew, () => creating = null);

    void OpenEditor()
    {
        try { editor = new LevelEditor(levels, Path.Combine(Path.GetDirectoryName(savePath)!, "..", "level-backups"), () => { if (MayLeaveEditor()) editor = null; }, TestLevel); notice = ""; }
        catch (Exception e) { notice = $"The levels can't be opened: {e.Message}"; }
    }

    bool MayLeaveEditor() => !editor!.Changed || MessageBox.Show(this, "Save your changes to the levels?", Text, MessageBoxButtons.YesNoCancel) switch
    {
        DialogResult.Yes => editor.Save(),
        DialogResult.No => true,
        _ => false
    };

    /// <summary>Walks a rested copy of the player's party (or the ready-made one) around levels being edited. Nothing is saved.</summary>
    void TestLevel(List<Level> copies, int depth, (int X, int Y)? at, bool monsters)
    {
        List<Character> party;
        try { party = SaveGame.Read(savePath).Party; }
        catch (Exception) { party = Party.ReadyMade(); }
        foreach (var c in party) c.Recover();
        if (!monsters) foreach (var l in copies) l.StartPacks.Clear();
        foreach (var l in copies) l.ResetPacks();
        Play(Game.At(copies, party, depth, at));
    }

    bool TitleKey(Keys key)
    {
        if (starting)
        {
            if (key == Keys.Enter) PlayReadyMade();
            else if (key == Keys.C) CreateParty();
            else if (key == Keys.Escape) starting = false;
            else return false;
            return true;
        }
        switch (key)
        {
            case Keys.N: NewGame(); return true;
            case Keys.L: OpenEditor(); return true;
            case Keys.C or Keys.Enter when File.Exists(savePath): Continue(); return true;
            case Keys.Enter: NewGame(); return true;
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
        if (overlay == Overlay.Menu) { MenuKey(key); return true; }
        // Leaving a test walk goes back to the editor. There is nothing to save.
        if (editor != null && key == Keys.Escape && overlay == Overlay.None) { game = null; battle = null; return true; }
        if (game.Battle != null)
        {
            if (key == Keys.Escape && battle is not { Aiming: true }) { OpenMenu(); return true; }
            return battle?.Key(key) ?? true;
        }
        int number = key is >= Keys.D1 and <= Keys.D4 ? key - Keys.D1 : key is >= Keys.NumPad1 and <= Keys.NumPad4 ? key - Keys.NumPad1 : -1;
        switch (key)
        {
            case Keys.M: overlay = overlay == Overlay.Map ? Overlay.None : Overlay.Map; return true;
            case Keys.L: ShowLog(); return true;
            case Keys.C: ShowSheet(member); return true;
            case Keys.Escape:
                if (overlay != Overlay.None) overlay = Overlay.None; else OpenMenu();
                return true;
        }
        if (key == Keys.T && game.InTown)
        {
            // Each visit is a fresh start: points spent before can't be taken back.
            (overlay, training) = overlay == Overlay.Train ? (Overlay.None, null) : (Overlay.Train, new TrainView(game));
            return true;
        }
        if (overlay == Overlay.Train)
        {
            if (number >= 0) { member = number; return true; }
            return training!.Key(key, member);
        }
        if (key == Keys.B && game.InTown) { overlay = overlay == Overlay.Shop ? Overlay.None : Overlay.Shop; return true; }
        if (overlay is Overlay.Sheet or Overlay.Shop)
        {
            if (number >= 0) member = number;
            else if (key == (Keys.Shift | Keys.Left)) March(member, -1);
            else if (key == (Keys.Shift | Keys.Right)) March(member, 1);
            else if (key == Keys.Left) member = (member + Party.Size - 1) % Party.Size;
            else if (key == Keys.Right) member = (member + 1) % Party.Size;
            else return false;
            return true;
        }
        if (number >= 0) { game.PassTorch(number); return true; }
        if (game.InTown)
        {
            switch (key)
            {
                case Keys.R: game.Rest(); return true;
                case Keys.V: game.Revive(); return true;
                case Keys.Enter: game.LeaveTown(); from = to = CameraFor(game); return true;
                default: return false;
            }
        }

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
            case Keys.X: game.Wait(); break;
            case Keys.G: game.AttackFromHere(); break;
            case Keys.H: game.Hide(); break;
            default: return false;
        }
        to = CameraFor(game);
        if (turn != 0) from = to with { Angle = to.Angle - turn };
        if (game.Depth != depth) from = to;
        if (game.Battle != null && turn == 0) from = to;
        if (from != to) started = Now;
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        using var ui = new Ui(e.Graphics, ClientSize);
        if (creating != null) creating.Draw(ui);
        else if (Editing) editor!.Draw(ui);
        else if (game == null && starting) StartScreen.Draw(ui, File.Exists(savePath), PlayReadyMade, CreateParty, () => starting = false);
        else if (game == null) DrawTitle(ui, screen, backdrop, Now, File.Exists(savePath), notice, NewGame, Continue, OpenEditor);
        else
        {
            var cam = to;
            if (Moving)
            {
                double t = Math.Clamp((Now - started) / MoveTime, 0, 1);
                cam = new Camera(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Angle + (to.Angle - from.Angle) * t,
                    strafing ? 0.4 * Math.Abs(1 - 2 * t) : 0.4);    // slip through the middle of doorways
            }
            screen.Draw(ui, game, cam, Now, overlay, member, game.Battle == null ? ShowSheet : _ => { }, battle, ShowLog, key => GameKey(key), March, training);
            if (overlay == Overlay.Menu) MenuView.Draw(ui, game.Battle != null, File.Exists(savePath) ? File.GetLastWriteTime(savePath) : null, sure, notice, MenuKey);
        }
        spots = ui.Spots;
    }

    public static void DrawTitle(Ui ui, Screen screen, Game backdrop, double time, bool canContinue, string notice, Action newParty, Action resume, Action edit)
    {
        int w = ui.Size.Width, h = ui.Size.Height;
        screen.DrawView(ui.G, new Rectangle(0, 0, w, h), backdrop, CameraFor(backdrop), time);
        using var shade = new SolidBrush(Color.FromArgb(165, 10, 9, 12));
        ui.G.FillRectangle(shade, 0, 0, w, h);
        using var big = new Font("Georgia", h / 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        ui.Centre("Dungeon Crawler", big, ui.Gold, new RectangleF(0, h * 0.2f, w, h * 0.16f));
        float bw = ui.Body.Size * 18, bh = ui.Body.Height * 2, x = (w - bw) / 2, y = h * 0.48f;
        if (canContinue) { ui.Button("Continue (C)", new RectangleF(x, y, bw, bh), resume); y += bh + ui.Pad; }
        ui.Button("New game (N)", new RectangleF(x, y, bw, bh), newParty); y += bh + ui.Pad;
        ui.Button("Level editor (L)", new RectangleF(x, y, bw, bh), edit);
        ui.Centre(notice, ui.Body, ui.Ink, new RectangleF(0, y + bh + ui.Pad, w, bh));
    }
}
