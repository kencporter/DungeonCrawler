namespace DungeonCrawler;

/// <summary>Tests for coming home to town and going back down.</summary>
static class TownChecks
{
    /// <summary>A boss is beaten only once, but until then is always waiting at full strength.</summary>
    static void Bosses(string levels, Action<bool, string> expect)
    {
        Pack? Boss(Game g) => g.Levels[1].Packs.Find(p => p.Boss);
        // A fight with the boss of the second level, decided by whoever is left standing.
        Game Fought(bool won)
        {
            var g = Game.At(new Game(levels, Party.ReadyMade()).Levels, Party.ReadyMade(), 1, (6, 9));
            g.Battle = new Battle(g, Boss(g)!, Dir.West, false, false, g.Random);
            if (won) foreach (var f in g.Battle.Foes) f.Hp = 0; else foreach (var h in g.Battle.Heroes) h.Hp = 0;
            foreach (var f in g.Battle.Foes.Where(f => f.Standing)) f.Hp = 5;
            g.Battle.NextTurn();
            g.FinishBattle();
            return g;
        }
        Game Again(Game g) { var s = g.Save().Copy(); s.InTown = true; var back = new Game(levels, s.Party, s); back.LeaveTown(); return back; }

        var fresh = new Game(levels, Party.ReadyMade());
        expect(fresh.Levels[0].Boss == null && fresh.Levels.Skip(1).All(l => l.Boss != null), "every level after the first has a boss");
        var lost = Fought(false);
        expect(lost.InTown && Boss(lost) is { } hurt && hurt.Members.All(m => m.Hp == m.Rule.Hp) && !lost.Levels[1].BossBeaten, "a boss who wins is back at full health");
        expect(Boss(Again(lost)) != null, "and still waiting on the next visit");
        var won = Fought(true);
        expect(Boss(won) == null && won.Levels[1].BossBeaten && won.Log.Any(l => l.Text.Contains("never trouble you again")), "a beaten boss is gone");
        var back = Again(Again(won));
        expect(Boss(back) == null && back.Levels[1].Packs.Count == back.Levels[1].StartPacks.Count - 1, "and never comes back, though everyone else does");

        // Saves from before there were bosses, and levels changed since.
        var old = fresh.Save().Copy();
        old.Levels[1].Packs!.RemoveAll(p => p.Members.Any(m => m.Kind == "ogre"));
        expect(Boss(Again(new Game(levels, old.Party, old))) != null, "a save from before bosses finds one waiting");
        string text = fresh.Levels[1].ToText();
        Level Changed(Action<Level> change) { var l = Level.Parse(text.Split('\n'), "a"); change(l); l = Level.Parse(l.ToText().Split('\n'), "b"); l.Restore(won.Levels[1].Capture()); return l; }
        expect(Changed(l => l.SetEdge(5, 9, Dir.North, EdgeKind.Wall)) is { BossBeaten: true } rebuilt && !rebuilt.Packs.Any(p => p.Boss), "moving walls doesn't bring a beaten boss back");
        expect(Changed(l => l.SetPack(5, 9, ["ooze", "ooze"], boss: true)) is { BossBeaten: false } other, "but a different boss is a new fight");
        bool refused = false;
        try { Level.Parse((text + "boss 0,0 rat*1").Split('\n'), "two"); } catch (InvalidDataException) { refused = true; }
        expect(refused, "a level can't have two bosses");
    }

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
        g.PassTorch(3);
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
        expect(g.Party.All(c => c.Hp == c.MaxHp && c.AllCastsLeft == c.AllCasts), "and then everyone is well");
        Shot("51-town-small", new Size(884, 600));

        // A new party starts here too.
        var fresh = Game.Begin(levels, Party.ReadyMade());
        expect(fresh.Gold == 30, "a new party has 30 gold to spend");
        expect(fresh.InTown && fresh.Turns == 0 && fresh.Log.Count == 1 && fresh.Party.All(c => c.Hp == c.MaxHp), "a new party starts in town, rested");
        var kept = fresh.Save().Copy();
        expect(new Game(levels, kept.Party, kept).InTown, "and can save there right away");
        fresh.LeaveTown();
        expect(!fresh.InTown && fresh.Depth == 0 && fresh.Here.Stairs < 0 && fresh.TorchLit && fresh.Log.Any(l => l.Text.StartsWith("You descend into")) && !fresh.Log.Any(l => l.Text.Contains("stirred again")), "then goes down into the first level, torch in hand");

        // Reminders.
        string Leaving(Action<Game> change)
        {
            var s = fresh.Save().Copy();
            s.InTown = true;
            var back = new Game(levels, s.Party, s);
            change(back);
            back.LeaveTown();
            return string.Join(" ", back.Log.Select(l => l.Text));
        }
        expect(!Leaving(b => b.TorchLit = true).Contains("torch is out"), "nobody is told to light a torch that is burning");
        expect(Leaving(b => b.TorchLit = false).Contains("Your torch is out. Press T to light it."), "leaving town in the dark brings a reminder to light the torch");
        expect(!Leaving(b => { b.TorchLit = false; b.Party[0].Lantern = 50; }).Contains("torch is out"), "but not with a lantern spell to see by");
        expect(Leaving(b => { b.TorchLit = false; b.Torches = 0; }).Contains("You have no torches"), "without any torches, it says so");
        foreach (var c in g.Party) c.SpellPicks = 0;
        expect(g.SpellsToChoose() == null, "nobody is reminded of spells when there are none to choose");
        var (healerKnew, wizardKnew) = (g.Party[2].Learned, g.Party[3].Learned);
        (g.Party[2].Learned, g.Party[2].SpellPicks) = ([], 1);
        expect(g.SpellsToChoose() == "Healer has a new spell to choose: press T, then S.", $"the town reminds you of a spell still to choose ({g.SpellsToChoose()})");
        Shot("56-town-spell-reminder", new Size(884, 600));
        (g.Party[3].Learned, g.Party[3].SpellPicks) = ([], 1);
        expect(g.SpellsToChoose()?.StartsWith("Healer and Wizard have") == true, "or of several");
        (g.Party[2].Learned, g.Party[3].Learned) = (healerKnew, wizardKnew);
        foreach (var c in g.Party) c.SpellPicks = 0;

        // Shopping.
        var r = Rules.Current;
        Item rapier = r.Item("Rapier")!, robe = r.Item("Padded Robe")!, staff = r.Item("Staff")!, sword = r.Item("Broadsword")!, master = r.Item("Longsword")!;
        g.Party[0].Attributes["Agility"] = 6;
        g.Party[3].Skills["Bludgeons"] = 1;
        expect(g.Party.All(c => c.Pack.All(i => !r.Item(i)!.ShopOnly)), "nobody starts with what the shop keeps for itself");
        g.Buy(0, rapier);
        expect(g.Gold == 0 && !g.Party[0].Pack.Contains("Rapier"), "nothing can be bought without the gold");
        g.Gold = 400;
        g.Buy(0, master);
        expect(g.Gold == 400, "master weapons aren't for sale");
        g.Buy(0, sword);
        expect(g.Gold == 400 - sword.Price && g.Party[0].Weapon == "Short Sword", "gear they can't handle well can be bought, but isn't readied");
        g.Gold = 400;
        g.Buy(0, rapier); g.Buy(0, rapier);
        expect(g.Gold == 400 - rapier.Price && g.Party[0].Weapon == "Rapier" && g.Party[0].Pack.Count(i => i == "Rapier") == 1, "better gear is bought once and readied");
        g.Party[3].Pack.Remove("Staff"); g.Party[3].Weapon = "Cudgel";
        g.Buy(3, staff);
        expect(g.Party[3].Pack.Contains("Staff") && g.Party[3].Weapon == "Cudgel", "but the torch bearer doesn't take up a two-handed weapon");
        int gold = g.Gold;
        g.Sell(0, rapier);
        expect(g.Gold == gold + rapier.Price / 2 && g.Party[0].Weapon == null && !g.Party[0].Pack.Contains("Rapier"), "selling gives back half, and empties their hand");
        g.Party[0].ToggleEquip(r.Item("Short Sword")!);
        int torches = g.Torches;
        g.BuyTorch();
        expect(g.Torches == torches + 1 && g.Gold == gold + rapier.Price / 2 - r.TorchPrice, "torches can be bought");
        save = g.Save().Copy();
        expect(new Game(levels, save.Party, save).Gold == g.Gold, "gold is saved");
        Shot("52-shop", new Size(1280, 800), Overlay.Shop);
        g.Gold = 300;
        Shot("54-shop-healer", new Size(1280, 800), Overlay.Shop, 2);
        g.Gold = 55;
        Shot("53-shop-small", new Size(884, 600), Overlay.Shop, 1);

        g.LeaveTown();
        gold = g.Gold;
        g.Buy(1, robe); g.Sell(0, r.Item("Dagger")!); g.BuyTorch();
        expect(g.Gold == gold, "the shop is only open in town");
        expect(!g.InTown && (g.X, g.Y) == door && g.Facing == outward.Turn(2) && g.Turns == turns + 1, "going back down starts at the stairs, facing the dungeon");
        expect(top.Packs.Count == packs && g.Battle == null, "and the monsters have returned");

        Bosses(levels, expect);

        void Shot(string name, Size size, Overlay overlay = Overlay.None, int member = 0)
        {
            if (shots == null) return;
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, overlay, member, _ => { });
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
    }
}
