using System.Diagnostics;

namespace DungeonCrawler;

/// <summary>The window: turns key presses into moves and animates between them.</summary>
sealed class MainForm : Form
{
    const double MoveTime = 0.2;
    readonly Game game;
    readonly Screen screen = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    Camera from, to;
    double started = -1;
    bool strafing, bigMap;
    Keys queued;
    int tick;

    public MainForm(Game game)
    {
        this.game = game;
        Text = "Dungeon Crawler";
        ClientSize = new Size(1280, 800);
        MinimumSize = new Size(800, 560);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = ResizeRedraw = true;
        from = to = CameraFor(game);
        timer.Tick += (_, _) => Step();
        timer.Start();
    }

    public static Camera CameraFor(Game g) => new(g.X + 0.5, g.Y + 0.5, (int)g.Facing * Math.PI / 2);

    double Now => clock.Elapsed.TotalSeconds;
    bool Moving => started >= 0;

    void Step()
    {
        if (Moving && Now - started >= MoveTime)
        {
            started = -1;
            from = to;
            var key = queued;
            queued = Keys.None;
            if (key != Keys.None) HandleKey(key);
            Invalidate();
        }
        else if (Moving || ++tick % 4 == 0) Invalidate();      // idle frames only flicker the torches
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Moving) { queued = keyData; return true; }
        return HandleKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
    }

    bool HandleKey(Keys key)
    {
        if (key == Keys.M || (key == Keys.Escape && bigMap)) { bigMap = !bigMap; Invalidate(); return true; }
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
        Invalidate();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var cam = to;
        if (Moving)
        {
            double t = Math.Clamp((Now - started) / MoveTime, 0, 1);
            cam = new Camera(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Angle + (to.Angle - from.Angle) * t,
                strafing ? 0.4 * Math.Abs(1 - 2 * t) : 0.4);    // slip through the middle of doorways
        }
        screen.Draw(e.Graphics, ClientSize, game, cam, Now, bigMap);
    }
}
