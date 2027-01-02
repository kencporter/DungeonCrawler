namespace DungeonCrawler;

/// <summary>Tests for learning spells, the casts of each level, and what the spells of levels 2 and 3 do.</summary>
static class SpellChecks
{
    static Rules R => Rules.Current;
    static int Row(string name) => R.Attributes.FindIndex(a => a.Name == name) is >= 0 and var a ? a : R.Attributes.Count + R.Skills.FindIndex(s => s.Name == name);
    static Spell Named(string name) => R.Spells.Find(s => s.Name == name)!;

    static Game InTown(string levels, int xp, int gold)
    {
        var save = new Game(levels, Party.ReadyMade()).Save().Copy();
        (save.InTown, save.Xp, save.Gold) = (true, xp, gold);
        return new Game(levels, save.Party, save);
    }

    /// <summary>A Wizard and a Healer who know everything, with two companions, facing monsters in the open hall.</summary>
    static (Game, Battle) Masters(string levels, params string[] kinds) => Masters(levels, new Random(4), kinds);
    static (Game, Battle) Masters(string levels, Random luck, params string[] kinds)
    {
        var party = Party.ReadyMade();
        foreach (var c in party.Skip(2))
        {
            c.Level = 5;
            if (c.Name == "Wizard") c.Attributes["Intellect"] = 8;
            foreach (var s in R.Skills.Where(s => s.Attribute == (c.Name == "Wizard" ? "Intellect" : "Spirit"))) c.Skills[s.Name] = 3;
            c.Learned = R.Spells.Where(c.Opened).Select(s => s.Name).ToList();
        }
        var g = new Game(levels, party) { Random = luck };
        foreach (var l in g.Levels) l.Packs.Clear();
        (g.X, g.Y) = (5, 4);
        var pack = new Pack { X = 4, Y = 4, HomeX = 4, HomeY = 4, Hunting = true, Heard = true, Members = kinds.Select(k => new Monster { Kind = k, Hp = R.Monster(k)!.Hp }).ToList() };
        g.Level.Packs.Add(pack);
        return (g, g.Battle = new Battle(g, pack, Dir.West, false, false, g.Random));
    }

    /// <summary>Chance, until told how every roll comes out.</summary>
    sealed class Dice() : Random(4)
    {
        public int? Roll;
        public override int Next(int max) => Roll is { } roll ? Math.Min(roll, max - 1) : base.Next(max);
    }

    static Unit Who(Battle b, string name) => b.Heroes.First(h => h.Name == name);
    static void Put(Unit u, int x, int y) => (u.X, u.Y) = (x, y);
    /// <summary>Passes turns until it is someone's, as if nobody did anything.</summary>
    static void TurnOf(Battle b, Unit u) { for (int i = 0; i < 50 && (i == 0 || b.Active != u); i++) b.EndTurn(); u.Hero?.CastsUsed.Clear(); }

    public static void Run(string levels, Action<bool, string> expect, string? shots)
    {
        Casts(levels, expect);
        Learning(levels, expect);
        Exploring(levels, expect);
        Harm(levels, expect);
        Hexes(levels, expect);
        Resisting(levels, expect);
        Protection(levels, expect);
        Places(levels, expect);
        if (shots != null) Pictures(levels, shots);
    }

    static void Casts(string levels, Action<bool, string> expect)
    {
        string Plan(int level, int value, int rank) { var c = new Character { Level = level, Attributes = new() { ["Intellect"] = value }, Skills = new() { ["Arcane"] = rank } }; return string.Join(" ", Enumerable.Range(1, rank).Select(l => c.MaxCasts("Intellect", l))); }
        string[] plans = [Plan(1, 7, 1), Plan(2, 7, 2), Plan(3, 8, 3), Plan(4, 8, 3), Plan(5, 9, 4), Plan(6, 9, 4), Plan(7, 10, 4), Plan(8, 10, 5), Plan(9, 10, 5), Plan(10, 10, 5), Plan(11, 10, 5), Plan(12, 10, 5)];
        expect(plans.SequenceEqual(["3", "3 1", "4 2 1", "4 3 2", "4 4 3 1", "4 4 4 2", "5 5 5 3", "5 5 5 4 1", "5 5 5 5 2", "5 5 5 5 3", "5 5 5 5 4", "5 5 5 5 5"]), $"casts grow with each level, as planned for a wizard ({string.Join(", ", plans)})");
        expect(Plan(3, 7, 3) == "3 2 1" && Plan(4, 7, 3) == "3 3 2" && Plan(12, 4, 3) == "2 2 2" && Plan(12, 10, 1) == "5", "nobody has more casts of one spell level than half their Intellect, or any without the rank");
        expect(Plan(1, 7, 2) == "3 1", "a new character with rank 2 has one level 2 cast");
        var both = new Character { Name = "Both", Level = 3, Attributes = new() { ["Intellect"] = 6, ["Spirit"] = 6 }, Skills = new() { ["Elemental"] = 1, ["Arcane"] = 2, ["Hexes"] = 1 }, Learned = ["Star Darts", "Frost Grip", "Slow"] };
        expect(both.CastList == "Intellect 3/3 2/2   Spirit 3/3", "schools that share an attribute share its casts, and the other kind has its own");
        both.UseCast(Named("Star Darts")); both.UseCast(Named("Star Darts"));
        expect(both.CastList == "Intellect 1/3 2/2   Spirit 3/3" && both.AllCastsLeft == 6, "a spell uses a cast of its own level");
        both.Attributes["Intellect"] = 8;
        expect(both.CastList == "Intellect 2/4 2/2   Spirit 3/3", "raising Intellect makes room for more casts");
        both.Level = 5;
        expect(both.CastList == "Intellect 2/4 4/4   Spirit 3/3", "and so does each new level, up to that");
        both.Exhaust(); bool none = both.AllCastsLeft == 0 && !both.HasCast(Named("Frost Grip")) && both.HasCast(Named("Firebolt"));
        both.Recover();
        expect(none && both.AllCastsLeft == both.AllCasts, "free spells never run out, and rest restores the others");
        expect(R.Spells.GroupBy(s => s.Skill).Count() == 5 && R.Spells.All(s => s.About != ""), "every school of magic has spells, and every spell says what it does");
    }

    static void Learning(string levels, Action<bool, string> expect)
    {
        var g = InTown(levels, 400, 1000);
        var (fighter, wizard) = (g.Party[0], g.Party[3]);
        var t = new Training(g);
        expect(wizard.Learned.Count == 3 && wizard.SpellPicks == 0 && !t.CanSwitch(3, Named("Frost Grip")), "the Wizard starts with 3 spells, and learns no more without training");
        t.Train(3);
        expect(wizard.SpellPicks == 1 && !wizard.CanLearn && !t.CanSwitch(3, Named("Frost Grip")), "a level brings a new spell, once a school opens one");
        t.Adjust(3, Row("Elemental"), 1);
        expect(wizard.CanLearn && t.Switch(3, Named("Frost Grip")) && wizard.Learned.Contains("Frost Grip") && !t.CanSwitch(3, Named("Arc")), "rank 2 in Elemental opens two, and there is one to choose");
        expect(t.Switch(3, Named("Frost Grip")) && t.Switch(3, Named("Arc")) && wizard.SpellChanges == 1 && g.Gold == 990, "changing their mind straight away is free");
        t.Adjust(3, Row("Elemental"), -1);
        expect(!wizard.Learned.Contains("Arc") && wizard.SpellPicks == 1, "taking back the rank takes back the spell");
        t.Adjust(3, Row("Elemental"), 1); t.Switch(3, Named("Arc"));

        t = new Training(g);
        expect(t.Switch(3, Named("Blink")) && wizard.SpellChanges == 0 && g.Gold == 990 && t.Switch(3, Named("Frost Grip")), "each level gives one free swap of an old spell");
        expect(t.ForgetPrice(3, Named("Star Darts")) == 20 && t.Switch(3, Named("Star Darts")) && g.Gold == 970, "the next one costs 20 gold");
        expect(t.Switch(3, Named("Star Darts")) && g.Gold == 990 && wizard.SpellPicks == 0, "unless they keep it after all");
        g.Gold = 5;
        expect(!t.CanSwitch(3, Named("Star Darts")), "without the gold, nothing is forgotten");

        // Someone who takes up magic late.
        g.Gold = 1000; g.Xp = 1350;
        while (t.Train(0)) { }
        expect(fighter.Level == 5 && fighter.SpellPicks == 1 && !fighter.CanLearn, "levels without magic don't pile up spells");
        t.Adjust(0, Row("Restoration"), 1);
        expect(t.Switch(0, Named("Mend")) && !fighter.CanLearn && fighter.MaxCasts("Spirit", 1) == 2, "a fighter who takes up Restoration learns Mend, with 2 casts");

        // Saves.
        string file = Path.GetTempFileName();
        try
        {
            wizard.UseCast(Named("Arc")); wizard.Lantern = 40;
            g.Save().Write(file);
            var back = SaveGame.Read(file).Party[3];
            expect(back.Learned.Order().SequenceEqual(wizard.Learned.Order()) && back.CastsLeft("Intellect", 2) == wizard.CastsLeft("Intellect", 2) && back.CastsLeft("Intellect", 2) == back.MaxCasts("Intellect", 2) - 1 && back.Lantern == 40, "spells, casts and lanterns are saved");
            var old = Party.ReadyMade();
            foreach (var c in old) c.Learned = [];
            old[3].Level = 3; old[0].Level = 3;
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new SaveGame { Version = 4, Party = old }));
            var read = SaveGame.Read(file).Party;
            expect(read[3].Learned.Order().SequenceEqual(["Blink", "Firebolt", "Star Darts"]) && read[3].SpellPicks == 2 && read[2].Learned.Count == 3 && read[0] is { SpellPicks: 1, Learned.Count: 0 }, "older saves keep their spells, with one to choose for each level since");
            old[0].Attributes = new() { ["Strength"] = 8, ["Endurance"] = 6 }; old[0].Level = 1; old[0].ExtraAttributePoints = 0;
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new SaveGame { Version = 5, Party = old }));
            var kept = SaveGame.Read(file);
            int owed = kept.Party[0].AttributePointsLeft;
            kept.Write(file);
            expect(owed == 0 && SaveGame.Read(file).Party[0] is { AttributePointsLeft: 0, ExtraAttributePoints: 2 }, "characters made with 8 attribute points keep them, and owe nothing");
        }
        finally { File.Delete(file); }

        // Creating a party.
        var made = new Character { Name = "New", Attributes = new() { ["Intellect"] = 5 }, Skills = new() { ["Elemental"] = 2 } };
        made.PickFirst();
        expect(made.Learned is ["Firebolt"] && made.FirstSpellsLeft == 0, "new characters start with a first choice already made");
        made.Learned = [];
        expect(made.FirstSpellsLeft == 1 && made.Choices.Count() == 3, "and can choose another");
    }

    static void Exploring(string levels, Action<bool, string> expect)
    {
        var g = new Game(levels, Party.ReadyMade());
        foreach (var l in g.Levels) l.Packs.Clear();
        var (healer, wizard) = (g.Party[2], g.Party[3]);
        wizard.Skills["Arcane"] = 2; healer.Skills["Warding"] = 2; healer.Skills["Restoration"] = 3;
        int Seen() => Enumerable.Range(0, g.Level.Width * g.Level.Height).Count(i => g.Level[i % g.Level.Width, i / g.Level.Width].Seen);
        int before = Seen();
        g.Cast(3, Named("Wayfinding"));
        bool dark = Enumerable.Range(0, g.Level.Width * g.Level.Height).Any(i => g.Level[i % g.Level.Width, i / g.Level.Width] is { MagicDark: true, Seen: true });
        expect(Seen() > before + 10 && !dark && wizard.CastsLeft("Intellect", 2) == wizard.MaxCasts("Intellect", 2) - 1 && g.Turns == 1, $"Wayfinding maps the squares around you ({before} to {Seen()}), but not magical darkness");

        g.ToggleTorch();
        bool unlit = !g.CarriesLight;
        int lit = g.Turns;
        g.Cast(2, Named("Lantern"));
        expect(unlit && g.CarriesLight && !g.TorchLit && g.LightName == "Bright" && g.LanternBearer == healer && Enumerable.Range(0, 4).All(i => !g.HoldsTorch(i)), "Lantern is as bright as a torch, with nobody holding one");
        g.Hide();
        bool hidden = !g.CarriesLight;
        g.Turn(1); g.Search();
        expect(hidden && g.CarriesLight, "it dims while hiding, and comes back");
        while (healer.Lantern > 0 && g.Turns < 400) g.Search();
        expect(!g.CarriesLight && g.Turns - lit == 150, "and lasts 150 turns");
        foreach (var c in g.Party) c.Hp = 5;
        g.Cast(2, Named("Circle of Mending"));
        expect(g.Party.All(c => c.Hp == 16), "Circle of Mending heals everyone at once, outside fights too");
        expect(!g.CanCast(3, Named("Star Darts")), "attack spells are only for fights");
    }

    static void Harm(string levels, Action<bool, string> expect)
    {
        var (g, b) = Masters(levels, "goblin", "goblin", "goblin", "ogre");
        var (wizard, fighter, thief, healer) = (Who(b, "Wizard"), Who(b, "Fighter"), Who(b, "Thief"), Who(b, "Healer"));
        var foes = b.Foes.OrderBy(f => f.Foe!.Kind == "ogre").ToList();
        var (one, two, three, ogre) = (foes[0], foes[1], foes[2], foes[3]);
        void Scene()
        {
            TurnOf(b, wizard);
            Put(wizard, 9, 7); Put(fighter, 8, 6); Put(thief, 9, 9); Put(healer, 8, 9);
            Put(one, 3, 7); Put(two, 4, 8); Put(three, 1, 6); Put(ogre, 1, 9);
            foreach (var u in b.Units) { u.Hp = u.MaxHp; u.Charms.Clear(); }
        }

        int slowed = 0, hurt = 0, odd = 0;
        for (int i = 0; i < 60; i++)
        {
            Scene(); b.Cast(Named("Frost Grip"), one.X, one.Y);
            if (one.Hp < one.MaxHp) hurt++;
            if (one.Slowed == 3) slowed++;
            if (one.Hp < one.MaxHp != one.Slowed > 0) odd++;
        }
        expect(hurt is > 35 and < 60 && odd == 0, $"Frost Grip slows whoever it hurts ({hurt} of 60)");

        int jumped = 0, far = 0;
        for (int i = 0; i < 60; i++) { Scene(); b.Cast(Named("Arc"), one.X, one.Y); if (two.Hp < two.MaxHp) jumped++; if (ogre.Hp < ogre.MaxHp || three.Hp < three.MaxHp) far++; }
        expect(jumped is > 35 and < 60 && far == 0, "Arc jumps to the nearest enemy, and no further");

        Scene(); Put(thief, 4, 6);
        var (low, high) = (99, 0);
        for (int i = 0; i < 60; i++)
        {
            Scene(); Put(thief, 4, 6);
            bool cast = b.Cast(Named("Fire Burst"), 4, 7);
            if (!cast || one.Hp == one.MaxHp || two.Hp == two.MaxHp || thief.Hp == thief.MaxHp || three.Hp < three.MaxHp || fighter.Hp < fighter.MaxHp) low = -1;
            low = Math.Min(low, one.MaxHp - one.Hp); high = Math.Max(high, one.MaxHp - one.Hp);
        }
        expect((low, high) == (6, 13), $"Fire Burst burns everyone in its 4 by 4 tiles for {low}-{high}, friends too, and nobody else");
        int tiles = Enumerable.Range(0, 256).Count(t => b.Covers(Named("Fire Burst"), 4, 7, t % 16, t / 16));
        bool Burns(int x, int y) => b.Covers(Named("Fire Burst"), 4, 7, x, y);
        expect(tiles == 16 && Burns(2, 6) && Burns(5, 9) && !Burns(6, 7), "the extra tiles are on the far side of where it is aimed");
        int self = 0;
        for (int t = 0; t < 256; t++) if (Battle.Distance(wizard.X, wizard.Y, t % 16, t / 16) >= 2 && b.Covers(Named("Fire Burst"), t % 16, t / 16, wizard.X, wizard.Y)) self++;
        expect(self == 0, "so wherever it is aimed, the caster isn't burned");
        Scene();
        expect(!b.ValidTarget(wizard, Named("Fire Burst"), 8, 7) && !b.ValidTarget(wizard, Named("Fire Burst"), 6, 6), "it can't be aimed right beside the caster, or where it would catch no enemy");

        Scene();
        for (int i = 0; i < 8; i++) b.Cast(Named("Star Storm"), ogre.X, ogre.Y);
        int dealt = ogre.MaxHp - ogre.Hp;
        expect(dealt is >= 16 and <= 24 && !b.Cast(Named("Star Storm"), ogre.X, ogre.Y) && wizard.Hero!.CastsLeft("Intellect", 3) == 2, $"Star Storm throws eight darts for one cast ({dealt} damage)");
        Scene(); b.Cast(Named("Star Storm"), ogre.X, ogre.Y);
        expect(!b.CanCast(wizard, Named("Star Darts")) && b.CanCast(wizard, Named("Star Storm")), "its darts aren't mixed up with Star Darts");
    }

    static void Hexes(string levels, Action<bool, string> expect)
    {
        var dice = new Dice();
        var (g, b) = Masters(levels, dice, "goblin", "goblin", "ogre");
        dice.Roll = 0;
        var (wizard, fighter, thief, healer) = (Who(b, "Wizard"), Who(b, "Fighter"), Who(b, "Thief"), Who(b, "Healer"));
        var foes = b.Foes.OrderBy(f => f.Foe!.Kind == "ogre").ToList();
        var (one, two, ogre) = (foes[0], foes[1], foes[2]);
        TurnOf(b, healer);
        Put(healer, 9, 7); Put(fighter, 6, 7); Put(thief, 9, 9); Put(wizard, 9, 6);
        Put(one, 2, 6); Put(two, 3, 6); Put(ogre, 5, 7);

        var usual = b.AttackOdds(ogre, fighter);
        b.Cast(Named("Blind"), ogre.X, ogre.Y);
        expect(b.AttackOdds(ogre, fighter).Solid == usual.Solid - 40, "the blinded hit 40% less often");
        healer.Acted = false;
        b.Cast(Named("Weaken"), ogre.X, ogre.Y);
        var weak = b.AttackOdds(ogre, fighter);
        expect(weak.Low < usual.Low / 2 + 1 && weak.High <= usual.High / 2 + 1, $"the weakened do half damage before armor ({usual.Low}-{usual.High} becomes {weak.Low}-{weak.High})");
        int turns = 0;
        for (int i = 0; i < 40; i++) { b.EndTurn(); if (b.Active == ogre && ogre.Has(Charm.Weaken) > 0) turns++; }
        expect(turns == 3 && ogre.Charms.Count == 0, "hexes last 3 of their turns");

        TurnOf(b, healer);
        b.Cast(Named("Sleep"), ogre.X, ogre.Y);
        expect(ogre.Asleep && b.Crowd(fighter) == 0, "a sleeper is no trouble to those beside it");
        int asleep = b.Round;
        for (int i = 0; i < 99 && b.Active != ogre; i++) b.EndTurn();
        expect(b.Round == asleep + 3 && !ogre.Asleep && ogre.Woken, $"left alone, a sleeper misses 3 turns (acted again {b.Round - asleep} rounds later)");
        TurnOf(b, healer);
        expect(!b.Cast(Named("Sleep"), ogre.X, ogre.Y) && !healer.Acted, "and can't be put to sleep again in that fight");
        b.Cast(Named("Sleep"), one.X, one.Y);
        healer.Acted = false;
        expect(one.Asleep && !b.Cast(Named("Sleep"), one.X, one.Y), "nor is a cast wasted on someone already asleep");
        Put(fighter, 2, 7);
        TurnOf(b, fighter); b.Attack(one);
        expect(one.Hp < one.MaxHp && !one.Asleep && (one.Woken || !one.Standing), "being hurt wakes a sleeper");
        one.Hp = one.MaxHp; one.Gone = false; Put(fighter, 6, 7);

        // Dread, in the same hall: enemies near the spot run, the others don't.
        TurnOf(b, healer);
        ogre.Hp = ogre.MaxHp; Put(ogre, 6, 6); Put(fighter, 9, 8);
        expect(b.Cast(Named("Dread"), 2, 6) && one.Has(Charm.Dread) == 2 && two.Has(Charm.Dread) == 2 && ogre.Charms.Count == 0 && fighter.Charms.Count == 0, "Dread frightens enemies within 2 tiles of a spot, and no friends");
        int hp = b.Heroes.Sum(h => h.Hp), closer = 0;
        for (int i = 0; i < 400 && b.Outcome == Outcome.None && (one.Has(Charm.Dread) > 0 || two.Has(Charm.Dread) > 0); i++)
        {
            var u = b.Active;
            if (u.IsHero || u == ogre) { b.EndTurn(); continue; }
            int from = b.Heroes.Min(h => Battle.Distance(u.X, u.Y, h.X, h.Y));
            b.MonsterStep();
            if (!u.Gone && b.Heroes.Min(h => Battle.Distance(u.X, u.Y, h.X, h.Y)) < from) closer++;
            if (u.Gone) break;
        }
        expect(b.Heroes.Sum(h => h.Hp) == hp && closer == 0, "the frightened run away, and attack nobody");

        // The undead and the mindless.
        dice.Roll = null;
        (g, b) = Masters(levels, dice, "skeleton", "ooze", "goblin");
        dice.Roll = 0;
        healer = Who(b, "Healer");
        TurnOf(b, healer);
        Put(healer, 9, 7); Put(Who(b, "Fighter"), 9, 8); Put(Who(b, "Thief"), 9, 9); Put(Who(b, "Wizard"), 9, 6);
        Unit Of(string kind) => b.Foes.First(f => f.Foe!.Kind == kind);
        Put(Of("skeleton"), 3, 6); Put(Of("ooze"), 3, 7); Put(Of("goblin"), 2, 7);
        b.Cast(Named("Dread"), 3, 7);
        expect(Of("goblin").Has(Charm.Dread) > 0 && Of("skeleton").Charms.Count == 0 && Of("ooze").Charms.Count == 0, "Dread frightens a goblin, but not the skeleton and ooze beside it");
        Of("goblin").Gone = true; healer.Acted = false;
        expect(!b.Cast(Named("Dread"), 3, 7) && !healer.Acted, "and can't be wasted on those who feel no fear");
        expect(!b.Cast(Named("Sleep"), 3, 6) && !b.Cast(Named("Sleep"), 3, 7) && !healer.Acted, "nor can Sleep, since they never sleep");
        expect(b.ValidTarget(healer, Named("Blind"), 3, 6) && b.ValidTarget(healer, Named("Weaken"), 3, 7) && b.ValidTarget(healer, Named("Slow"), 3, 6), "but Blind, Weaken and Slow work on them");
    }

    /// <summary>How often hexes are resisted, and what is left of them when they are.</summary>
    static void Resisting(string levels, Action<bool, string> expect)
    {
        var dice = new Dice();
        var (g, b) = Masters(levels, dice, "goblin", "ogre", "skeleton");
        var healer = Who(b, "Healer");
        healer.Hero!.Attributes["Spirit"] = 9;
        Unit Of(string kind) => b.Foes.First(f => f.Foe!.Kind == kind);
        var (goblin, ogre) = (Of("goblin"), Of("ogre"));
        int Chance(string spell, Unit to) => Battle.HexChance(healer, Named(spell), to);
        expect((Chance("Sleep", goblin), Chance("Weaken", goblin), Chance("Slow", goblin)) == (80, 80, 85), "with Spirit 9 and Hexes 3, Sleep, Weaken and Slow work on a goblin 80%, 80% and 85% of the time");
        expect((Chance("Sleep", ogre), Chance("Weaken", ogre), Chance("Slow", ogre)) == (60, 55, 60), "and on an ogre 60%, 55% and 60%");
        healer.Hero.Attributes["Spirit"] = 1; healer.Hero.Skills["Hexes"] = 1;
        expect(Chance("Slow", ogre) == 10 && Chance("Slow", goblin) == 35, "the weak-willed manage it far less often");
        (healer.Hero.Attributes["Spirit"], healer.Hero.Skills["Hexes"]) = (9, 3);
        var fighter = Who(b, "Fighter");
        expect(fighter.Resistance(Named("Sleep")) == fighter.Hero!.Attribute("Spirit") && fighter.Resistance(Named("Slow")) == fighter.Hero.Attribute("Endurance"), "characters resist with Spirit and Endurance");

        void Hex(string spell, int roll)
        {
            dice.Roll = null;
            TurnOf(b, healer);
            Put(healer, 9, 7); Put(fighter, 9, 8); Put(Who(b, "Thief"), 9, 9); Put(Who(b, "Wizard"), 9, 6);
            Put(goblin, 3, 6); Put(ogre, 4, 7); Put(Of("skeleton"), 3, 8);
            ogre.Charms.Clear(); goblin.Charms.Clear();
            dice.Roll = roll;
            b.Cast(Named(spell), ogre.X, ogre.Y);
        }
        Hex("Sleep", 59);
        expect(ogre.Asleep, "a roll just under the chance works");
        Hex("Sleep", 60);
        expect(!ogre.Asleep && !ogre.Woken && ogre.Slowed == 1 && ogre.Charms.Count == 1, "someone who resists Sleep is slowed for a round, and can still be put to sleep later");
        Hex("Blind", 99); int blind = ogre.Has(Charm.Blind);
        Hex("Weaken", 99); int weak = ogre.Has(Charm.Weaken);
        Hex("Slow", 99);
        expect((blind, weak, ogre.Slowed) == (1, 1, 1), "Blind, Weaken and Slow last 1 round on those who resist them");
        ogre.Slowed = 3; healer.Acted = false;
        b.Cast(Named("Slow"), ogre.X, ogre.Y);
        expect(ogre.Slowed == 3, "resisting never shortens what is already on them");
        Hex("Dread", 70);
        expect(goblin.Has(Charm.Dread) == 2 && ogre.Has(Charm.Dread) == 0 && ogre.Slowed == 1, "each of those Dread reaches resists it on their own");
        Hex("Slow", 99);
        int turns = 0;
        dice.Roll = null;
        for (int i = 0; i < 20; i++) { b.EndTurn(); if (b.Active == ogre && ogre.Slowed > 0) turns++; }
        expect(turns == 1, "a resisted hex covers exactly one of their turns");
    }

    static void Protection(string levels, Action<bool, string> expect)
    {
        var (g, b) = Masters(levels, "goblin", "goblin", "goblin");
        var (wizard, fighter, thief, healer) = (Who(b, "Wizard"), Who(b, "Fighter"), Who(b, "Thief"), Who(b, "Healer"));
        var foes = b.Foes.ToList();
        void Scene()
        {
            TurnOf(b, healer);
            Put(healer, 8, 7); Put(fighter, 6, 7); Put(thief, 9, 9); Put(wizard, 9, 6);
            Put(foes[0], 5, 7); Put(foes[1], 2, 6); Put(foes[2], 1, 8);
            foreach (var u in b.Units) { u.Hp = u.MaxHp; u.Charms.Clear(); u.Surprised = false; }
        }

        Scene();
        expect(b.Cast(Named("Shield Circle"), healer.X, healer.Y) && b.Heroes.All(h => h.Warded == 3) && foes.All(f => f.Charms.Count == 0), "Shield Circle wards everyone nearby");
        Scene(); Put(thief, 13, 9);
        b.Cast(Named("Shield Circle"), healer.X, healer.Y);
        expect(thief.Warded == 0, "but not those far away");

        Scene();
        b.Cast(Named("Thorns"), fighter.X, fighter.Y);
        TurnOf(b, foes[0]);
        b.Attack(fighter);
        expect(fighter.ThornDamage == 5 && foes[0].Hp == foes[0].MaxHp - 5, "thorns hurt whoever strikes, for 5");
        TurnOf(b, foes[0]);
        fighter.Enchant(Charm.Thorns, 3); foes[0].Hp = 2; int dealt = foes[0].Dealt;
        b.Attack(fighter);
        int xp = b.EarnedXp;
        if (b.Active == foes[0]) b.MonsterStep();
        expect(!foes[0].Standing && xp == 12 && b.Active != foes[0], "and can kill, which ends the monster's turn");

        (g, b) = Masters(levels, "goblin", "goblin", "goblin");
        (wizard, fighter, thief, healer) = (Who(b, "Wizard"), Who(b, "Fighter"), Who(b, "Thief"), Who(b, "Healer"));
        foes = b.Foes.ToList();
        Scene();
        int free = b.Reach(foes[0], 99, false).Count;
        b.Cast(Named("Hold the Line"), fighter.X, fighter.Y);
        expect(free > 10 && b.Reach(foes[0], 99, false).Count == 1 && b.Reach(foes[1], 99, false).Count > 10 && b.Reach(fighter, 9).Count > 10, "nobody beside the one who holds the line gets away, but others can move");
        expect(b.Reach(foes[1], 99, false).Values.All(w => w.From == (foes[1].X, foes[1].Y) || Battle.Distance(w.From.X, w.From.Y, fighter.X, fighter.Y) > 1), "and whoever comes beside them goes no further");

        Scene();
        int hurt = 0;
        foreach (var h in b.Heroes) h.Hp = 6;
        (thief.Hp, thief.DownRounds) = (0, 2);
        b.Cast(Named("Circle of Mending"), healer.X, healer.Y);
        foreach (var h in b.Heroes) hurt += h.Hp;
        expect(thief.Standing && hurt == 17 * 3 + 11, "Circle of Mending heals the whole party, and gets the fallen up");
        Scene(); fighter.Hp = 5; Put(healer, 7, 7); Put(foes[0], 7, 8);
        expect(b.Crowd(healer) == 1 && b.SpellSpoiled(healer, Named("Mending Touch")) == 0 && b.Cast(Named("Mending Touch"), fighter.X, fighter.Y) && fighter.Hp == 26, "Mending Touch heals 21, even with an enemy close by");
        Scene(); wizard.Hp = 5;
        expect(!b.ValidTarget(healer, Named("Mending Touch"), 6, 7) && b.ValidTarget(healer, Named("Mend"), 9, 6), "but only someone right beside them");

        // Second Wind.
        Scene();
        fighter.Enchant(Charm.Slow, 3);
        b.Cast(Named("Second Wind"), fighter.X, fighter.Y);
        int round = b.Round;
        var order = b.Units.SkipWhile(u => u != healer).Skip(1).FirstOrDefault(u => u.Standing);
        b.EndTurn();
        bool extra = b.Active == fighter && fighter.CanAct && fighter.StepsLeft > 0;
        b.EndTurn();
        expect(extra && fighter.Slowed == 3 && (order == null || (b.Active == order && b.Round == round)), "Second Wind gives an ally a turn right away, then the order carries on");
        int again = 0;
        for (int i = 0; i < b.Units.Count * 2; i++) { if (b.Active == fighter) again++; b.EndTurn(); }
        expect(again == 2, "just the once");
    }

    static void Places(string levels, Action<bool, string> expect)
    {
        var (g, b) = Masters(levels, "goblin", "goblin", "goblin archer");
        var (wizard, fighter, thief, healer) = (Who(b, "Wizard"), Who(b, "Fighter"), Who(b, "Thief"), Who(b, "Healer"));
        var foes = b.Foes.ToList();
        TurnOf(b, wizard);
        Put(wizard, 9, 7); Put(fighter, 6, 6); Put(thief, 9, 9); Put(healer, 9, 6);
        Put(foes[0], 2, 6); Put(foes[1], 2, 7); Put(foes[2], 1, 8);
        var swap = Named("Trade Places");
        expect(!b.Cast(swap, 2, 6) && !b.Cast(swap, 2, 6, foes[0]) && !wizard.Acted, "Trade Places needs two different people");
        expect(b.Cast(swap, 2, 6, wizard) && (wizard.X, wizard.Y, foes[0].X, foes[0].Y) == (2, 6, 9, 7), "and swaps a friend with an enemy, or even the caster");

        // With keys: the wizard swaps the two nearest people it can see.
        TurnOf(b, wizard);
        Put(wizard, 9, 7); Put(foes[0], 2, 6);
        var places = b.Units.Select(u => (u, u.X, u.Y)).ToList();
        var view = new BattleView(g);
        void Choose(string name)
        {
            int at = wizard.Hero!.Spells.Where(s => s.Fights).ToList().FindIndex(s => s.Name == name);
            for (int i = 0; i < at / 6; i++) view.Key(Keys.D0);
            view.Key(Keys.D1 + at % 6);
        }
        Choose("Trade Places");
        view.Key(Keys.F); bool waits = !wizard.Acted;
        view.Key(Keys.F);
        expect(waits && wizard.Acted && places.Count(p => (p.u.X, p.u.Y) != (p.X, p.Y)) == 2, "with keys, F chooses the first and then the second, and 0 turns to more spells");

        // Ice.
        TurnOf(b, wizard);
        Put(wizard, 9, 7); Put(fighter, 8, 6); Put(thief, 9, 9); Put(healer, 9, 6);
        Put(foes[0], 2, 6); Put(foes[1], 2, 7); Put(foes[2], 1, 8);
        int reach = b.Reach(foes[0], 99, false).Keys.Count(p => p.X > 6);
        bool saw = b.Sees(1, 8, 9, 7);
        double light = b.LightAt(4, 7);
        var tiles = b.IceTiles(wizard, Named("Ice Wall"), 6, 7);
        expect(b.Cast(Named("Ice Wall"), 6, 7) && tiles.Count is 4 or 5 && tiles.All(t => b.Iced(t.X, t.Y) && b[t.X, t.Y] == Tile.Wall), $"Ice Wall fills {tiles.Count} tiles across the hall");
        expect(reach > 5 && saw && b.Reach(foes[0], 99, false).Keys.All(p => !b.Iced(p.X, p.Y)) && !b.Sees(1, 8, 9, 7) && b.LightAt(4, 7) == light, "nobody shoots through it, but light shines through");
        int rounds = b.Round;
        while (b.Iced(6, 7) && b.Round < rounds + 10) b.EndTurn();
        expect(b.Active != null && b.Round - rounds is 3 && !b.Iced(6, 7), "and it melts after 3 rounds");
    }

    static void Pictures(string levels, string shots)
    {
        Size normal = new(1280, 800), small = new(884, 600);
        void Shot(string name, Size size, Game g, Overlay overlay = Overlay.None, int member = 0, BattleView? battle = null, TrainView? train = null)
        {
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) new Screen().Draw(ui, g, MainForm.CameraFor(g), 1, overlay, member, _ => { }, battle, train: train);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }

        var (g, b) = Masters(levels, "goblin", "goblin", "goblin", "ogre");
        var (wizard, healer, fighter, thief) = (Who(b, "Wizard"), Who(b, "Healer"), Who(b, "Fighter"), Who(b, "Thief"));
        var foes = b.Foes.ToList();
        void Aim(Unit u, string name, string shot, Size size)
        {
            TurnOf(b, u);
            b.Effects.Clear();
            Put(wizard, 9, 7); Put(fighter, 6, 6); Put(thief, 9, 9); Put(healer, 8, 8);
            Put(foes[0], 4, 6); Put(foes[1], 3, 7); Put(foes[2], 2, 6); Put(foes[3], 1, 8);
            var view = new BattleView(g);
            int at = u.Hero!.Spells.Where(s => s.Fights).ToList().FindIndex(s => s.Name == name);
            for (int i = 0; i < at / 6; i++) view.Key(Keys.D0);
            view.Key(Keys.D1 + at % 6);
            Shot(shot, size, g, battle: view);
            if (name == "Fire Burst") { view.Key(Keys.Right); view.Key(Keys.Right); Shot(shot + "-friend-small", small, g, battle: view); }
            if (name == "Trade Places") { view.Key(Keys.F); Shot(shot + "-second", normal, g, battle: view); }
        }
        Aim(wizard, "Fire Burst", "60-fire-burst", normal);
        Aim(wizard, "Ice Wall", "60-ice-aiming", normal);
        Aim(wizard, "Trade Places", "60-trade-places", normal);
        Aim(healer, "Dread", "60-dread-small", small);
        foes[0].Woken = foes[1].Woken = foes[2].Woken = true;
        Aim(healer, "Sleep", "60-sleep-small", small);
        Aim(healer, "Weaken", "60-weaken", normal);
        Aim(healer, "Weaken", "60-weaken-large", new Size(2560, 1600));
        // Everything at once.
        TurnOf(b, wizard);
        fighter.Enchant(Charm.Ward, 3); fighter.Enchant(Charm.Thorns, 3); fighter.Enchant(Charm.Hold, 3);
        foes[0].Enchant(Charm.Slow, 3); foes[1].Enchant(Charm.Blind, 3); foes[3].Enchant(Charm.Sleep, 3);
        b.Cast(Named("Ice Wall"), 3, 8);
        b.Effects.Clear();
        var done = new BattleView(g);
        Shot("61-magic-at-work", normal, g, battle: done);

        g = InTown(levels, 1350, 500);
        var t = new Training(g);
        foreach (int who in new[] { 2, 3 }) while (t.Train(who)) { }
        foreach (var (who, skill, ranks) in new[] { (3, "Elemental", 2), (3, "Arcane", 2), (2, "Restoration", 2), (2, "Warding", 2) }) for (int i = 0; i < ranks; i++) t.Adjust(who, Row(skill), 1);
        var trainers = new TrainView(g);
        Shot("62-train-skills-with-spells", normal, g, Overlay.Train, 3, train: trainers);
        trainers.Key(Keys.S, 3);
        for (int i = 0; i < 4; i++) trainers.Key(Keys.Down, 3);
        trainers.Key(Keys.Right, 3);
        Shot("62-train-spells", normal, g, Overlay.Train, 3, train: trainers);
        Shot("62-train-spells-small", small, g, Overlay.Train, 2, train: trainers);
        Shot("62-train-no-spells-small", small, g, Overlay.Train, 0, train: trainers);

        var (sheet, _) = Masters(levels, "rat");
        sheet.Battle = null; sheet.Level.Packs.Clear(); sheet.Party[2].Lantern = 140;
        Shot("63-sheet-all-spells", normal, sheet, Overlay.Sheet, 2);
        Shot("63-sheet-all-spells-small", small, sheet, Overlay.Sheet, 2);
        sheet.TorchLit = false;
        Shot("64-lantern", normal, sheet);
        var create = new CreateScreen(_ => { }, () => { });
        create.UseReadyMade();
        create.Key(Keys.Tab); create.Key(Keys.Tab);
        for (int i = 0; i < PointsView.Rows + 1; i++) create.Key(Keys.Down);
        create.Key(Keys.Left);
        foreach (var (name, size) in new[] { ("65-create-spells", normal), ("65-create-spells-small", small) })
        {
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) create.Draw(ui);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
    }
}
