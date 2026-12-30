namespace DungeonCrawler;

/// <summary>Tests for coming home to town and going back down.</summary>
static class TownChecks
{
    public static void Run(string levels, Action<bool, string> expect, string? shots)
    {
        var g = new Game(levels, Party.ReadyMade());
        var top = g.Level;
        for (int y = 0; y < top.Height; y++) for (int x = 0; x < top.Width; x++) if (top[x, y].Stairs < 0) (g.X, g.Y, g.Facing) = (x, y, top[x, y].StairsSide);
        var (door, outward) = ((g.X, g.Y), g.Facing);
        int packs = top.StartPacks.Count, turns = g.Turns;
        g.Party[0].Hp = 3;
        (g.Party[1].Hp, g.Party[1].Dead) = (0, true);
        g.Torches = 0;
        top.Packs.RemoveAt(0);
        var waiting = top.Packs[0];
        (waiting.X, waiting.Y, waiting.Hunting) = (g.X, g.Y, true);

        g.Move(0);
        expect(g.InTown && g.Turns == turns, "the stairs out of the first level lead to town");
        g.PassTorch(2);
        expect(g.Turns == turns && g.Battle == null, "no time passes in town, and nothing follows you there");

        var save = g.Save().Copy();
        expect(new Game(levels, save.Party, save).InTown, "a game saved in town carries on in town");
        Shot("50-town", new Size(1280, 800));

        g.Rest();
        expect(g.Party[0].Hp == g.Party[0].MaxHp && g.Torches == Rules.Current.Torches, "resting heals the party and restocks torches");
        expect(g.Party[1].Dead, "but doesn't raise the dead");
        g.Revive();
        expect(g.Party[1] is { Dead: false, Hp: 1 }, "reviving does, though they need rest");
        g.Rest();
        expect(g.Party.All(c => c.Hp == c.MaxHp && c.Magic == c.MaxMagic), "and then everyone is well");
        Shot("51-town-small", new Size(884, 600));

        g.LeaveTown();
        expect(!g.InTown && (g.X, g.Y) == door && g.Facing == outward.Turn(2) && g.Turns == turns + 1, "going back down starts at the stairs, facing the dungeon");
        expect(top.Packs.Count == packs && g.Battle == null, "and the monsters have returned");

        void Shot(string name, Size size)
        {
            if (shots == null) return;
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.None, 0, _ => { });
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
    }
}
