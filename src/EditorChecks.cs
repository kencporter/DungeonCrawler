namespace DungeonCrawler;

/// <summary>Tests the level editor on copies of the levels, using a pretend mouse.</summary>
static class EditorChecks
{
    public static void Run(string levels, Action<bool, string> expect, string? shots)
    {
        foreach (var f in Game.LevelFiles(levels))
        {
            var a = Level.Load(f);
            var b = Level.Parse(a.ToText().Split('\n'), "copy");
            expect(a.ToText() == b.ToText() && a.Capture().Map == b.Capture().Map && a.Capture().Edges == b.Capture().Edges && a.StartPacks.Count == b.StartPacks.Count,
                $"{Path.GetFileName(f)} survives being written and read back");
        }

        string folder = Path.Combine(Path.GetTempPath(), $"dc-editor-{Guid.NewGuid():N}"), backups = Path.Combine(folder, "backups");
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var f in Game.LevelFiles(levels)) File.Copy(f, Path.Combine(folder, Path.GetFileName(f)));
            int count = Game.LevelFiles(folder).Count;
            (List<Level> Levels, int Depth, (int, int)? At)? tested = null;
            var e = new LevelEditor(folder, backups, () => { }, (l, d, at, _) => tested = (l, d, at));
            using var bmp = new Bitmap(1280, 800);
            void Draw(string? name = null, Size? size = null)
            {
                using var target = new Bitmap(size?.Width ?? 1280, size?.Height ?? 800);
                using (var g = Graphics.FromImage(target)) using (var ui = new Ui(g, target.Size)) e.Draw(ui);
                if (shots != null && name != null) target.Save(Path.Combine(shots, name + ".png"));
            }
            void Click(double x, double y, MouseButtons b = MouseButtons.Left) { var p = e.PointOf(x, y); e.MouseDown(p, b); e.MouseUp(p, b); }
            void Drag(double x, double y, double tx, double ty, MouseButtons b = MouseButtons.Left)
            {
                e.MouseDown(e.PointOf(x, y), b);
                for (int i = 1; i <= 60; i++) e.MouseMove(e.PointOf(x + (tx - x) * i / 60, y + (ty - y) * i / 60));
                e.MouseUp(e.PointOf(tx, ty), b);
            }
            EdgeKind East(int x, int y) => e.Editing[x, y].Sides[(int)Dir.East].Kind;

            Draw("40-editor");
            expect(!e.Changed, "opening the editor changes nothing");
            string original = e.Editing.ToText();
            e.Key(Keys.D1); Click(1.95, 4.5);
            expect(East(1, 4) == EdgeKind.Wall && e.Changed, "a click between squares builds a wall");
            e.Key(Keys.D2); Click(2.05, 4.5);
            expect(East(1, 4) == EdgeKind.Door, "or turns it into a door, from either side");
            Click(1.95, 4.5, MouseButtons.Right);
            expect(East(1, 4) == EdgeKind.Open, "and a right-click opens it again");
            e.Key(Keys.Control | Keys.Z); expect(East(1, 4) == EdgeKind.Door, "undo steps back");
            e.Key(Keys.Control | Keys.Y); expect(East(1, 4) == EdgeKind.Open && !e.Changed, "redo steps forward");
            e.Key(Keys.D4); Click(0.02, 5.5);
            expect(e.Editing[0, 5].Sides[(int)Dir.West].Kind == EdgeKind.Wall, "the outer walls can't be opened");
            Click(4.5, 7.97);
            Click(0.5, 9.98); expect(e.Editing[0, 9].Stairs == -1, "nor can stairs on them be knocked out");
            e.Key(Keys.D3); Click(4.95, 0.5); expect(East(4, 0) == EdgeKind.Secret, "secret doors can be placed");

            // A new level, drawn from nothing.
            e.Key(Keys.PageDown); e.Key(Keys.PageDown);
            typeof(LevelEditor).GetMethod("NewLevel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(e, null);
            Draw();
            var blank = e.Editing;
            expect(blank.Width == 12 && Enumerable.Range(0, 144).All(i => Enumerable.Range(0, 4).All(d => blank[i % 12, i / 12].Sides[d].Kind == (blank.Contains(i % 12 + Dirs.Dx[d], i / 12 + Dirs.Dy[d]) ? EdgeKind.Open : EdgeKind.Wall))), "a new level is one open space");
            e.Key(Keys.D5); Drag(1.5, 1.5, 4.5, 3.5);
            expect(Enumerable.Range(1, 4).All(x => e.Editing[x, 1].Sides[0].Kind == EdgeKind.Wall && e.Editing[x, 3].Sides[2].Kind == EdgeKind.Wall) && East(4, 2) == EdgeKind.Wall && East(2, 2) == EdgeKind.Open, "dragging the room tool walls in a box");
            Draw();
            e.Key(Keys.D1); Drag(6.5, 6.02, 10.5, 6.02);
            expect(Enumerable.Range(6, 5).All(x => e.Editing[x, 6].Sides[0].Kind == EdgeKind.Wall) && Enumerable.Range(6, 5).All(x => East(x, 5) != EdgeKind.Wall && East(x, 6) != EdgeKind.Wall), "dragging along a line makes a clean wall");
            e.Key(Keys.D2); Click(4.95, 2.5);
            e.Key(Keys.D6); Click(2.5, 1.1);
            expect(e.Editing[2, 1].Torches[0] is { Lit: true } && e.Editing.LightAt(2, 1, 2.5, 1.5) > 0.5, "a torch lights the room at once");
            Click(2.5, 1.1); expect(e.Editing[2, 1].Torches[0] is { Lit: false } && e.Editing.LightAt(2, 1, 2.5, 1.5) == 0, "a second click puts it out");
            Click(2.5, 1.1);
            Click(8.5, 9.1); expect(e.Editing[8, 9].Torches.All(t => t == null), "torches need a wall");
            e.Key(Keys.D9); Click(0.1, 11.5); Click(11.9, 0.5);
            expect(e.Editing[0, 11].Stairs == 0 && e.Editing[11, 0].Stairs == -1, "a level has only one set of stairs each way");
            e.Key(Keys.D8); Click(7.5, 8.5);
            expect(e.Editing.StartPacks is [{ X: 7, Y: 8, Members.Count: 1 }], "monsters can be placed");
            expect(!e.Editing.StartPacks[0].Patrol, "they stay near home");
            e.Key(Keys.R); Click(7.5, 8.5); Draw();
            expect(e.Editing.StartPacks is [{ Patrol: true }] && e.Editing.ToText().Contains("patrol 7,8 rat*1") && e.Editing.Route(e.Editing.StartPacks[0]).Count == 4, "unless told to walk a route");
            e.Key(Keys.R); Click(7.5, 8.5); Draw("41-editor-boss");
            expect(e.Editing.StartPacks is [{ Boss: true, Patrol: false }] && e.Editing.ToText().Contains("boss 7,8 rat*1"), "or to be the boss");
            e.Editing.SetPack(8, 8, ["ogre"], boss: true);
            expect(e.Editing.StartPacks.Count(p => p.Boss) == 1 && e.Editing.Boss!.X == 8, "a new boss takes over from the old one");
            e.Editing.SetPack(8, 8, []); e.Key(Keys.R); e.Key(Keys.R); Click(7.5, 8.5);
            Click(11.5, 0.5); expect(e.Editing.StartPacks.Count == 1, "but not on the stairs");
            e.Key(Keys.D7); Drag(6.5, 9.5, 9.5, 9.5); Drag(6.5, 10.5, 9.5, 10.5);
            expect(Enumerable.Range(6, 4).All(x => e.Editing[x, 9].MagicDark && e.Editing[x, 10].MagicDark) && e.Editing.ToText().Contains("dark 6,9 9,10"), "darkness is painted, and written as one box");
            Draw("41-editor-new-level");

            string drawn = e.Editing.ToText();
            var small = e.Editing.Resized(9, 12);
            expect(small.Width == 9 && small[8, 5].Sides[(int)Dir.East].Kind == EdgeKind.Wall && small[2, 1].Torches[0] != null && small.StartPacks.Count == 1 && small[8, 0].Stairs == 0, "shrinking keeps what still fits");
            expect(e.Editing.Resized(12, 12).ToText() == drawn, "resizing to the same size changes nothing");

            e.MouseMove(e.PointOf(3.5, 6.5));
            e.Key(Keys.P);
            expect(tested is { } t && t.Levels.Count == count + 1 && t.Depth == count && t.At == (3, 6), "a test walk starts at the mouse");
            var walk = Game.At(tested!.Value.Levels, Party.ReadyMade(), count, (3, 6));
            walk.Facing = Dir.North; walk.Move(1); expect(walk.X == 4 && walk.Depth == count, "and the new level can be walked");

            expect(e.Save() && !e.Changed, "saving works");
            expect(Game.LevelFiles(folder).Count == count + 1 && Level.Load(Path.Combine(folder, $"level{count + 1}.txt")).ToText() == drawn, "the file holds exactly what was drawn");
            expect(Directory.GetFiles(backups).Length == 1 && File.ReadAllText(Directory.GetFiles(backups)[0]) == File.ReadAllText(Game.LevelFiles(levels)[0]), "the old version is kept as a backup");
            expect(new Game(folder, Party.ReadyMade()).Levels.Count == count + 1, "and the game loads it");

            // Saved games.
            var before = Level.Parse(original.Split('\n'), "a");
            before[0, 0].Seen = true;
            var state = before.Capture();
            var other = Level.Parse(original.Split('\n'), "b");
            other.SetPack(5, 5, ["rat"]); other.Name = "Renamed";
            expect(Level.Parse(other.ToText().Split('\n'), "c").Restore(state), "changing monsters or names keeps saved games intact");
            other.SetEdge(1, 4, Dir.East, EdgeKind.Wall);
            expect(!Level.Parse(other.ToText().Split('\n'), "d").Restore(state), "changing walls starts that level afresh");
            Draw("42-editor-small", new Size(884, 600));
        }
        finally { Directory.Delete(folder, true); }
    }
}
