namespace DungeonCrawler;

/// <summary>Run with --check [folder]: tests the rules and maps, and optionally saves screenshots.</summary>
static class Checks
{
    static int failures;
    static void Expect(bool ok, string what) { if (!ok) failures++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); }

    public static int Run(string levels, string? shots)
    {
        var g = new Game(levels);
        for (int i = 0; i < g.Levels.Count; i++) Expect(Unreachable(g.Levels[i]) == 0, $"level {i + 1}: every square can be reached");

        void Shot(string name, bool big = false)
        {
            if (shots == null) return;
            Directory.CreateDirectory(shots);
            using var bmp = new Bitmap(1280, 800);
            using (var gr = Graphics.FromImage(bmp)) new Screen().Draw(gr, bmp.Size, g, MainForm.CameraFor(g), 1, big);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }

        Shot("1-start");
        g.Move(0); Expect((g.X, g.Y, g.Turns) == (1, 7, 1), "a step moves one square and takes a turn");
        g.Turn(1); g.Turn(-1); Expect(g.Turns == 1, "turning is free");
        g.Move(0); Expect(g.Y == 7 && g.Ahead.IsOpen, "walking into a door opens it");
        Shot("2-door-open");
        g.Move(0); Expect(g.Y == 6, "then you can walk through");
        g.Move(0); Expect(g.Y == 6, "walls block you");
        Expect(g.TorchLeft == Game.TorchSteps - 3, "bumping a wall costs nothing; the torch burned 3 turns");

        void Place(int depth, int x, int y, Dir d) { (g.Depth, g.X, g.Y, g.Facing) = (depth, x, y, d); g.Turn(0); }
        Place(0, 5, 4, Dir.West); g.ToggleTorch(); Shot("3-dark-corridor-lit-hall");
        Place(0, 5, 5, Dir.South); Shot("4-dark");
        Expect(!g.Level[5, 7].Seen, "unlit squares stay off the map");
        g.ToggleTorch(); Shot("5-same-with-torch");
        Expect(g.Level[5, 7].Seen, "a torch reveals them");

        Place(0, 1, 2, Dir.North); Shot("6-secret-hidden");
        g.Move(0); Expect(g.Y == 2, "an unfound secret door acts as a wall");
        g.Search(); g.Move(0); g.Move(0); Expect(g.Y == 1, "searching finds it");

        Place(0, 5, 4, Dir.East); g.Move(0);
        Expect(g.Here.MagicDark && !g.Here.Seen, "magical darkness is never mapped");
        Shot("7-magic-dark");

        Place(0, 9, 1, Dir.North); Shot("8-stairs-down");
        g.Move(0); g.Move(0); Expect(g.Depth == 1 && g.Here.Stairs == -1, "stairs lead down to the matching stairs");
        g.Turn(2); g.Move(0); Expect(g.Depth == 0, "and back up");
        g.Move(0); Place(1, 6, 2, Dir.North); Shot("9-level-2"); Shot("10-full-map", true);

        while (g.Torches > 0) { if (!g.TorchLit) g.ToggleTorch(); g.Search(); }
        g.ToggleTorch(); Expect(!g.TorchLit, "torches run out");

        g = new Game(levels);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = new Renderer();
        for (int i = 0; i < 60; i++) r.Render(g, MainForm.CameraFor(g) with { Angle = i * 0.1 }, 1000, 660, 0);
        Console.WriteLine($"average frame: {sw.Elapsed.TotalMilliseconds / 60:0.0} ms");
        Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} FAILED");
        return failures;
    }

    static int Unreachable(Level l)
    {
        var seen = new HashSet<(int, int)>();
        var todo = new Stack<(int X, int Y)>([(l.Width - 1, 0)]);
        while (todo.TryPop(out var p))
        {
            if (!seen.Add(p)) continue;
            for (int d = 0; d < 4; d++)
                if (l[p.X, p.Y].Sides[d].Kind != EdgeKind.Wall) todo.Push((p.X + Dirs.Dx[d], p.Y + Dirs.Dy[d]));
        }
        return l.Width * l.Height - seen.Count;
    }
}
