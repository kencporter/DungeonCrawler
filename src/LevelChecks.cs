namespace DungeonCrawler;

/// <summary>Tests for earning levels, training in town, and what levels are worth.</summary>
static class LevelChecks
{
    static Rules R => Rules.Current;
    static int Row(string name) => R.Attributes.FindIndex(a => a.Name == name) is >= 0 and var a ? a : R.Attributes.Count + R.Skills.FindIndex(s => s.Name == name);

    static Game InTown(string levels, int xp, int gold)
    {
        var save = new Game(levels, Party.ReadyMade()).Save().Copy();
        (save.InTown, save.Xp, save.Gold) = (true, xp, gold);
        return new Game(levels, save.Party, save);
    }

    public static void Run(string levels, Action<bool, string> expect, string? shots)
    {
        // Earning it.
        expect(R.TopLevel == 12 && R.LevelFor(149) == 1 && R.LevelFor(150) == 2 && R.LevelFor(400) == 3 && R.LevelFor(800) == 4 && R.LevelFor(1_000_000) == 12, "150, 400 and 800 XP are enough for levels 2, 3 and 4, and 12 is the top");
        expect(R.Leveling.Xp.Zip(R.Leveling.Xp.Skip(1)).All(p => p.Second > p.First), "each level takes more XP");
        var g = InTown(levels, 0, 0);
        MonsterRule goblin = R.Monster("goblin")!, ogre = R.Monster("ogre")!;
        var worth = new[] { 0, 150, 400, 800, 1350, 13500 }.Select(xp => { g.Xp = xp; return g.XpFor(goblin); }).ToList();
        expect(worth.SequenceEqual([12, 9, 6, 3, 0, 0]), $"a goblin is worth less each level, and nothing from level 5 ({string.Join(", ", worth)})");
        g.Xp = 800; int hard = g.XpFor(ogre); g.Xp = 1350;
        expect(hard == 100 && g.XpFor(ogre) == 75, "an ogre is worth full XP until level 4");

        // Paying for it.
        g = InTown(levels, 149, 100);
        var (fighter, thief) = (g.Party[0], g.Party[1]);
        var t = new Training(g);
        expect(!t.Train(0) && fighter.Level == 1, "nobody trains without the XP");
        g.Xp = 150; g.Gold = 9;
        expect(!t.Train(0) && t.Refusal(0)!.Contains("costs 10 gold"), "or without the gold");
        g.Gold = 25; fighter.Hp = 20;
        expect(t.Train(0) && g.Gold == 15 && (fighter.Level, fighter.MaxHp, fighter.Hp) == (2, 31, 23), "level 2 costs 10 gold, and gives a fighter with Endurance 6 another 3 health");
        expect(!t.Train(0), "one level at a time, as the XP allows");
        expect((fighter.AttributePointsLeft, fighter.SkillPointsLeft) == (1, 3), "it gives 1 attribute point and 3 skill points");
        thief.Dead = true;
        expect(!t.Train(1), "the dead can't train");
        thief.Dead = false;

        // Spending it.
        expect(!t.Can(0, Row("Strength"), 1) && t.Can(0, Row("Endurance"), 1) == false && t.Can(0, Row("Agility"), 1), "attributes above 6 cost 2 points, so they take two levels");
        expect(t.Adjust(0, Row("Agility"), 1) && !t.Can(0, Row("Agility"), 1) && t.Adjust(0, Row("Agility"), -1), "a point just spent can be taken back");
        expect(!t.Adjust(0, Row("Agility"), -1) && !t.Adjust(0, Row("Strength"), -1) && !t.Adjust(0, Row("Blades"), -1), "but not what they already knew");
        int before = fighter.DamageBonus(R.Item("Short Sword")!);
        expect(t.Adjust(0, Row("Blades"), 1) && fighter.Skill("Blades") == 2 && fighter.SkillPointsLeft == 1 && fighter.DamageBonus(R.Item("Short Sword")!) == before + 1, "rank 2 in Blades costs 2 points and adds 1 damage");
        t = new Training(g);
        expect(!t.Can(0, Row("Blades"), -1), "after leaving the trainers, choices stay");
        g.March(0, 1);
        expect(g.Party[1] == fighter && !t.Can(1, Row("Blades"), -1) && !t.Adjust(1, Row("Strength"), -1), "changing the marching order doesn't mix people up");
        g.March(1, -1);
        fighter.Skills["Blades"] = 1; fighter.Attributes["Endurance"] = 4;
        g.Xp = 1350; g.Gold = 1000;
        while (t.Train(0)) { }
        int most = fighter.MaxHp;
        t.Adjust(0, Row("Endurance"), 1); t.Adjust(0, Row("Endurance"), 1);
        expect(fighter.Level == 5 && (most, fighter.MaxHp) == (30, 40), "Endurance counts for the levels already gained: from 30 health to 40");
        expect(g.Gold == 1000 - 20 - 30 - 40, "each level costs more gold than the last");

        // Limits.
        int Highest(int level, string skill) { var c = new Character { Name = "Test", Level = level }; while (c.Adjust(Row(skill), 1)) { } return c.Skill(skill); }
        expect(new[] { 1, 2, 3, 4, 5, 6, 7, 12 }.Select(l => Highest(l, "Blades")).SequenceEqual([2, 2, 3, 3, 4, 4, 5, 5]), "ranks 3, 4 and 5 open at levels 3, 5 and 7");
        var master = new Character { Name = "Master", Level = 12 };
        while (master.Adjust(Row("Strength"), 1)) { }
        expect(master.Attribute("Strength") == 10 && master.AttributePointsLeft == 7 && !master.CanRaise(Row("Strength")), "attributes stop at 10, which takes 10 of the 17 points there will ever be");
        while (master.Adjust(Row("Blades"), 1) || master.Adjust(Row("Shields"), 1)) { }
        expect((master.Skill("Blades"), master.Skill("Shields"), master.SkillPointsLeft) == (5, 5, 6), "two masteries leave 6 skill points");
        var save = new Game(levels, Party.ReadyMade()).Save().Copy();
        save.Party[0].Level = 3; save.Party[1].Level = 0;
        string file = Path.GetTempFileName();
        try { save.Write(file); var back = SaveGame.Read(file); expect(back.Party[0] is { Level: 3, AttributePointsLeft: 2, SkillPointsLeft: 6 } && back.Party[1].Level == 1, "levels and points not yet spent are saved"); }
        finally { File.Delete(file); }

        if (shots == null) return;
        g = InTown(levels, 420, 64);
        void Shot(string name, Size size, Overlay overlay, int member = 0, TrainView? view = null)
        {
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, overlay, member, _ => { }, train: view);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
        Size normal = new(1280, 800), small = new(884, 600);
        Shot("55-town-ready-to-train", normal, Overlay.None);
        var trainers = new TrainView(g);
        Shot("56-train", normal, Overlay.Train, 0, trainers);
        trainers.Key(Keys.Enter, 3);
        for (int i = 0; i < Row("Elemental"); i++) trainers.Key(Keys.Down, 3);
        trainers.Key(Keys.Right, 3);
        Shot("56-train-wizard", normal, Overlay.Train, 3, trainers);
        Shot("56-train-wizard-small", small, Overlay.Train, 3, trainers);
        g.Gold = 3;
        Shot("56-train-no-gold-small", small, Overlay.Train, 1, trainers);
    }

    /// <summary>The ready-made party as they might grow, working down a list for as far as the points go.</summary>
    public static List<Character> Grown(int level)
    {
        var plans = new Dictionary<string, string[]>
        {
            ["Fighter"] = ["Strength 10", "Endurance 8", "Agility 6", "Blades 5", "Armor 3", "Shields 3"],
            ["Thief"] = ["Perception 10", "Agility 7", "Ranged 5", "Stealth 3", "Thievery 4"],
            ["Healer"] = ["Spirit 10", "Endurance 6", "Restoration 5", "Warding 4", "Hexes 3"],
            ["Wizard"] = ["Intellect 10", "Endurance 8", "Elemental 5", "Arcane 5", "Bludgeons 2"]
        };
        var party = Party.ReadyMade();
        foreach (var c in party)
        {
            c.Level = level;
            foreach (var kind in plans[c.Name].Select(p => p.Split(' ')).Select(p => (Row: Row(p[0]), To: int.Parse(p[1]))).GroupBy(p => p.Row < R.Attributes.Count))
                foreach (var (row, to) in kind)
                {
                    int Now() => kind.Key ? c.Attribute(R.Attributes[row].Name) : c.Skill(R.Skills[row - R.Attributes.Count].Name);
                    while (Now() < to && c.Adjust(row, 1)) { }
                }
            var wanted = new[] { "Fire Burst", "Star Storm", "Frost Grip", "Arc", "Circle of Mending", "Shield Circle", "Mending Touch", "Weaken", "Sleep", "Dread" };
            for (int i = 1; i < level && c.Choices.OrderBy(s => Array.IndexOf(wanted, s.Name) is >= 0 and var at ? at : 99).FirstOrDefault() is { } next; i++) c.Learned.Add(next.Name);
            c.Outfit();
        }
        return party;
    }
}
