namespace DungeonCrawler;

/// <summary>Tests for combat, and automatic fights that show how hard the monsters are.</summary>
static class BattleChecks
{
    static List<Character> Classic() => Party.ReadyMade();

    /// <summary>A different party, with a mace and only one kind of healing magic, to see how others get on.</summary>
    static List<Character> Others()
    {
        static Character Make(string name, Dictionary<string, int> a, Dictionary<string, int> s) { var c = new Character { Name = name, Attributes = a, Skills = s }; c.Outfit(); return c; }
        return
        [
            Make("Brann", new() { ["Strength"] = 7, ["Endurance"] = 7, ["Spirit"] = 5, ["Intellect"] = 3 }, new() { ["Bludgeons"] = 1, ["Shields"] = 1, ["Armor"] = 1 }),
            Make("Wren", new() { ["Perception"] = 7, ["Agility"] = 7 }, new() { ["Ranged"] = 1, ["Stealth"] = 1, ["Thievery"] = 1 }),
            Make("Odile", new() { ["Spirit"] = 7, ["Intellect"] = 6, ["Endurance"] = 5, ["Perception"] = 5 }, new() { ["Restoration"] = 2 }),
            Make("Cassian", new() { ["Intellect"] = 7, ["Perception"] = 6, ["Spirit"] = 5, ["Agility"] = 5 }, new() { ["Elemental"] = 2 })
        ];
    }

    static Game NewGame(string levels, List<Character> party, int depth, int x, int y, int seed)
    {
        var g = new Game(levels, party) { Random = new Random(seed), Depth = depth };
        foreach (var l in g.Levels) l.Packs.Clear();
        (g.X, g.Y) = (x, y);
        return g;
    }

    static Pack Group(int x, int y, params string[] kinds) =>
        new() { X = x, Y = y, HomeX = x, HomeY = y, Hunting = true, Heard = true, Members = kinds.Select(k => new Monster { Kind = k, Hp = Rules.Current.Monster(k)!.Hp }).ToList() };

    static void Put(Unit u, int x, int y) => (u.X, u.Y) = (x, y);

    static Battle Start(Game g, Pack p, Dir toward, bool caught = false, bool unaware = false)
    {
        g.Level.Packs.Add(p);
        return g.Battle = new Battle(g, p, toward, caught, unaware, g.Random, Math.Abs(p.X - g.X) + Math.Abs(p.Y - g.Y) == 2);
    }

    public static void Run(string levels, Action<bool, string> expect, string? shots)
    {
        // The guard room door on level 1: the party in the corridor, goblins beyond the doorway.
        var g = NewGame(levels, Classic(), 0, 5, 8, 1);
        g.Level[5, 8].Sides[(int)Dir.East].IsOpen = true;
        var b = Start(g, Group(6, 8, "goblin", "goblin", "goblin archer"), Dir.East);
        expect(b.Units.Count == 7 && b.Units.All(u => b[u.X, u.Y] == Tile.Floor) && b.Units.Select(u => (u.X, u.Y)).Distinct().Count() == 7, "everyone starts on their own patch of floor");
        expect((b[10, 6], b[10, 7], b[10, 8], b[10, 9]) == (Tile.Wall, Tile.Floor, Tile.Floor, Tile.Wall), "an open door is two tiles wide");
        expect(b.Heroes.Where(h => h.Name is "Fighter").All(h => h.X == 8), "the fighter starts in front");
        expect(b.Foes.All(f => f.X > 10), "monsters start on their own side of the door");
        expect(Enumerable.Range(0, 16).Any(i => b[i, 0] == Tile.Exit || b[0, i] == Tile.Exit || b[i, 15] == Tile.Exit), "there are ways to escape");

        Unit Find(string name) => b.Units.First(u => u.Name.EndsWith(name));
        var (fighter, thief, wizard, goblin) = (Find("Fighter"), Find("Thief"), Find("Wizard"), Find("goblin 1"));
        // A strong fighter with a mace, whatever the ready-made one carries.
        fighter.Hero!.Attributes = new() { ["Strength"] = 8, ["Endurance"] = 6 };
        fighter.Hero.Skills = new() { ["Bludgeons"] = 1, ["Shields"] = 1, ["Armor"] = 1 };
        fighter.Hero.Outfit();
        wizard.Hero!.Weapon = "Cudgel";
        void Put(Unit u, int x, int y) => (u.X, u.Y) = (x, y);
        foreach (var u in b.Units.ToList()) u.Gone = u != fighter && u != thief && u != wizard && u != goblin;
        g.Bearer = wizard.Index;       // somebody has to hold the light
        Put(goblin, 8, 7); Put(fighter, 7, 7); Put(thief, 6, 6); Put(wizard, 7, 8);
        expect(b.AttackOdds(fighter, goblin) is { Solid: 65, Glance: 20, Miss: 15 }, "fighter against goblin: 65 / 20 / 15");
        expect(b.AttackOdds(wizard, goblin) is { Solid: 40, Glance: 20, Miss: 40 }, "wizard with a cudgel: 40 / 20 / 40");
        Put(wizard, 6, 8);
        expect(!b.CanAttack(wizard, goblin), "which doesn't reach anyone further away");
        wizard.Hero.Pack.Add("Sling");
        expect(b.Weapon(wizard, goblin).Name == "Sling" && b.CanAttack(wizard, goblin) && b.AttackOdds(wizard, goblin) is { Solid: 15, Low: 2, High: 4 }, "without any training in Ranged, a sling hardly ever hits: 15%");
        wizard.Hero.Skills["Ranged"] = 1;
        expect(b.AttackOdds(wizard, goblin).Solid == 45, "one rank makes that 45%");
        wizard.Hero.Skills["Ranged"] = 0;
        int bow = thief.Hero!.HandlingHit(Rules.Current.Item("Longbow")!, false);
        expect(bow == 2 * Rules.Current.Combat.UntrainedHit, "a trained archer is only a little clumsy with a bow beyond their skill");
        Put(wizard, 7, 8);
        expect(b.Weapon(wizard, goblin).Name == "Cudgel" && b.Weapon(thief, goblin).Name == "Shortbow", "and the cudgel up close; archers just use their bow");
        expect(b.AttackOdds(fighter, goblin) is { Low: 5, High: 9 }, "a mace does 3-7, plus 2 for Strength 8");
        fighter.Hero!.Skills["Blades"] = 1; fighter.Hero.Weapon = "Short Sword";
        expect(b.AttackOdds(fighter, goblin) is { Solid: 65, Low: 5, High: 9 }, "swords hit with Strength too: 65%, and 4-8 plus 2, less 1 for armor");
        Put(thief, 8, 6); thief.Hero!.Weapon = "Dagger"; thief.Hero.Skills["Blades"] = 1;
        expect(b.AttackOdds(thief, goblin) is { Solid: 55, Low: 3, High: 5 }, "a dagger uses the thief's Agility, which is higher than their Strength");
        int open = b.AttackOdds(goblin, thief).Solid;
        thief.Hero.Attributes["Agility"] = 8; thief.Hero.Armor = "Leather Armor";
        expect(b.AttackOdds(goblin, thief).Solid == open - 10, "Agility makes you harder to hit");
        thief.Hero.Armor = "Chain Shirt"; expect(b.AttackOdds(goblin, thief).Solid == open, "but chain only lets 6 of it count");
        thief.Hero.Armor = "Plate Armor"; expect(b.AttackOdds(goblin, thief).Solid == open + 10, "and plate 4");
        thief.Hero.Attributes["Agility"] = 6; thief.Hero.Skills["Blades"] = 0; thief.Hero.Outfit();
        Put(thief, 6, 6);
        fighter.Hero.Skills["Blades"] = 0; fighter.Hero.Weapon = "Mace";
        var before = (fighter.Hero!.Weapon, wizard.Hero!.Armor);
        fighter.Hero.Weapon = "Two-Handed Sword";
        expect(b.AttackOdds(fighter, goblin).Solid == 5 && fighter.Hero.Lacks(Rules.Current.Item("Two-Handed Sword")!).Count == 2, "an untrained fighter can swing a two-handed sword, but hardly ever hits");
        wizard.Hero.Armor = "Plate Armor";
        expect(b.SpellFailure(wizard) == 95 && wizard.MaxSteps == 1, "a weak, untrained wizard in plate can barely walk or cast");
        int fizzled = 0;
        for (int i = 0; i < 40; i++)
        {
            while (b.Active != wizard) b.EndTurn();
            (goblin.Hp, wizard.Acted) = (18, false);
            if (b.Cast(wizard.Hero.Spells.First(), goblin.X, goblin.Y) && goblin.Hp == 18 && g.Log[^1].Text.Contains("fizzles")) fizzled++;
        }
        expect(fizzled is >= 33 and < 41, "almost every spell fizzles");
        wizard.Hero.Attributes["Strength"] = 8; wizard.Hero.Skills["Armor"] = 3;
        expect(b.SpellFailure(wizard) == 0 && wizard.MaxSteps == 4, "a strong, trained one casts freely, and only feels the weight");
        wizard.Hero.Attributes["Strength"] = 4; wizard.Hero.Skills["Armor"] = 0;
        (fighter.Hero.Weapon, wizard.Hero.Armor) = before;
        goblin.Hp = 18;
        expect(b.AttackOdds(thief, goblin) is { Solid: 60, Glance: 20, Miss: 20 }, "thief with a bow: 60 / 20 / 20");
        int near = b.AttackOdds(thief, goblin).Solid;
        Put(thief, 7, 6);
        expect(b.Weapon(thief, goblin).Name == "Fists", "an archer with nothing else has only fists for someone right beside them");
        thief.Hero!.Pack.Add("Cudgel");
        expect(b.Weapon(thief, goblin).Name == "Cudgel" && b.AttackOdds(thief, goblin) is { Solid: 40, Low: 1 or 2 }, "a bow is no use against someone right beside you, so archers draw a cudgel");
        thief.Hero.Skills["Ranged"] = 2;
        expect(b.Weapon(thief, goblin).Name == "Cudgel", "rank 2 in Ranged doesn't change that");
        thief.Hero.Skills["Ranged"] = 3;
        expect(b.Weapon(thief, goblin).Name == "Shortbow" && b.AttackOdds(thief, goblin).Solid == near + 10 - 30, "but from rank 3 they can shoot, at -30%");
        thief.Hero.Skills["Ranged"] = 1;
        var second = Find("goblin 2");
        (second.Gone, second.X, second.Y) = (false, 6, 8);
        expect(b.Weapon(thief, second).Name == "Shortbow" && b.AttackOdds(thief, second).Solid == near - 30, "shooting past an enemy beside you is 30% harder");
        expect(b.SpellOdds(wizard, wizard.Hero.Spells.First(s => s.Name == "Firebolt"), goblin).Solid == 60, "Firebolt doesn't mind enemies close by");
        second.Gone = true;
        Put(thief, 7, 3); int lit = b.AttackOdds(thief, goblin).Solid, close = b.AttackOdds(fighter, goblin).Solid;
        var wallLights = Enumerable.Range(0, g.Level.Width * g.Level.Height).SelectMany(i => g.Level[i % g.Level.Width, i / g.Level.Width].Torches).Where(t => t is { Lit: true }).ToList();
        foreach (var t in wallLights) t!.Lit = false;
        bool torchWasLit = g.TorchLit; g.TorchLit = false; g.Level.UpdateLight();
        expect(b.InShadow(goblin) && b.AttackOdds(thief, goblin).Solid == lit + Rules.Current.Combat.DarkHit && b.AttackOdds(fighter, goblin).Solid == close, "shadow makes it harder to shoot someone, but not to strike them up close");
        foreach (var t in wallLights) t!.Lit = true;
        g.TorchLit = torchWasLit; g.Level.UpdateLight();
        Put(thief, 7, 6);
        goblin.Braced = true; expect(b.AttackOdds(fighter, goblin).Solid == 50, "bracing makes you harder to hit"); goblin.Braced = false;

        expect(goblin.Wound == Wound.Healthy && fighter.MaxSteps == 4 && thief.MaxSteps == 5, "Agility 6 gives a fifth step");
        fighter.Hp = 14; expect(fighter.Wound == Wound.Wounded && fighter.MaxSteps == 3 && b.AttackOdds(fighter, goblin).Solid == 55, "wounded at half: one step less, 10% less likely to hit");
        fighter.Hp = 7; fighter.StepsLeft = 3; fighter.Moved = fighter.Acted = false;
        expect(fighter.Wound == Wound.Critical && fighter.CanMove && fighter.CanAct, "critical at a quarter: may still move or act");
        fighter.Moved = true; expect(!fighter.CanAct, "but not act after moving");
        fighter.Moved = false; fighter.Acted = true; expect(!fighter.CanMove, "or move after acting");
        fighter.Hp = 28; fighter.Acted = false; expect(fighter.Wound == Wound.Healthy && fighter.MaxSteps == 4, "healing lifts the penalties");
        fighter.Warded = 3; expect(b.Blocks(fighter) == (g.HoldsTorch(0) ? 5 : 6), "a ward adds 3 to what armor and shield block");
        fighter.Warded = 0;
        expect(!b.Sees(8, 7, 12, 6 + 8) , "walls block sight");

        Put(thief, 6, 6);
        var bones = new Unit { Foe = new Monster { Kind = "skeleton", Hp = 2 }, X = 8, Y = 8 };
        expect(bones.Wound == Wound.Healthy, "skeletons ignore wounds");
        expect(b.AttackOdds(fighter, bones).Damage > b.AttackOdds(fighter, goblin).Damage && b.AttackOdds(thief, bones).Damage < b.AttackOdds(thief, goblin).Damage, "maces crush bones, arrows barely scratch them");

        WardsLast(levels, expect);
        CloseQuarters(levels, expect);
        MageSpells(levels, expect);
        Bracing(levels, expect);
        Habits(levels, expect);
        Smashing(levels, expect);
        MarchingOrder(levels, expect);

        NewMonsters(levels, expect);

        // Falling, being helped, and dying.
        g = NewGame(levels, Classic(), 0, 5, 4, 3);
        b = Start(g, Group(4, 4, "rat"), Dir.West);
        var hero = b.Heroes.First(h => h.Name == "Wizard");
        hero.Hp = 0; hero.DownRounds = 3;
        expect(hero.Down && !hero.Standing, "nobody dies the moment they fall");
        b.Foes.First().Hp = 1000;       // it can't be beaten, so rounds pass
        for (int i = 0; i < 200 && !hero.Hero!.Dead; i++) b.EndTurn();
        expect(hero.Hero!.Dead && b.Round is >= 3 and <= 5, "without help they die after 3 rounds");
        hero.Hero.Dead = false; hero.DownRounds = 3; hero.Stable = true;
        for (int i = 0; i < 60; i++) b.EndTurn();
        expect(!hero.Hero.Dead, "with help they hold on");
        b.Foes.First().Hp = 0; b.EndTurn(); g.FinishBattle();
        expect(hero.Hp == 1 && g.Battle == null && g.Xp == 0 && g.Level.Packs.Count == 0, "and are back on their feet after a win");

        // Losing.
        g = NewGame(levels, Classic(), 1, 6, 7, 4);
        b = Start(g, Group(5, 7, "goblin"), Dir.West);
        g.Gold = 41;
        foreach (var h in b.Heroes) h.Hp = 0;
        b.EndTurn(); g.FinishBattle();
        expect(g.Gold == 21, "losing costs half the party's gold");
        expect(b.Outcome == Outcome.Lost && g.InTown && g.Party.All(c => !c.Dead && c.Hp > 0), "a beaten party wakes in town");

        // Finding gold.
        g = NewGame(levels, Classic(), 0, 1, 1, 6);
        b = Start(g, Group(1, 0, "skeleton"), Dir.North);
        RunFight(b); g.FinishBattle();
        expect(b.Outcome == Outcome.Won && g.Gold == Rules.Current.Monster("skeleton")!.Gold && g.Gold > 0, "winning finds the gold on whoever was killed");

        // Running into monsters.
        g = NewGame(levels, Classic(), 0, 5, 4, 5);
        g.Facing = Dir.West;
        var pack = Group(3, 4, "rat", "rat"); pack.Hunting = false; pack.Heard = false; pack.Resting = 1;
        g.Level.Packs.Add(pack);
        g.Turn(0);
        expect(pack.Visible, "monsters in the torchlight are seen");
        g.Move(0); expect(g.Battle == null && pack.Hunting == false, "resting monsters don't notice you");
        g.Wait(); expect(g.Battle != null && (g.X, g.Y) == (4, 4), "hungry ones come for you, without entering your square");

        SavedMidFight(levels, expect);
        Patrols(levels, expect);
        Listening(levels, expect);
        FromADistance(levels, expect);
        Hiding(levels, expect);
        WithinReach(levels, expect);
        Balance(levels);
        if (shots != null) Pictures(levels, shots, expect);
    }

    /// <summary>What the party is told about a group behind their backs, at different levels of Perception.</summary>
    static void Listening(string levels, Action<bool, string> expect)
    {
        Game g = null!;
        Pack pack = null!;
        void Place(int squares)
        {
            var walk = g.Level.Distances(g.X, g.Y, true);
            var spots = from y in Enumerable.Range(0, g.Level.Height) from x in Enumerable.Range(0, g.Level.Width)
                        where walk[x, y] == squares && (x - g.X) * Dirs.Dx[(int)g.Facing] + (y - g.Y) * Dirs.Dy[(int)g.Facing] <= 0
                        select (x, y);
            (pack.X, pack.Y) = (pack.HomeX, pack.HomeY) = spots.First();
            pack.Hunting = false; pack.Resting = 100;
        }
        string Hear(int perception, int squares, params string[] kinds)
        {
            g = NewGame(levels, Classic(), 0, 7, 8, 0);
            g.TorchLit = false;
            foreach (var c in g.Party) c.Attributes["Perception"] = perception;
            pack = Group(0, 0, kinds); pack.Heard = false;
            g.Level.Packs.Add(pack);
            Place(squares);
            return Turn();
        }
        string Turn()
        {
            int before = g.Said;
            g.Wait();
            return string.Join(" ", g.Log.TakeLast(g.Said - before).Select(l => l.Text).Where(t => !t.StartsWith("You wait")));
        }
        string[] band = ["goblin", "goblin", "goblin archer"];
        void Told(string heard, string start, string end) => expect(heard.StartsWith(start) && heard.EndsWith(end), $"\"{heard}\"");

        Told(Hear(4, 2, band), "You hear muttering somewhere near.", "somewhere near.");
        // With Perception 9, every square closer tells one thing more.
        Told(Hear(9, 7, band), "You hear muttering somewhere near.", "somewhere near.");
        expect(pack.Detail == Hearing.Noise, "at the edge of hearing there is only a noise, however sharp the ears");
        string six = Hear(9, 6, band);
        expect(six.StartsWith("You hear muttering to the ") && !six.Contains("sounds like") && pack.Detail == Hearing.Direction, $"\"{six}\"");
        Told(Hear(9, 5, band), "You hear muttering to the ", ". It sounds like goblins.");
        Told(Hear(9, 4, band), "You hear muttering to the ", ". It sounds like a few goblins.");
        Told(Hear(9, 3, band), "You hear muttering to the ", ". It sounds like 2 goblins and a goblin archer.");
        // Everyone else gets there later.
        Told(Hear(5, 3, band), "You hear muttering somewhere near.", "somewhere near.");
        Told(Hear(5, 2, band), "You hear muttering to the ", ".");
        Told(Hear(6, 2, band), "You hear muttering to the ", ". It sounds like goblins.");
        Told(Hear(7, 2, "skeleton"), "You hear the click of bones to the ", ". It sounds like a single skeleton.");
        expect(Hear(7, 6, band) == "", "nothing is heard beyond Perception minus 2 squares");
        Hear(8, 6, band); Place(2);
        Told(Turn(), "Now you can make out 2 goblins and a goblin archer to the ", ".");
        Place(5);
        expect(Turn() == "" && pack.Detail == Hearing.Exact, "they remember what they heard, and aren't told twice");

        // Gargoyles stand like statues.
        expect(Hear(9, 2, "gargoyle", "gargoyle") == "" && !pack.Heard, "nobody hears a gargoyle standing still two squares away");
        pack.HomeX = -1;
        Told(Turn(), "You hear grinding stone to the ", ".");
        Told(Hear(9, 1, "gargoyle", "gargoyle"), "You hear grinding stone to the ", ". It sounds like 2 gargoyles.");
        expect(Hear(9, 2, "gargoyle", "goblin") != "", "but its company gives it away");
    }

    /// <summary>The green tiles must promise exactly what a character can really do this turn.</summary>
    static void WithinReach(string levels, Action<bool, string> expect)
    {
        int right = 0, wrong = 0, near = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            var g = NewGame(levels, Classic(), 0, 5, 4, seed);
            var b = Start(g, Group(3 + seed % 2, 4, "goblin"), Dir.West);
            var foe = b.Foes.First();
            foreach (var h in b.Heroes.ToList())
            {
                while (b.Active != h) b.EndTurn();
                int range = b.AttackRange(h);
                var reach = b.InReach(h, range);
                near += b.InReach(h, range, false).Count(p => !reach.Contains(p));
                var stops = b.Reach(h, h.StepsLeft).Keys.Where(p => b[p.X, p.Y] == Tile.Floor).Append((h.X, h.Y)).ToList();
                var (hx, hy, fx, fy) = (h.X, h.Y, foe.X, foe.Y);
                for (int i = 0; i < 256; i += 7)
                {
                    (foe.X, foe.Y) = (i % 16, i / 16);
                    if (b[foe.X, foe.Y] != Tile.Floor || b.Units.Any(u => u != foe && u.Standing && (u.X, u.Y) == (foe.X, foe.Y))) continue;
                    bool can = false;
                    foreach (var p in stops) { (h.X, h.Y) = p; can |= p != (foe.X, foe.Y) && (b.CanAttack(h, foe) || h.Hero!.Spells.Any(s => s.Harms && b.ValidTarget(h, s, foe.X, foe.Y))); }
                    (h.X, h.Y) = (hx, hy);
                    if (can == reach.Contains((foe.X, foe.Y))) right++; else wrong++;
                }
                (foe.X, foe.Y) = (fx, fy);
            }
        }
        expect(right > 500 && wrong == 0 && near == 0, $"the green tiles match what can really be attacked ({right} right, {wrong} wrong)");

        var game = NewGame(levels, Classic(), 0, 5, 4, 1);
        var fight = Start(game, Group(3, 4, "goblin"), Dir.West);
        var thief = fight.Heroes.First(h => h.Name == "Thief");
        while (fight.Active != thief) fight.EndTurn();
        int fresh = fight.InReach(thief, 9).Count;
        thief.Hp = 1;
        expect(fight.InReach(thief, 9).Count < fresh, "someone badly hurt can't walk and then attack");
        thief.Acted = true;
        expect(fight.InReach(thief, 9).Count == 0, "and nobody attacks twice");
    }

    /// <summary>Noticing the party, and being attacked from two squares away.</summary>
    static void FromADistance(string levels, Action<bool, string> expect)
    {
        (Game, Pack) Facing(int squares, int seed = 1, params string[] kinds)
        {
            var g = NewGame(levels, Classic(), 0, 5, 4, seed);
            g.Facing = Dir.West;
            var pack = Group(5 - squares, 4, kinds.Length > 0 ? kinds : ["rat", "rat", "rat"]);
            (pack.Hunting, pack.Heard) = (false, false);
            g.Level.Packs.Add(pack);
            g.Turn(0);
            return (g, pack);
        }

        // Some notice at once and others don't, more often in the light, and less often with a stealthy guide.
        int Noticed(int squares, bool torch, int stealth)
        {
            int count = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                var (g, pack) = Facing(squares, seed);
                for (int i = 0; i < g.Level.Width * g.Level.Height; i++) foreach (var t in g.Level[i % g.Level.Width, i / g.Level.Width].Torches) if (t != null) t.Lit = false;
                g.Level.UpdateLight();
                g.TorchLit = torch;
                foreach (var c in g.Party) c.Skills["Stealth"] = stealth;
                g.Wait();
                if (pack.Hunting) count++;
            }
            return count * 100 / 300;
        }
        int close = Noticed(2, true, 0), far = Noticed(3, true, 0), dark = Noticed(2, false, 0), sly = Noticed(2, true, 3);
        expect(close is > 65 and < 85 && far < close && dark < close - 15 && sly < close - 15, $"monsters 2 squares away notice you {close}% of the time, {far}% at 3 squares, {dark}% in the dark, {sly}% with Stealth 3");

        var (game, rats) = Facing(2);
        expect(game.InRange == rats, "monsters two squares ahead can be attacked from there");
        game.AttackFromHere();
        var b = game.Battle!;
        expect(b != null && game.Turns == 1 && b.Units.All(u => b[u.X, u.Y] == Tile.Floor) && b.Units.Select(u => (u.X, u.Y)).Distinct().Count() == 7, "that starts a fight, with everyone on the floor");
        int apart = b!.Heroes.Min(h => b.Foes.Min(f => Battle.Distance(h.X, h.Y, f.X, f.Y)));
        expect(apart == 8 && b.Foes.All(f => f.Surprised), $"{apart} tiles apart, and by surprise");
        foreach (var h in b.Heroes) h.Gone = true;
        b.EndTurn(); game.FinishBattle();
        rats.Resting = 0; (rats.X, rats.Y) = (game.X - 2, game.Y); rats.Visible = true;
        expect(rats.Wary && game.InRange == null, "but only once: after getting away, the survivors are on their guard");
        game.AttackFromHere();
        expect(game.Battle == null, "and can't be attacked from a distance again");
        var save = game.Save().Copy();
        expect(new Game(levels, save.Party, save).Level.Packs.Single().Wary, "which saved games remember");

        (game, rats) = Facing(2); rats.Hunting = true; game.AttackFromHere();
        expect(game.Battle!.Foes.All(f => !f.Surprised), "monsters that noticed you aren't surprised");
        (game, rats) = Facing(3);
        expect(game.InRange == null, "three squares is too far");
        (game, rats) = Facing(2); game.Turn(1);
        expect(game.InRange == null, "and you have to face them");
        (game, rats) = Facing(2); game.Level.Packs.Add(Group(4, 4, "rat")); game.Turn(0);
        expect(game.InRange != rats, "with nobody in between");
    }

    static void Hiding(string levels, Action<bool, string> expect)
    {
        (Game, Pack) Near(int squares, int seed, bool wallTorches, Action<Game>? change = null, params string[] kinds)
        {
            var g = NewGame(levels, Classic(), 0, 5, 4, seed);
            g.Facing = Dir.West;
            if (!wallTorches) for (int i = 0; i < g.Level.Width * g.Level.Height; i++) foreach (var t in g.Level[i % g.Level.Width, i / g.Level.Width].Torches) if (t != null) t.Lit = false;
            g.Level.UpdateLight();
            var pack = Group(5 - squares, 4, kinds.Length > 0 ? kinds : ["goblin", "goblin"]);
            (pack.Hunting, pack.Heard) = (false, false);
            g.Level.Packs.Add(pack);
            change?.Invoke(g);
            g.Turn(0);
            return (g, pack);
        }
        int Found(int squares, Action<Game>? change = null)
        {
            int count = 0;
            for (int seed = 0; seed < 400; seed++) { var (g, p) = Near(squares, seed, false, change); g.Hide(); if (p.Hunting || g.Battle != null) count++; }
            return count * 100 / 400;
        }
        int beside = Found(1), two = Found(2), clanking = Found(1, g => { foreach (var c in g.Party) { c.Pack.Add("Plate Armor"); c.Armor = "Plate Armor"; } }), clumsy = Found(1, g => { foreach (var c in g.Party) c.Skills.Remove("Stealth"); });
        expect(two < beside && beside < clumsy && clumsy < clanking && two < 12 && beside < 20, $"hiding in the dark, monsters find you {beside}% of the time from the next square and {two}% from 2 squares; {clumsy}% without Stealth, {clanking}% in plate armor");

        var (game, pack) = Near(2, 3, true);
        pack.Resting = 100;
        game.Hide();
        expect(game.Hidden && !game.TorchLit && game.Turns == 1, "hiding puts out the torch and takes a turn");
        game.Turn(1); game.Turn(-1); game.Wait(); game.Hide();
        expect(game.Hidden && game.Turns == 3, "looking around and waiting keeps you hidden");
        var save = game.Save().Copy();
        expect(new Game(levels, save.Party, save).Hidden, "and so does saving");
        game.Move(2);
        expect(!game.Hidden, "moving doesn't");

        (game, pack) = Near(2, 3, true); pack.Hunting = true; game.Hide();
        expect(!game.Hidden && game.TorchLit && game.Turns == 0, "you can't hide from monsters that are watching you");

        // A group that has gone by: half its XP, once, and the other half for beating it later.
        (game, pack) = Near(2, 3, false); pack.Resting = 0;
        bool passed = false;
        for (int seed = 0; seed < 50 && !passed; seed++)
        {
            (game, pack) = Near(2, seed, false);
            game.Hide();
            if (!game.Hidden) continue;
            (pack.X, pack.Y) = (0, 9);
            game.Wait();
            passed = game.Hidden;
        }
        int half = Rules.Current.Monster("goblin")!.Xp;
        expect(passed && pack.Slipped && game.Xp == half, "monsters that pass by are worth half their XP");
        (pack.X, pack.Y) = (3, 4); pack.Hunting = false; game.Wait(); (pack.X, pack.Y) = (0, 9); game.Wait();
        expect(game.Xp == half, "but only once");
        game.Level.Packs.Clear();
        var b = game.Battle = new Battle(game, pack, Dir.West, false, false, game.Random);
        foreach (var f in b.Foes) f.Hp = 0;
        b.EarnedXp = 2 * half; b.EndTurn(); game.FinishBattle();
        expect(game.Xp == 2 * half, "beating them later earns the other half");

        // Hunted, but out of sight: they search where they last saw you, then give up.
        int gaveUp = 0, caught = 0, ambushed = 0, searched = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            (game, pack) = Near(5, seed, false);
            (game.X, game.Y) = (7, 6);
            (pack.X, pack.Y, pack.Hunting, pack.SeenX, pack.SeenY) = (2, 4, true, 5, 4);
            bool looked = false;
            game.Hide();
            if (!game.Hidden && !pack.Found) { expect(false, "there was nobody watching"); break; }
            for (int i = 0; i < 30 && game.Battle == null && pack.Hunting; i++) { game.Wait(); looked |= (pack.X, pack.Y) == (5, 4); }
            if (looked) searched++;
            if (game.Battle != null) { caught++; if (game.Battle.Units.Any(u => u.Surprised)) ambushed++; } else gaveUp++;
        }
        expect(gaveUp > 50 && searched > 90, $"hunters search where they last saw you ({searched} in 100), and lose you {gaveUp} times in 100 when you hide out of sight");

        // The level 1 patrol, going by for 60 turns while the party hides off its path, or right on it.
        (int Passed, int Caught) Patrolled(int x, int y)
        {
            int passed = 0, met = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var g = NewGame(levels, Classic(), 0, x, y, seed);
                var p = Group(7, 8, "goblin", "goblin", "goblin archer"); (p.Patrol, p.Hunting, p.Heard) = (true, false, false);
                g.Level.Packs.Add(p);
                g.Hide();
                for (int i = 0; i < 60 && g.Battle == null && g.Hidden && !p.Slipped; i++) g.Wait();
                if (p.Slipped) passed++; else if (g.Battle != null || !g.Hidden) met++;
            }
            return (passed, met);
        }
        foreach (var (x, y) in new[] { (5, 4), (6, 5), (4, 5), (5, 5), (4, 7), (8, 5) })
            if (Patrolled(x, y) is var (passes, finds)) Console.WriteLine($"     hiding at {x},{y} from the patrol: passes by {passes}, finds you {finds}, never comes near {100 - passes - finds}");
        for (int seed = 0; seed < 40; seed++)
        {
            (game, pack) = Near(1, seed, false); game.Hide();
            for (int i = 0; i < 60 && game.Battle == null; i++) { if (!pack.Hunting) (pack.X, pack.Y) = (4, 4); game.Wait(); }
            if (game.Battle != null) { caught++; if (game.Battle.Units.Any(u => u.Surprised)) ambushed++; }
        }
        expect(caught > 20 && ambushed == 0, $"being found is a fair fight ({caught} fights, {ambushed} ambushes)");
        game = Near(2, 1, false).Item1; game.Level.Packs[0].Resting = 100; game.Hide(); game.Level.Packs[0].Visible = true; game.AttackFromHere();
        expect(game.Battle is { } fight && fight.Foes.All(f => f.Surprised) && !game.Hidden, "but you can surprise them from hiding");
    }

    static void Patrols(string levels, Action<bool, string> expect)
    {
        // The party waits in the sealed room on level 1 while goblins walk around outside.
        var g = NewGame(levels, Classic(), 0, 3, 0, 11);
        g.TorchLit = false;
        var pack = Group(7, 8, "goblin", "goblin archer"); (pack.Patrol, pack.Hunting, pack.Heard) = (true, false, false);
        g.Level.Packs.Add(pack);
        var route = g.Level.Route(pack);
        expect(route.Count == 4 && route.SequenceEqual(g.Level.Route(pack)) && route.All(s => g.Level[s.X, s.Y].Stairs == 0 && Math.Abs(s.X - g.Level.StartX) + Math.Abs(s.Y - g.Level.StartY) > 3), "a patrol has a fixed route of four stops, away from the entrance");
        var been = new HashSet<(int, int)>();
        int open = 0, turns = 0;
        for (; turns < 400 && g.Battle == null; turns++)
        {
            g.Wait();
            been.Add((pack.X, pack.Y));
            open = Math.Max(open, Enumerable.Range(0, g.Level.Width * g.Level.Height).Sum(i => g.Level[i % g.Level.Width, i / g.Level.Width].Sides.Count(e => e is { Kind: EdgeKind.Door, IsOpen: true })));
            if (pack.RouteStep >= 8) break;
        }
        expect(route.All(been.Contains) && pack.RouteStep >= 8, $"it walks all of it, twice round in {turns} turns, through closed doors");
        expect(open <= 2, "and closes doors behind it");      // each door has two sides

        // Chased away from home, others walk back.
        pack.Patrol = false; (pack.HomeX, pack.HomeY) = (7, 8); (pack.X, pack.Y) = (8, 4);
        int back = 0;
        while (back++ < 200 && Math.Abs(pack.X - 7) + Math.Abs(pack.Y - 8) > 2) g.Wait();
        expect(back < 200, "a group that lost the party goes home again");

        // A saved patrol carries on where it was.
        pack.Patrol = true; pack.RouteStep = 2;
        var level = Level.Load(Game.LevelFiles(levels)[0]);
        level.StartPacks.Clear(); level.SetPack(7, 8, ["goblin"], true);
        var state = System.Text.Json.JsonSerializer.Deserialize<SaveGame.LevelState>(System.Text.Json.JsonSerializer.Serialize(g.Level.Capture()))!;
        expect(level.Restore(state) && level.Packs is [{ Patrol: true, RouteStep: 2 }], "saved games remember where a patrol is on its route");
        foreach (var l in new Game(levels, Classic()).Levels)
            foreach (var p in l.StartPacks.Where(p => p.Patrol)) expect(l.Route(p).Count >= 3, $"the patrol in {l.Name} has somewhere to go");
    }

    static void NewMonsters(string levels, Action<bool, string> expect)
    {
        // Room to run around the front line: the spider starts beside the armored fighter, with the wizard behind.
        var g = NewGame(levels, Classic(), 0, 1, 8, 1);
        var b = Start(g, Group(1, 7, "spider"), Dir.North);
        var spider = b.Foes.First();
        Unit Find(string name) => b.Heroes.First(h => h.Name == name);
        var (fighter, wizard) = (Find("Fighter"), Find("Wizard"));
        foreach (var h in b.Heroes) h.Gone = h != fighter && h != wizard;
        ((spider.X, spider.Y), (fighter.X, fighter.Y), (wizard.X, wizard.Y)) = ((7, 7), (7, 8), (7, 10));
        while (b.Active != spider) b.EndTurn();
        for (int i = 0; i < 10 && !spider.Acted; i++) b.MonsterStep();
        expect(Battle.Distance(spider.X, spider.Y, wizard.X, wizard.Y) == 1, "a spider runs past the fighter to reach the wizard");
        fighter.Hp = fighter.MaxHp;
        for (int i = 0; i < 40; i++) { ((spider.X, spider.Y), wizard.Hp, spider.Acted) = ((6, 9), wizard.MaxHp, false); b.MonsterStep(); }
        expect(b.Active == spider && fighter.Hp == fighter.MaxHp, "and never bites the fighter beside it instead");

        var ooze = new Unit { Foe = new Monster { Kind = "ooze", Hp = 40 }, X = 7, Y = 7 };
        (fighter.Hero!.Skills["Bludgeons"], fighter.Hero.Weapon) = (1, "Mace");
        double mace = b.AttackOdds(fighter, ooze).Damage;
        (fighter.Hero.Skills["Blades"], fighter.Hero.Weapon) = (1, "Short Sword");
        expect(b.AttackOdds(fighter, ooze).Damage <= mace * 0.7, "a sword does far less to an ooze than a mace");
        expect(Group(0, 0, "ooze").Describe() == "an ooze" && Group(0, 0, "spider", "spider", "ogre").Describe() == "2 spiders and an ogre", "monsters are named properly");
    }

    /// <summary>A ward should cover three of an enemy's turns, whoever it is cast on.</summary>
    static void WardsLast(string levels, Action<bool, string> expect)
    {
        var ward = Rules.Current.Spells.Find(s => s.Kind == "ward")!;
        for (int seed = 1; seed <= 5; seed++)       // different turn orders
            foreach (string name in new[] { "Healer", "Fighter", "Wizard", "Thief" })
            {
                var b = Start(NewGame(levels, Classic(), 0, 5, 4, seed), Group(4, 4, "rat"), Dir.West);
                var (rat, friend) = (b.Foes.First(), b.Heroes.First(h => h.Name == name));
                while (b.Active.Name != "Healer") b.EndTurn();
                bool cast = b.Cast(ward, friend.X, friend.Y);
                int covered = 0;
                for (int i = 0; i < 40; i++) { b.EndTurn(); if (b.Active == rat && friend.Warded > 0) covered++; }
                expect(cast && covered == 3, $"a ward on the {name} lasts 3 rounds (turn order {seed}: {covered})");
            }
    }

    /// <summary>The first two in the party walk in front, and the player decides who they are.</summary>
    static void MarchingOrder(string levels, Action<bool, string> expect)
    {
        var g = NewGame(levels, Classic(), 0, 5, 4, 2);
        string Order(Game of) => string.Join(" ", of.Party.Select(c => c.Name));
        string Front(Game of)
        {
            var b = Start(of, Group(4, 4, "goblin"), Dir.West);
            int nearest = b.Heroes.Min(h => h.X);
            of.Battle = null; of.Level.Packs.Clear();
            return string.Join(" ", b.Heroes.Where(h => h.X == nearest).OrderBy(h => h.Index).Select(h => h.Name));
        }
        var looks = g.Party.ToDictionary(c => c.Name, c => c.Look);
        expect(Front(g) == "Fighter Thief" && looks.Values.Distinct().Count() == 4, "the ready-made Fighter and Thief walk in front");
        string bearer = g.TorchBearer.Name;
        int turns = g.Turns;
        expect(g.March(2, -1) && Order(g) == "Fighter Healer Thief Wizard" && Front(g) == "Fighter Healer", "moving someone forward puts them in front");
        expect(g.TorchBearer.Name == bearer && bearer == "Healer" && g.Turns == turns, "they keep the torch, and it takes no time");
        expect(g.March(1, 1) && g.TorchBearer.Name == bearer && Front(g) == "Fighter Thief", "and so does moving back");
        expect(!g.March(0, -1) && !g.March(3, 1) && Order(g) == "Fighter Thief Healer Wizard", "nobody goes past the ends");
        expect(g.Party.All(c => looks[c.Name] == c.Look), "everyone keeps their colors");
        g.Party[0].Dead = true; g.Party[0].Hp = 0;
        expect(Front(g) == "Thief Healer", "when someone in front is dead, the next steps up");
        g.Party[0].Dead = false; g.Party[0].Hp = 10;
        g.March(3, -1);
        var fight = Start(g, Group(4, 4, "goblin"), Dir.West);
        expect(!g.March(0, 1), "it can't change during a fight");
        g.Battle = null;

        string file = Path.GetTempFileName();
        try
        {
            g.Save().Write(file);
            var save = SaveGame.Read(file);
            expect(!save.Unordered && Order(new Game(levels, save.Party, save)) == "Fighter Thief Wizard Healer", "the order is saved");
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"Version\": 6", "\"Version\": 3"));
            save = SaveGame.Read(file);
            var older = new Game(levels, save.Party, save);
            expect(older.Log.Any(l => l.Text.Contains("now walk in front")) && Order(older) == "Fighter Thief Wizard Healer", "older saves are told who walks in front");
        }
        finally { File.Delete(file); }
    }

    /// <summary>Enemies beside someone make it hard to leave and to cast.</summary>
    static void CloseQuarters(string levels, Action<bool, string> expect)
    {
        var g = NewGame(levels, Classic(), 0, 5, 4, 3);
        var b = Start(g, Group(4, 4, "goblin", "goblin", "goblin archer"), Dir.West);
        var (healer, thief) = (b.Heroes.First(h => h.Name == "Healer"), b.Heroes.First(h => h.Name == "Thief"));
        var foes = b.Foes.OrderBy(f => f.Foe!.Rule.Range).ToList();
        foreach (var u in b.Units) if (u != healer && u != thief) u.Gone = true;
        void Put(Unit u, int x, int y) => (u.X, u.Y, u.Gone) = (x, y, false);
        void TurnOf(Unit who) { do { b.EndTurn(); } while (b.Active != who); }

        Put(healer, 7, 7); Put(foes[0], 6, 7); Put(thief, 9, 9);
        TurnOf(healer);
        expect(b.Crowd(healer) == 1 && b.Reach(healer, 4)[(8, 7)].Steps == 3 && !b.Reach(healer, 2).ContainsKey((8, 7)), "getting away from an enemy takes 2 extra steps");
        expect(b.Reach(healer, 4)[(7, 6)].Steps == 1, "but moving around them doesn't");
        healer.StepsLeft = 2;
        expect(!b.Step(Dir.East) && healer.StepsLeft == 2, "with too few steps they are stuck");
        healer.StepsLeft = 4;
        expect(b.Step(Dir.East) && healer.StepsLeft == 1, "with enough they get clear");
        Put(healer, 7, 7); Put(foes[1], 6, 6);
        expect(b.Reach(healer, 8)[(8, 7)].Steps == 5, "two enemies take 5 steps, more than most have without running");
        foes[1].Surprised = true;
        expect(b.Reach(healer, 8)[(8, 7)].Steps == 3, "enemies caught by surprise don't hold anyone");
        (foes[1].Surprised, foes[1].Gone) = (false, true);

        var (mend, slow) = (healer.Hero!.Spells.First(s => s.Kind == "heal"), healer.Hero.Spells.First(s => s.Kind == "slow"));
        expect(!b.ValidTarget(healer, slow, 6, 7) && !b.InReach(healer, slow.Range, false, slow.Least).Contains((6, 7)), "Slow can't be cast on someone right beside you");
        Put(foes[1], 5, 7);
        expect(b.ValidTarget(healer, slow, 5, 7), "only on those further away");
        foes[1].Gone = true;
        int Spoiled(int tries)
        {
            int count = 0;
            for (int i = 0; i < tries; i++)
            {
                healer.Hero.CastsUsed.Clear();
                (healer.Acted, thief.Hp) = (false, 5);
                if (!b.Cast(mend, thief.X, thief.Y)) return -1;
                if (thief.Hp == 5) { count++; if (healer.Hero.AllCastsLeft != 3) return -2; }
            }
            return count;
        }
        int spoiled = Spoiled(400);
        expect(spoiled is > 90 and < 150, $"an enemy beside the healer spoils {spoiled} of 400 healing spells, without using up the cast");
        Put(foes[0], 1 + 5, 9);
        expect(b.Crowd(healer) == 0 && Spoiled(100) == 0, "and with nobody there, none");

        var archer = foes[2];
        foes[0].Gone = true;
        Put(archer, 6, 7);
        expect(b.Weapon(archer, healer) is { Range: 1, High: 6 } && b.Weapon(archer, thief).Range == 8, "goblin archers draw a knife up close");
        TurnOf(archer);
        b.MonsterStep();
        expect(b.Active == archer && b.Crowd(archer) == 0 && !archer.Acted, "but get clear first if they can");
    }

    /// <summary>Each kind of monster picks its targets in its own way.</summary>
    static void Habits(string levels, Action<bool, string> expect)
    {
        // A monster with the fighter and the healer beside it, the wizard a few steps away, and the thief out of reach.
        (Battle, Unit Foe, Func<string, Unit> Who) Scene(string kind)
        {
            var b = Start(NewGame(levels, Classic(), 0, 5, 4, 3), Group(4, 4, kind), Dir.West);
            Unit Who(string name) => b.Heroes.First(h => h.Name == name);
            var foe = b.Foes.First();
            Put(foe, 7, 7); Put(Who("Fighter"), 7, 8); Put(Who("Healer"), 7, 6); Put(Who("Wizard"), 8, 10); Put(Who("Thief"), 8, 15);
            while (b.Active != foe) b.EndTurn();
            return (b, foe, Who);
        }
        // Whom it attacks, over many turns from the same spot.
        Dictionary<string, int> Victims(string kind, Action<Unit, Func<string, Unit>>? before = null)
        {
            var (b, foe, who) = Scene(kind);
            before?.Invoke(foe, who);
            var count = new Dictionary<string, int>();
            for (int i = 0; i < 60; i++)
            {
                foreach (var h in b.Heroes) h.Hp = h.MaxHp;
                (foe.X, foe.Y, foe.Acted, foe.Moved, foe.StepsLeft, foe.Hp) = (7, 7, false, false, foe.MaxSteps, foe.MaxHp);
                b.Effects.Clear();
                for (int n = 0; n < 12 && !foe.Acted; n++) b.MonsterStep();
                var hit = b.Heroes.FirstOrDefault(h => b.Effects.Any(e => (e.X, e.Y) == (h.X, h.Y)));
                if (hit != null) count[hit.Name] = count.GetValueOrDefault(hit.Name) + 1;
            }
            return count;
        }
        string Told(Dictionary<string, int> v) => string.Join(", ", v.Select(x => $"{x.Key} {x.Value}"));

        foreach (string kind in new[] { "rat", "ooze" })
        {
            var v = Victims(kind);
            expect(v.Count == 2 && v.GetValueOrDefault("Fighter") is > 15 and < 45 && v.GetValueOrDefault("Healer") > 15, $"a {kind} bites whoever is closest, at random ({Told(v)})".Replace("a ooze bites", "an ooze hits"));
        }
        var goblin = Victims("goblin");
        expect(goblin.GetValueOrDefault("Healer") == 60, $"a goblin picks the one it would hurt most ({Told(goblin)})");
        var skeleton = Victims("skeleton", (foe, who) => foe.LastHurtBy = who("Fighter"));
        expect(skeleton.GetValueOrDefault("Fighter") == 60, $"a skeleton attacks whoever hit it last ({Told(skeleton)})");
        var idle = Victims("skeleton");
        expect(idle.Count == 2, $"and whoever is closest until somebody does ({Told(idle)})");
        var ogre = Victims("ogre", (foe, who) => { foe.HurtBy[who("Fighter")] = 20; foe.HurtBy[who("Healer")] = 5; foe.LastHurtBy = who("Healer"); });
        expect(ogre.GetValueOrDefault("Fighter") == 60, $"an ogre attacks whoever has hurt it the most, not the last ({Told(ogre)})");

        // Ghouls smell blood.
        string Bitten(params (string Name, double Health)[] hurt)
        {
            var (b, foe, who) = Scene("ghoul");
            Put(who("Healer"), 12, 7);
            foreach (var (name, health) in hurt) who(name).Hp = (int)(who(name).MaxHp * health);
            for (int n = 0; n < 12 && !foe.Acted && b.Active == foe; n++) b.MonsterStep();
            return b.Heroes.MinBy(h => Battle.Distance(foe.X, foe.Y, h.X, h.Y))!.Name;
        }
        expect(Bitten() == "Fighter", "a ghoul attacks whoever is closest while nobody is hurt");
        expect(Bitten(("Wizard", 0.5)) == "Wizard", "but runs past the fighter to a wounded wizard");
        expect(Bitten(("Wizard", 0.7), ("Fighter", 0.4)) == "Fighter", "and picks whoever has lost the most of their health");

        // Real blows are remembered, and the fallen are forgotten.
        var (fight, brute, one) = Scene("ogre");
        var (fighter, healer) = (one("Fighter"), one("Healer"));
        void Strike(Unit u) { while (fight.Active != u) fight.EndTurn(); int hp = brute.Hp; for (int i = 0; i < 40 && brute.Hp == hp; i++) { u.Acted = false; fight.Attack(brute); } }
        Strike(fighter); Strike(healer);
        expect(brute.LastHurtBy == healer && brute.HurtBy[fighter] > brute.HurtBy[healer] && brute.HurtBy.Values.Sum() == brute.MaxHp - brute.Hp, "monsters remember who hurt them, and how much");
        fighter.Hp = 0;
        while (fight.Active != brute) fight.EndTurn();
        (healer.X, healer.Y) = (7, 6); fight.Effects.Clear();
        fight.MonsterStep();
        expect(fight.Effects.Any(e => (e.X, e.Y) == (healer.X, healer.Y)), "once that one falls, it turns on the next");

        // It walks over to someone it is set on, when they are within reach.
        (fight, brute, one) = Scene("ogre");
        Put(one("Fighter"), 9, 9); Put(one("Healer"), 9, 6); Put(one("Wizard"), 7, 10);
        brute.HurtBy[one("Wizard")] = 30;
        for (int n = 0; n < 12 && !brute.Acted; n++) fight.MonsterStep();
        expect(Battle.Distance(brute.X, brute.Y, one("Wizard").X, one("Wizard").Y) == 1 && one("Wizard") is var w && fight.Effects.Any(e => (e.X, e.Y) == (w.X, w.Y)), "an ogre goes after a wizard who has hurt it");
    }

    /// <summary>An ogre strikes twice a turn and, once it is hurt, gives a warning before one terrible blow.</summary>
    static void Smashing(string levels, Action<bool, string> expect)
    {
        // The ogre's turn, with the fighter beside it and everyone else far off.
        (Game, Battle, Unit Ogre, Unit Fighter) Scene(int hp)
        {
            var g = NewGame(levels, Classic(), 0, 5, 4, 3);
            var b = Start(g, Group(4, 4, "ogre"), Dir.West);
            var (ogre, fighter) = (b.Foes.First(), b.Heroes.First(h => h.Name == "Fighter"));
            Put(ogre, 6, 7); Put(fighter, 7, 7);
            int away = 0;
            foreach (var h in b.Heroes) { h.Hero!.Attributes["Endurance"] = 60; h.Hp = h.MaxHp; if (h != fighter) Put(h, 8, 11 + away++); }
            while (b.Active != ogre) b.EndTurn();
            ogre.Hp = hp;
            g.Log.Clear();
            return (g, b, ogre, fighter);
        }
        void Turn(Battle b, Unit u) { for (int n = 0; n < 20 && b.Active == u; n++) b.MonsterStep(); }
        int Blows(Game g) => g.Log.Count(l => l.Text.StartsWith("The ogre hits") || l.Text.StartsWith("The ogre grazes") || l.Text.StartsWith("The ogre misses"));
        bool Said(Game g, string text) => g.Log.Any(l => l.Text.Contains(text));
        void Again(Game g, Battle b, Unit u) { while (b.Active != u) b.EndTurn(); g.Log.Clear(); }

        var (g, b, ogre, fighter) = Scene(120);
        Turn(b, ogre);
        expect(Blows(g) == 2 && !ogre.Raised, $"an ogre strikes twice a turn ({Blows(g)} blows)");
        (g, b, ogre, fighter) = Scene(60);
        var usual = b.AttackOdds(ogre, fighter);
        Turn(b, ogre);
        expect(Blows(g) == 1 && ogre.Raised && Said(g, "raises its club high"), "at half health it strikes once, then raises its club as a warning");
        var smash = b.AttackOdds(ogre, fighter);
        int armor = b.Blocks(fighter) / 2;
        expect(smash.Low + armor == 3 * (usual.Low + armor) && smash.High + armor == 3 * (usual.High + armor) && smash.Solid == usual.Solid, $"its next blow does three times the damage ({usual.Low}-{usual.High}, then {smash.Low}-{smash.High})");
        Again(g, b, ogre); Turn(b, ogre);
        expect(Blows(g) == 1 && !ogre.Raised && Said(g, "crashing down"), "and is the only one that turn");
        Again(g, b, ogre); Turn(b, ogre);
        expect(Blows(g) == 2 && !ogre.Raised, "it only does that once in a fight");

        (g, b, ogre, fighter) = Scene(60);
        Turn(b, ogre);
        Again(g, b, ogre);
        foreach (var h in b.Heroes) Put(h, 13, 1 + h.Index);
        Put(ogre, 1, 13);
        Turn(b, ogre);
        expect(Blows(g) == 0 && !ogre.Raised && Said(g, "bare stone"), "staying out of its reach wastes the blow");

        // Sleep puts an end to it, if it works.
        bool stopped = false, resisted = false;
        for (int i = 0; i < 60 && !(stopped && resisted); i++)
        {
            (g, b, ogre, fighter) = Scene(60);
            Turn(b, ogre);
            var healer = b.Heroes.First(h => h.Name == "Healer");
            healer.Hero!.Skills["Hexes"] = 3; healer.Hero.Learned.Add("Sleep"); healer.Hero.CastsUsed.Clear();
            while (b.Active != healer) b.EndTurn();
            if (!ogre.Raised) continue;
            for (int skip = 0; skip < i; skip++) g.Random.Next();
            Put(healer, 7, 9);
            b.Cast(Rules.Current.Spells.First(s => s.Name == "Sleep"), ogre.X, ogre.Y);
            if (ogre.Asleep) stopped = !ogre.Raised && Said(g, "sinks to the floor"); else resisted = ogre.Raised;
        }
        expect(stopped && resisted, "falling asleep stops the blow, but resisting Sleep doesn't");
    }

    /// <summary>Only a shield in hand lets someone brace.</summary>
    static void Bracing(string levels, Action<bool, string> expect)
    {
        bool Braces(string name, string? shield, bool torch)
        {
            var g = NewGame(levels, Classic(), 0, 5, 4, 3);
            var who = g.Party.Find(c => c.Name == name)!;
            (who.Shield, who.Weapon) = (shield, name == "Fighter" ? "Short Sword" : null);
            g.PassTorch(torch ? g.Party.IndexOf(who) : g.Party.FindIndex(c => c.Name == "Healer"));
            var b = Start(g, Group(4, 4, "goblin", "goblin"), Dir.West);
            for (int i = 0; i < 20 && b.Active.Hero != who; i++) b.EndTurn();
            return b.Brace() && b.Active is { Braced: true, CanMove: false, CanAct: true };
        }
        expect(Braces("Fighter", "Wooden Shield", false) && !Braces("Fighter", null, false), "a fighter can brace with a shield, and still attack, but not without one");
        expect(Braces("Wizard", "Wooden Shield", false) && !Braces("Wizard", null, false), "so can a wizard");
        expect(!Braces("Fighter", "Wooden Shield", true), "a shield put away to hold the torch is no help");
    }

    /// <summary>Firebolt is free, and Star Darts never miss.</summary>
    static void MageSpells(string levels, Action<bool, string> expect)
    {
        var g = NewGame(levels, Classic(), 0, 5, 4, 3);
        var b = Start(g, Group(4, 4, "goblin", "goblin", "goblin"), Dir.West);
        var wizard = b.Heroes.First(h => h.Name == "Wizard");
        var mage = wizard.Hero!;
        var (bolt, darts) = (mage.Spells.First(s => s.Name == "Firebolt"), mage.Spells.First(s => s.Name == "Star Darts"));
        void WizardsTurn() { do b.EndTurn(); while (b.Active != wizard); foreach (var f in b.Foes) f.Hp = f.MaxHp; }
        WizardsTurn();
        var foes = b.Foes.Where(f => b.ValidTarget(wizard, darts, f.X, f.Y)).ToList();
        expect(foes.Count >= 2 && mage.CastsLeft("Intellect", 1) == 3 && mage.Weapon == null, "the ready-made Wizard has 3 casts, and empty hands");

        mage.Exhaust();
        expect(b.SpellOdds(wizard, bolt, foes[0]) is { Low: 3, High: 5 } && b.Cast(bolt, foes[0].X, foes[0].Y) && mage.AllCastsLeft == 0, "Firebolt does 3-5, and can be cast with no casts left");
        WizardsTurn();
        expect(!b.Cast(darts, foes[0].X, foes[0].Y) && !wizard.Acted, "Star Darts can't");

        int missed = 0, least = 99, most = 0;
        for (int i = 0; i < 200; i++)
        {
            WizardsTurn();
            mage.CastsUsed.Clear();
            foes[0].Braced = true;       // and with enemies close by, which spoils other shots
            for (int n = 0; n < 3; n++) { int hp = foes[0].Hp; if (!b.Cast(darts, foes[0].X, foes[0].Y) || foes[0].Hp == hp) missed++; }
            least = Math.Min(least, foes[0].MaxHp - foes[0].Hp); most = Math.Max(most, foes[0].MaxHp - foes[0].Hp);
        }
        expect(missed == 0 && (least, most) == (6, 6) && mage.AllCastsLeft == 2, $"600 star darts never missed, did {least}-{most} for three, and used one cast each time");
        expect(!b.Cast(darts, foes[0].X, foes[0].Y) && !b.Cast(bolt, foes[0].X, foes[0].Y), "three darts are all there is in a turn");

        WizardsTurn();
        foes[0].Hp = 1;
        b.Cast(darts, foes[0].X, foes[0].Y);
        expect(!foes[0].Standing && wizard.Darts == 2 && b.Cast(darts, foes[1].X, foes[1].Y) && foes[1].Hp < foes[1].MaxHp, "when one enemy falls, the other darts can go elsewhere");
        expect(!b.Cast(bolt, foes[1].X, foes[1].Y) && !b.Attack(foes[1]), "but the wizard can't do anything else in between");
        wizard.StepsLeft = 0;
        expect(!b.Finished, "the turn waits for the last dart");
        mage.Exhaust();
        WizardsTurn();
        expect(wizard.Darts == 0 && !b.CanCast(wizard, darts), "darts not thrown are lost");

        // The same thing with keys, as a player would.
        mage.CastsUsed.Clear();
        var view = new BattleView(g);
        int key = mage.Spells.ToList().IndexOf(darts);
        view.Key(Keys.D1 + key);
        view.Key(Keys.F); view.Key(Keys.F);
        bool one = wizard.Darts == 1;
        view.Key(Keys.Escape); view.Key(Keys.D1 + key); view.Key(Keys.F);
        expect(one && wizard.Darts == 0 && mage.AllCastsLeft == 2 && b.Foes.Sum(f => f.MaxHp - f.Hp) is >= 6 and <= 9 + 18, "F throws each dart, even after stopping to think");
    }

    /// <summary>Plays one hero's turn sensibly, if not brilliantly.</summary>
    static void Play(Battle b)
    {
        var u = b.Active;
        var c = u.Hero!;
        var foes = b.Foes.Where(f => f.Standing).ToList();
        foreach (var s in c.Spells.Where(s => b.CanCast(u, s)).OrderByDescending(s => s.Harms ? s.Free ? 0 : s.Level * 10 + s.Area : 99))
        {
            if (s is { Kind: "heal", Area: > 0 })
            {
                if (b.Heroes.Count(h => !h.Gone && !h.Hero!.Dead && h.Hp * 5 <= h.MaxHp * 3) >= 2 && b.Cast(s, u.X, u.Y)) return;
            }
            else if (s is { Kind: "ward", Area: > 0 })
            {
                if (b.Caught(s, u.X, u.Y) is { Count: >= 3 } near && near.All(h => h.Warded == 0) && foes.Any(f => b.Crowd(f) > 0) && b.Cast(s, u.X, u.Y)) return;
            }
            else if (s is { Area: > 0, Range: > 0 })
            {
                // A blast or dread, where it catches at least two enemies and no friends.
                var spot = foes.SelectMany(f => Enumerable.Range(0, 25).Select(i => (X: f.X + i % 5 - 2, Y: f.Y + i / 5 - 2))).Distinct().Where(t => b.ValidTarget(u, s, t.X, t.Y))
                    .Select(t => (t.X, t.Y, Worth: b.Caught(s, t.X, t.Y).Sum(x => x.IsHero ? -9 : 1))).OrderByDescending(t => t.Worth).FirstOrDefault();
                if (spot.Worth >= 2 && (s.Harms || u.Hp * 2 > u.MaxHp) && b.Cast(s, spot.X, spot.Y)) return;
            }
            else if (s.Hexes && s.Level > 1)
            {
                // Only worth it on something big.
                var brute = foes.Where(f => f.MaxHp >= 40 && f.Charms.Count == 0 && b.ValidTarget(u, s, f.X, f.Y)).MaxBy(f => f.Hp);
                if (brute != null && b.Cast(s, brute.X, brute.Y)) return;
            }
            else if (s.Kind == "heal")
            {
                var hurt = b.Heroes.Where(h => !h.Gone && !h.Hero!.Dead && h.Hp * 2 <= h.MaxHp && b.ValidTarget(u, s, h.X, h.Y)).MinBy(h => h.Hp);
                if (hurt != null && b.Cast(s, hurt.X, hurt.Y)) return;
            }
            else if (s.Harms)
            {
                var t = foes.Where(f => b.ValidTarget(u, s, f.X, f.Y)).MinBy(f => f.Hp);
                if (t != null && b.Cast(s, t.X, t.Y)) return;
            }
        }
        if (b.Fallen() != null && b.Help()) return;
        // Archers get clear before shooting.
        if (b.Weapon(u).Range > 1 && u.CanAct && !u.Moved && u.CanMove && u.Wound != Wound.Critical && b.Crowd(u) > 0)
        {
            var clear = b.Reach(u, u.StepsLeft).Where(r => b[r.Key.X, r.Key.Y] == Tile.Floor && foes.All(f => Battle.Distance(r.Key.X, r.Key.Y, f.X, f.Y) > 1)
                && foes.Any(f => b.Sees(r.Key.X, r.Key.Y, f.X, f.Y))).OrderBy(r => r.Value.Steps).ToList();
            if (clear.Count > 0 && b.WalkTo(clear[0].Key.X, clear[0].Key.Y)) return;
        }
        // Trained fighters close in first, and only use a sling when they can't get there.
        bool brawler = b.Weapon(u) is { Range: 1, Skill: not "" } && !c.Spells.Any(s => s.Harms);
        var target = foes.Where(f => b.CanAttack(u, f) && (!brawler || u.Moved || !u.CanMove || Battle.Distance(u.X, u.Y, f.X, f.Y) <= 1)).MinBy(f => f.Hp);
        if (target != null && u.CanAct) { b.Attack(target); return; }
        if (u.CanAct && u.CanMove && !u.Moved)
        {
            int range = brawler ? 1 : b.AttackRange(u);
            var ways = b.Reach(u, 99).Where(r => b[r.Key.X, r.Key.Y] == Tile.Floor).ToList();
            var near = b.Reach(u, u.StepsLeft).Where(r => b[r.Key.X, r.Key.Y] == Tile.Floor).ToList();
            var ready = near.Where(r => foes.Any(f => Battle.Distance(r.Key.X, r.Key.Y, f.X, f.Y) <= range && b.Sees(r.Key.X, r.Key.Y, f.X, f.Y))).OrderBy(r => r.Value.Steps).ToList();
            var go = ready.Count > 0 ? ready[0].Key : near.MinBy(r => foes.Min(f => Battle.Distance(r.Key.X, r.Key.Y, f.X, f.Y))).Key;
            if (b.WalkTo(go.X, go.Y)) return;
        }
        b.EndTurn();
    }

    static bool RunFight(Battle b, int limit = 5000)
    {
        while (b.Outcome == Outcome.None && limit-- > 0) { if (b.Active.IsHero) Play(b); else b.MonsterStep(); }
        return limit > 0;
    }

    /// <summary>Closing the window saves the game, which must not be a way out of a fight.</summary>
    static void SavedMidFight(string levels, Action<bool, string> expect)
    {
        var g = NewGame(levels, Classic(), 0, 4, 4, 5);
        var pack = Group(3, 4, "rat", "rat");
        g.Level.Packs.Add(pack);
        int health = g.Party[0].Hp;
        g.Wait();
        expect(g.Battle != null, "a fight starts");
        g.Party[0].Hp = 0;
        pack.Members[0].Hp = 0;
        var save = g.Save();
        var back = new Game(levels, save.Party, save);
        expect(back.Party[0].Hp == health, "saving mid-fight keeps the party as it was before the fight");
        expect(back.Level.Packs is [{ X: 3, Y: 4, Members.Count: 2 }] && back.Level.Packs[0].Members.All(m => m.Hp == m.Rule.Hp), "and every monster is still waiting");
        expect((back.X, back.Y, back.Turns) == (4, 4, 1), "in the same place");
    }

    /// <summary>A party with the best the shop has for them.</summary>
    static List<Character> GearedUp(List<Character> party)
    {
        foreach (var c in party)
            foreach (var i in Rules.Current.Items.Where(i => i.ShopOnly && i.Price > 0 && c.Shortfall(i) == 0 && (!i.TwoHanded || i.Skill == "Ranged")).OrderBy(i => i.Average + i.Blocks)) { c.Pack.Add(i.Name); c.ToggleEquip(i); }
        return party;
    }

    static void Balance(string levels)
    {
        (string Name, int Depth, int X, int Y, Dir Toward, int PackX, int PackY, string[] Kinds)[] fights =
        [
            ("3 rats", 0, 3, 4, Dir.West, 2, 4, ["rat", "rat", "rat"]),
            ("1 skeleton", 0, 1, 1, Dir.North, 1, 0, ["skeleton"]),
            ("2 goblins + archer", 0, 6, 8, Dir.East, 7, 8, ["goblin", "goblin", "goblin archer"]),
            ("5 rats", 1, 2, 1, Dir.West, 1, 1, ["rat", "rat", "rat", "rat", "rat"]),
            ("3 skeletons", 1, 5, 6, Dir.North, 5, 5, ["skeleton", "skeleton", "skeleton"]),
            ("3 goblins + 2 archers", 1, 1, 9, Dir.East, 2, 9, ["goblin", "goblin", "goblin", "goblin archer", "goblin archer"]),
            ("3 spiders", 1, 9, 5, Dir.West, 8, 5, ["spider", "spider", "spider"]),
            ("2 oozes", 1, 2, 6, Dir.West, 1, 6, ["ooze", "ooze"]),
            ("1 ogre", 1, 6, 9, Dir.West, 5, 9, ["ogre"]),
            ("band, next to them", 0, 5, 4, Dir.West, 4, 4, ["goblin", "goblin", "goblin", "goblin archer", "goblin archer"]),
            ("band, 2 squares away", 0, 5, 4, Dir.West, 3, 4, ["goblin", "goblin", "goblin", "goblin archer", "goblin archer"]),
            ("band, by surprise", 0, 5, 4, Dir.West, 3, 4, ["goblin", "goblin", "goblin", "goblin archer", "goblin archer"])
        ];
        // Every fight has its own game and dice, so they can run side by side with the same results each time.
        var runs = new (string, Func<List<Character>>)[] { ("others", Others), ("ready-made", Party.ReadyMade), ("geared up", () => GearedUp(Party.ReadyMade())) }.SelectMany(p => fights.Select(f => (Who: p.Item1, Make: p.Item2, Fight: f))).ToList();
        // How characters compare as they grow, with shop gear. There are no monsters for level 12 yet, so a crowd of ogres stands in.
        var band = fights.First(f => f.Name == "3 goblins + 2 archers");
        var ogre = fights.First(f => f.Name == "1 ogre");
        foreach (int level in new[] { 1, 3, 5, 12 })
            foreach (var f in new[] { band, ogre, ogre with { Name = "4 ogres", Kinds = ["ogre", "ogre", "ogre", "ogre"] } })
                if (level >= 5 || f.Kinds.Length != 4) runs.Add(($"level {level}", () => GearedUp(LevelChecks.Grown(level)), f));
        foreach (int level in new[] { 4, 5 })
            foreach (var f in new[] { ogre with { Name = "4 ghouls", Kinds = ["ghoul", "ghoul", "ghoul", "ghoul"] }, ogre with { Name = "2 gargoyles", Kinds = ["gargoyle", "gargoyle"] } })
                runs.Add(($"level {level}", () => GearedUp(LevelChecks.Grown(level)), f));
        foreach (var line in runs.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2)).Select(run =>
            {
                var (who, make, f) = run;
                const int tries = 150;
                int won = 0, stuck = 0, rounds = 0, downs = 0, dead = 0; double health = 0;
                var dealt = new Dictionary<string, int>();
                for (int seed = 0; seed < tries; seed++)
                {
                    var g = NewGame(levels, make(), f.Depth, f.X, f.Y, seed);
                    var b = Start(g, Group(f.PackX, f.PackY, f.Kinds), f.Toward, unaware: f.Name.EndsWith("by surprise"));
                    if (!RunFight(b)) stuck++;
                    rounds += b.Round;
                    foreach (var h in b.Heroes) dealt[h.Name] = dealt.GetValueOrDefault(h.Name) + h.Dealt;
                    downs += b.Heroes.Count(h => h.Hp <= 0);
                    dead += b.Heroes.Count(h => h.Hero!.Dead);
                    if (b.Outcome == Outcome.Won) won++;
                    health += g.Party.Sum(c => c.Hp) / (double)g.Party.Sum(c => c.MaxHp);
                }
                return $"     {who,-10} v {f.Name,-22} won {won * 100 / tries,3}%   rounds {rounds / (double)tries,4:0.0}   health left {health * 100 / tries,3:0}%   fallen {downs / (double)tries:0.00}   dead {dead / (double)tries:0.00}{(who.StartsWith("level") ? "   damage " + string.Join(", ", make().Select(c => $"{c.Name} {dealt[c.Name] / tries}")) : "")}{(stuck > 0 ? $"   STUCK {stuck}" : "")}";
            })) Console.WriteLine(line);
    }

    static void Pictures(string levels, string shots, Action<bool, string> expect)
    {
        void Save(string name, Game g, Size size, BattleView? view, double time = 1)
        {
            using var bmp = new Bitmap(size.Width, size.Height);
            using (var gr = Graphics.FromImage(bmp)) using (var ui = new Ui(gr, size)) new Screen().Draw(ui, g, MainForm.CameraFor(g), time, Overlay.None, 0, _ => { }, view);
            bmp.Save(Path.Combine(shots, name + ".png"));
        }
        var normal = new Size(1280, 800);
        var g = NewGame(levels, Classic(), 0, 5, 8, 7);
        g.Level[5, 8].Sides[(int)Dir.East].IsOpen = true;
        g.Facing = Dir.East;
        g.Level.Packs.Add(Group(7, 8, "goblin", "goblin", "goblin archer"));
        g.Turn(0);
        Save("30-goblins-ahead", g, normal, null);
        var distant = NewGame(levels, Classic(), 0, 5, 4, 7);
        distant.Facing = Dir.West;
        distant.Level.Packs.Add(Group(3, 4, "rat", "rat", "rat")); distant.Level.Packs[0].Hunting = false;
        distant.Turn(0);
        Save("39-in-range", distant, normal, null);
        Save("39-in-range-small", distant, new Size(884, 600), null);
        var hiding = NewGame(levels, Classic(), 0, 5, 4, 7);
        hiding.Facing = Dir.West;
        hiding.Level.Packs.Add(Group(3, 4, "rat", "rat", "rat")); (hiding.Level.Packs[0].Hunting, hiding.Level.Packs[0].Resting) = (false, 100);
        hiding.Hide();
        Save("39-hiding", hiding, normal, null);
        Save("39-hiding-small", hiding, new Size(884, 600), null);
        distant.AttackFromHere();
        Save("39-battle-from-a-distance", distant, normal, new BattleView(distant));
        foreach (var name in new[] { "Fighter", "Thief" })
        {
            while (distant.Battle!.Active.Name != name) if (distant.Battle.Active.IsHero) distant.Battle.EndTurn(); else distant.Battle.MonsterStep();
            Save($"39-reach-{name.ToLower()}", distant, name == "Thief" ? new Size(884, 600) : normal, new BattleView(distant));
        }
        g.Level.Packs[0] = Group(6, 8, "skeleton", "rat", "rat"); g.Turn(0);
        Save("31-skeleton-and-rats", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "spider", "spider", "spider"); g.Turn(0);
        Save("35-spiders", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "ooze"); g.Turn(0);
        Save("35-ooze", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "ogre"); g.Turn(0);
        Save("36-ogre", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "ghoul", "ghoul", "ghoul"); g.Turn(0);
        Save("36-ghouls", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "gargoyle", "gargoyle"); g.Turn(0);
        Save("36-gargoyles", g, normal, null);
        var vaults = NewGame(levels, Classic(), 2, 2, 10, 7);
        Start(vaults, Group(1, 10, "ghoul", "ghoul", "gargoyle"), Dir.West);
        Save("36-vaults-battle", vaults, normal, new BattleView(vaults));
        Save("36-vaults-battle-small", vaults, new Size(884, 600), new BattleView(vaults));
        var smashing = NewGame(levels, Classic(), 0, 5, 4, 7);
        var duel = Start(smashing, Group(4, 4, "ogre"), Dir.West);
        duel.Foes.First().Raised = true;
        while (!duel.Active.IsHero) duel.EndTurn();
        duel.Foes.First().Raised = true;
        Save("37-ogre-raises-club", smashing, normal, new BattleView(smashing));
        Save("37-ogre-raises-club-small", smashing, new Size(884, 600), new BattleView(smashing));
        g.Level.Packs.Clear();

        var b = Start(g, Group(6, 8, "goblin", "goblin", "goblin archer"), Dir.East);
        bool Told(string who) => g.Log.Any(l => l is { Tone: Tone.Foe } && l.Text.StartsWith(who));
        for (int i = 0; i < 60 && b.Outcome == Outcome.None && !(Told("Goblin 1 ") && Told("Goblin 2 ")); i++) if (b.Active.IsHero) b.EndTurn(); else b.MonsterStep();
        while (b.Outcome == Outcome.None && !(b.Active.IsHero && b.Active is { Moved: false, Acted: false })) if (b.Active.IsHero) b.EndTurn(); else b.MonsterStep();
        var view = new BattleView(g);
        b.Effects.Clear();
        Save("32-battle-doorway", g, normal, view);
        // A monster's turn is announced, and every monster of a kind can be told apart.
        expect(Told("Goblin 1 ") && Told("Goblin 2 "), "the log tells which goblin did what");
        view.Key(Keys.F);
        Save("33-battle-aiming-small", g, new Size(884, 600), view);

        // Aiming a spell at something the torch doesn't reach.
        var night = NewGame(levels, Classic(), 0, 5, 4, 7);
        for (int i = 0; i < 100; i++) foreach (var t in night.Level[i % 10, i / 10].Torches) if (t != null) t.Lit = false;
        night.TorchLit = false; night.Level.UpdateLight();
        var shade = Start(night, Group(4, 4, "goblin"), Dir.West);
        while (shade.Active.Name != "Wizard") if (shade.Active.IsHero) shade.EndTurn(); else shade.MonsterStep();
        var nightView = new BattleView(night);
        nightView.Key(Keys.D1);
        Save("33-aiming-in-the-dark-small", night, new Size(884, 600), nightView);
        nightView.Key(Keys.D1 + night.Party.First(c => c.Name == "Wizard").Spells.ToList().FindIndex(s => s.Name == "Star Darts"));
        nightView.Key(Keys.F);
        Save("33-star-darts", night, normal, nightView);
        Save("33-star-darts-small", night, new Size(884, 600), nightView);

        g = NewGame(levels, Classic(), 0, 3, 4, 8);
        b = Start(g, Group(2, 4, "rat", "rat", "rat", "skeleton"), Dir.West);
        b.Heroes.First(h => h.Name == "Wizard").Hp = 0; b.Heroes.First(h => h.Name == "Wizard").DownRounds = 2;
        b.Heroes.First(h => h.Name == "Thief").Hp = 6; b.Heroes.First(h => h.Name == "Fighter").Warded = 2;
        while (!b.Active.IsHero || b.Active.Name == "Wizard") if (b.Active.IsHero) b.EndTurn(); else b.MonsterStep();
        Save("34-battle-hall-fallen", g, normal, new BattleView(g));

        // A long fight fills the log; then a monster strikes, frozen halfway.
        g = NewGame(levels, Classic(), 0, 3, 4, 8);
        b = Start(g, Group(2, 4, "rat", "rat", "rat", "skeleton"), Dir.West);
        view = new BattleView(g);
        double now = 0;
        int seen = 0;
        while (b.Outcome == Outcome.None && now < 200)
        {
            view.Tick(now += 0.03);
            if (b.Active.IsHero) { Play(b); continue; }
            if (b.Effects.Any(e => e.Melee) && b.Active.Acted && b.Round > 1 && ++seen == 1) { view.Tick(now += 0.12); Save("38-battle-strike", g, normal, view, now); }
        }
        expect(seen > 0 && b.Outcome != Outcome.None, $"a fight watched on screen plays to its end ({b.Outcome}, round {b.Round})");

        // An enemy right beside the Thief, then the Healer.
        g = NewGame(levels, Classic(), 0, 5, 4, 7);
        b = Start(g, Group(4, 4, "goblin", "goblin archer"), Dir.West);
        var (pest, shooter) = (b.Foes.First(f => f.Foe!.Rule.Range == 1), b.Foes.First(f => f.Foe!.Rule.Range > 1));
        foreach (var name in new[] { "Thief", "Healer" })
        {
            while (b.Active.Name != name) b.EndTurn();
            foreach (var h in b.Heroes.Where(h => h != b.Active)) (h.X, h.Y) = (9, 6 + h.Index);
            (b.Active.X, b.Active.Y, pest.X, pest.Y, shooter.X, shooter.Y) = (7, 7, 6, 7, 3, 7);
            view = new BattleView(g);
            view.Key(name == "Thief" ? Keys.F : Keys.D2);
            Save($"36-close-{name.ToLower()}-near", g, normal, view);
            view.Key(Keys.Tab);
            Save($"36-close-{name.ToLower()}-small", g, new Size(884, 600), view);
        }

        g = NewGame(levels, Classic(), 0, 3, 4, 8);
        b = Start(g, Group(2, 4, "ogre", "ooze", "spider", "spider"), Dir.West);
        while (!b.Active.IsHero) b.MonsterStep();
        Save("37-battle-new-monsters", g, normal, new BattleView(g));
    }
}
