namespace DungeonCrawler;

/// <summary>Run with --check [folder]: tests the rules and maps, and optionally saves screenshots.</summary>
static class Checks
{
    static int failures;
    static void Expect(bool ok, string what) { if (!ok) failures++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); }

    public static int Run(string levels, string? shots)
    {
        var g = new Game(levels, Party.ReadyMade());
        foreach (var l in g.Levels) l.Packs.Clear();        // these checks are about walking around
        PartyRules(levels);
        for (int i = 0; i < g.Levels.Count; i++) Expect(Unreachable(g.Levels[i]) == 0, $"level {i + 1}: every square can be reached");

        void Shot(string name, bool big = false)
        {
            if (shots == null) return;
            Directory.CreateDirectory(shots);
            using var bmp = new Bitmap(1280, 800);
            using (var gr = Graphics.FromImage(bmp)) { using var ui = new Ui(gr, bmp.Size); new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, big ? Overlay.Map : Overlay.None, 0, _ => { }); }
            bmp.Save(Path.Combine(shots, name + ".png"));
        }

        Shot("1-start");
        g.Move(0); Expect((g.X, g.Y, g.Turns) == (1, 7, 1), "a step moves one square and takes a turn");
        g.Turn(1); g.Turn(-1); Expect(g.Turns == 1, "turning is free");
        g.Move(0); Expect(g.Y == 7 && g.Ahead.IsOpen, "walking into a door opens it");
        Shot("2-door-open");
        g.Move(0); Expect(g.Y == 6, "then you can walk through");
        g.Move(0); Expect(g.Y == 6, "walls block you");
        Expect(g.TorchLeft == Rules.Current.TorchSteps - 3, "bumping a wall costs nothing; the torch burned 3 turns");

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
        g.Move(0); Expect(g.X == 7 && g.Log[^1].Text == "You step forward.", "steps in magical darkness are announced");
        g.Move(0); Expect(g.X == 8 && g.Log[^1].Text == "You step forward. (x2)", "and repeats are counted");
        g.Turn(-1); Expect(g.Log[^1].Text == "You turn left.", "so are turns");
        g.Move(0); g.Move(0); g.Move(0); Expect(g.Y == 3 && g.Log[^2].Text == "You step forward." && g.Log[^1].Text == "You bump into a wall ahead. (x2)", "bumps are clearly different from steps");
        Shot("7-magic-dark");

        Place(0, 9, 1, Dir.North); Shot("8-stairs-down");
        g.Move(0); g.Move(0); Expect(g.Depth == 1 && g.Here.Stairs == -1, "stairs lead down to the matching stairs");
        g.Turn(2); g.Move(0); Expect(g.Depth == 0, "and back up");
        g.Move(0); Place(1, 6, 2, Dir.North); Shot("9-level-2"); Shot("10-full-map", true);
        Place(1, 4, 9, Dir.South); g.Move(0); Expect(g.Depth == 2 && g.Here.Stairs == -1, "the way down to the third level is in the ogre's lair"); Shot("10-level-3");
        g.Turn(2); g.Move(0); Expect(g.Depth == 1, "and back up");
        foreach (var (upper, lower) in g.Levels.Zip(g.Levels.Skip(1))) Expect(upper.ToText().Contains("\ndown ") && lower.ToText().Contains("\nup "), $"stairs join {upper.Name} and {lower.Name}");
        Place(1, 6, 2, Dir.North);

        while (g.Torches > 0) { if (!g.TorchLit) g.ToggleTorch(); g.Search(); }
        g.ToggleTorch(); Expect(!g.TorchLit, "torches run out");

        BattleChecks.Run(levels, Expect, shots);
        EditorChecks.Run(levels, Expect, shots);
        TownChecks.Run(levels, Expect, shots);
        LevelChecks.Run(levels, Expect, shots);
        SpellChecks.Run(levels, Expect, shots);
        Screens(levels, shots);
        g = new Game(levels, Party.ReadyMade());
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = new Renderer();
        for (int i = 0; i < 60; i++) r.Render(g, MainForm.CameraFor(g) with { Angle = i * 0.1 }, 1000, 660, 0);
        Size large = MainForm.StartSize(new Size(5120, 2088)), laptop = MainForm.StartSize(new Size(1366, 728));
        Expect(large == new Size(2560, 1600) && laptop.Width < 1366 && laptop.Height < 700, $"the window starts at {large.Width}x{large.Height}, or smaller to fit the screen ({laptop.Width}x{laptop.Height} on a small laptop)");
        using (var icon = MainForm.GameIcon()) Expect(icon.Width > 0, "the window has the torch icon");
        Console.WriteLine($"average frame: {sw.Elapsed.TotalMilliseconds / 60:0.0} ms");
        Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} FAILED");
        return failures;
    }

    static void PartyRules(string levels)
    {
        foreach (var c in Party.ReadyMade())
            Expect(Party.Problem(c) == null && c.AttributePointsLeft == 0 && c.SkillPointsLeft == 0, $"ready-made {c.Name} spends exactly the points allowed");
        var made = Party.ReadyMade();
        Expect(made.SelectMany(c => c.Skills.Where(s => s.Value > 0)).All(s => s.Value <= Rules.Current.MaxStartRank), "and starts within the rank limit");

        var n = new Character { Name = "Test" };
        for (int i = 0; i < 20; i++) n.AdjustAttribute("Strength", 1);
        Expect(n.Attribute("Strength") == 7 && n.AttributePointsLeft == 2, "a new character's attributes stop at 7, and cost more past 6");
        for (int i = 0; i < 20; i++) n.AdjustAttribute("Agility", 1);
        Expect(n.AttributePointsLeft == 0 && n.Attribute("Agility") == 6, "points cannot be overspent");
        var veteran = new Character { Name = "Old", Attributes = new() { ["Strength"] = 8, ["Endurance"] = 6 }, ExtraAttributePoints = 2 };
        Expect(veteran.AttributePointsLeft == 0 && !veteran.CanRaise(0) && veteran.Attribute("Strength") == 8, "a character made before that limit keeps an 8");
        veteran.Level = 2; Expect(!n.CanRaise(0) && n.AttributeLimit == 7 && veteran.AttributeLimit == 10, "and the limit is gone from level 2");
        n.AdjustSkill("Shields", 1); n.AdjustSkill("Bludgeons", 1); n.AdjustSkill("Bludgeons", 1);
        Expect(n.Skill("Bludgeons") == 1 && n.SkillPointsLeft == 1, "a second rank costs 2 points");
        n.Outfit();
        Expect(n.Hands(false) is ({ Name: "Mace" }, { Name: "Wooden Shield" }), "a mace leaves a hand for a shield");
        Expect(n.TorchStows() == "Wooden Shield" && n.Hands(true) is ({ Name: "Mace" }, null), "a torch replaces a shield, not a one-handed weapon");
        var mage = new Character { Name = "Mage", Skills = new() { ["Bludgeons"] = 1 } };
        mage.Outfit();
        Expect(mage.Weapon == null && made.All(c => !c.Pack.Contains("Cudgel") && !c.Pack.Contains("Staff")), "nobody starts with a cudgel or a staff");
        var mender = new Character { Name = "Mender", Attributes = new() { ["Spirit"] = 7, ["Strength"] = 5 }, Skills = new() { ["Restoration"] = 1, ["Bludgeons"] = 1 } };
        mender.Outfit(); Expect(mender.Pack.Order().SequenceEqual(["Mace", "Travel Clothes"]) && mender.Weapon == "Mace", "a healer trained in Bludgeons starts with just a mace");
        mage.Pack.Add("Staff"); mage.Weapon = "Staff";
        Expect(mage.Weapon == "Staff" && mage.Blocks(false) == 1 && mage.Blocks(true) == 0, "a staff blocks 1, but not while holding a torch");
        Expect(mage.Sidearm(false) == null && mage.Lacks(Rules.Current.Item("Sling")!) is ["Ranged 1"] && mage.Lacks(Rules.Current.Item("Mace")!) is ["Strength 5"], "a sling takes training, and a mace takes some strength");
        Expect(made.All(c => !c.Pack.Contains("Sling") && c.Pack.Contains("Shortbow") == c.Skill("Ranged") > 0), "nobody starts with a sling, and those trained in Ranged have a bow");
        mage.Pack.Add("Plate Armor"); mage.ToggleEquip(Rules.Current.Item("Plate Armor")!);
        Expect(mage.Armor == "Plate Armor", "anyone can put on anything");
        var dabbler = new Character { Name = "Dabbler", Skills = new() { ["Elemental"] = 1, ["Hexes"] = 1 } };
        dabbler.PickFirst(); Expect(dabbler.FirstSpells == 0 && !dabbler.Spells.Any() && dabbler.AllCasts == 0, "average Intellect and Spirit allow no spells, whatever the skills");
        dabbler.Attributes["Spirit"] = 5; dabbler.PickFirst(); Expect(dabbler.Spells.Count() == 1, "one point more allows one");
        dabbler.Attributes["Intellect"] = 6; dabbler.PickFirst(); Expect(dabbler.Spells.Count() == 2, "and the higher of the two counts");
        var known = Enumerable.Range(2, 7).Select(v => new Character { Attributes = new() { ["Intellect"] = v } }.FirstSpells);
        Expect(known.SequenceEqual([0, 0, 0, 1, 2, 4, 6]), "points that cost double give two spells");
        Expect(string.Join(" ", made.Select(c => $"{c.Spells.Count()}/{c.FirstSpells}")) == "0/0 0/0 3/4 3/4", "the ready-made party keeps its spells, and the Fighter and Thief have none");
        n.Skills["Bludgeons"] = 2; n.Outfit();
        Expect(n.Hands(false) is ({ Name: "Maul" }, null), "a two-handed weapon leaves no room for a shield");
        Expect(n.TorchStows() == "Maul", "holding a torch puts it away");

        // Armor takes some strength, which not everyone can spare.
        Character Wearer(int strength) { var c = new Character { Name = "Wearer", Attributes = new() { ["Strength"] = strength }, Skills = new() { ["Armor"] = 1 } }; c.Outfit(); if (!c.Pack.Contains("Leather Armor")) c.Pack.Add("Leather Armor"); c.Armor = "Leather Armor"; return c; }
        Character weak = Wearer(4), able = Wearer(5);
        Expect((able.SpellFailure(false), able.ArmorSteps) == (0, 0) && (weak.SpellFailure(false), weak.ArmorSteps) == (15, 1) && weak.Armor == "Leather Armor", "leather needs Strength 5; without it, it can be worn but costs a step and spoils some spells");
        weak.Outfit(); able.Outfit();
        Expect(weak.Armor != "Leather Armor" && !weak.Pack.Contains("Leather Armor") && able.Armor == "Leather Armor", "so new characters too weak for it don't start with it");
        Expect(weak.OutOfReach is ["Leather Armor (Strength 5)"] && able.OutOfReach.Count == 0, "and the creation screen says what it would take");
        Expect(able.Lacks(Rules.Current.Item("Studded Leather")!) is ["Strength 6"], "and studded leather needs Strength 6");

        var old = Party.ReadyMade();
        old[0].Skills = new() { ["Heavy Weapons"] = 1, ["Shields"] = 1 }; old[0].Pack = ["Cudgel", "Maul", "Wooden Shield"]; old[0].Weapon = "Maul";
        string oldFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(oldFile, System.Text.Json.JsonSerializer.Serialize(new SaveGame { Party = old }));
            var c = SaveGame.Read(oldFile).Party[0];
            Expect(c.Skill("Bludgeons") == 1 && !c.Skills.ContainsKey("Heavy Weapons") && c.SkillPointsLeft == 1, "old saves turn Heavy Weapons into Bludgeons");
            Expect(c.Weapon == "Mace" && c.Pack.Contains("Maul"), "and ready a mace, keeping the maul for rank 2");
        }
        finally { File.Delete(oldFile); }

        var g = new Game(levels, Party.ReadyMade());
        Expect(g.TorchBearer.TorchStows() == null, "the torch starts with someone who loses nothing by holding it");
        foreach (var l in g.Levels) l.Packs.Clear();
        g.PassTorch(0); Expect(g.Bearer == 0 && g.Turns == 1 && g.HoldsTorch(0), "passing a lit torch takes a turn");
        g.PassTorch(0); Expect(g.Turns == 1, "passing it to its holder does not");
        g.Move(0); g.Move(0); g.Move(0); g.Party[2].Hp -= 4; g.Turn(1);

        string file = Path.Combine(Path.GetTempPath(), $"dc-check-{Guid.NewGuid():N}", "save.json");
        try
        {
            g.Save().Write(file);
            var s = SaveGame.Read(file);
            var h = new Game(levels, s.Party, s);
            Expect((h.X, h.Y, h.Facing, h.Turns, h.TorchLeft, h.Bearer) == (g.X, g.Y, g.Facing, g.Turns, g.TorchLeft, g.Bearer), "a save restores place, turn and torch");
            Expect(h.Party[2].Hp == g.Party[2].Hp && h.Party[0].Weapon == g.Party[0].Weapon, "and the party");
            Expect(h.Levels.Zip(g.Levels).All(p => p.First.Capture() is var a && p.Second.Capture() is var b && a.Edges == b.Edges && a.Cells == b.Cells && a.Torches == b.Torches), "and the map, doors and wall torches");
            for (int i = 1; i <= 7; i++) { File.WriteAllText(file, $"party {i}"); SaveGame.KeepBackup(file); }
            string Kept(string name) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!, name));
            Expect(Kept("previous-party.json") == "party 7" && Kept("previous-party-5.json") == "party 3" && Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 6, "starting new games keeps the last five parties");
            s.Levels[0].Map = "edited";
            var moved = new Game(levels, s.Party, s);
            Expect((moved.X, moved.Y) == (moved.Level.StartX, moved.Level.StartY), "an edited level sends the party back to the entrance");
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(file))) Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    static void Screens(string levels, string? shots)
    {
        if (shots == null) return;
        var g = new Game(levels, Party.ReadyMade());
        g.PassTorch(0);
        var blank = new CreateScreen(_ => { }, () => { });
        foreach (char c in "Mira") blank.Type(c);
        blank.Key(Keys.Right); blank.Key(Keys.Right);
        var full = new CreateScreen(_ => { }, () => { });
        full.UseReadyMade();
        blank.UseReadyMade();
        void Shot(string name, Size size, Action<Ui> draw)
        {
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) draw(ui);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
        var normal = new Size(1280, 800);
        Shot("20-title", normal, ui => MainForm.DrawTitle(ui, new Screen(), g, 1, true, "", () => { }, () => { }, () => { }));
        var explorer = new Game(levels, Party.ReadyMade());
        explorer.Turn(0);
        Shot("20-explore-large", new Size(2560, 1600), ui => new Screen().Draw(ui, explorer, MainForm.CameraFor(explorer), 1, Overlay.None, 0, _ => { }));
        Shot("29-start", normal, ui => StartScreen.Draw(ui, true, () => { }, () => { }, () => { }));
        Shot("29-start-small", new Size(884, 600), ui => StartScreen.Draw(ui, true, () => { }, () => { }, () => { }));
        var magic = new CreateScreen(_ => { }, () => { });
        foreach (char ch in "Dabbler") magic.Type(ch);
        for (int i = 0; i < Rules.Current.Attributes.Count + Rules.Current.Skills.FindIndex(s => s.Name == "Elemental"); i++) magic.Key(Keys.Down);
        magic.Key(Keys.Right);
        Shot("21-create-no-spells-small", new Size(884, 600), magic.Draw);
        var frail = new CreateScreen(_ => { }, () => { });
        foreach (char ch in "Frail") frail.Type(ch);
        foreach (string skill in new[] { "Bludgeons", "Armor", "Restoration" })
        {
            int row = Rules.Current.Attributes.Count + Rules.Current.Skills.FindIndex(s => s.Name == skill);
            while (frail.Focus != row) frail.Key(Keys.Down);
            frail.Key(Keys.Right);
        }
        Shot("21-create-weak", new Size(2560, 1600), frail.Draw);
        Shot("21-create-weak-small", new Size(884, 600), frail.Draw);
        Shot("21-create", normal, blank.Draw);
        Shot("22-create-ready-small", new Size(884, 600), full.Draw);
        Shot("23-party", normal, ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.None, 0, _ => { }));
        Shot("24-sheet", normal, ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Sheet, 0, _ => { }));
        Shot("26-menu", normal, ui => { new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Menu, 0, _ => { }); MenuView.Draw(ui, false, DateTime.Today.AddHours(14), false, "", _ => { }); });
        Shot("26-menu-sure-small", new Size(884, 600), ui => { new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Menu, 0, _ => { }); MenuView.Draw(ui, true, new DateTime(2026, 3, 9, 20, 15, 0), true, "", _ => { }); });
        Shot("26-messages", normal, ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Log, 0, _ => { }));
        var clumsy = g.Party[3];        // the Wizard
        clumsy.Pack.AddRange(["Plate Armor", "Two-Handed Sword"]); clumsy.Armor = "Plate Armor"; clumsy.Weapon = "Two-Handed Sword";
        Shot("27-sheet-clumsy", normal, ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Sheet, 3, _ => { }));
        Shot("28-sheet-clumsy-small", new Size(884, 600), ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Sheet, 3, _ => { }));
        Shot("25-sheet-small", new Size(884, 600), ui => new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, Overlay.Sheet, 2, _ => { }));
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
