namespace DungeonCrawler;

/// <summary>Tests for combat, and automatic fights that show how hard the monsters are.</summary>
static class BattleChecks
{
    /// <summary>A party in the style of a fighter, healer, wizard and thief.</summary>
    static List<Character> Classic()
    {
        static Character Make(string name, Dictionary<string, int> a, Dictionary<string, int> s) { var c = new Character { Name = name, Attributes = a, Skills = s }; c.Outfit(); return c; }
        return
        [
            Make("Fighter", new() { ["Strength"] = 8, ["Endurance"] = 6 }, new() { ["Bludgeons"] = 1, ["Shields"] = 1, ["Armor"] = 1 }),
            Make("Healer", new() { ["Spirit"] = 7, ["Intellect"] = 5, ["Perception"] = 6, ["Strength"] = 5 }, new() { ["Hexes"] = 1, ["Warding"] = 1, ["Restoration"] = 1 }),
            Make("Wizard", new() { ["Intellect"] = 8, ["Endurance"] = 6 }, new() { ["Elemental"] = 2 }),
            Make("Thief", new() { ["Perception"] = 7, ["Endurance"] = 6, ["Agility"] = 6 }, new() { ["Ranged"] = 1, ["Thievery"] = 1, ["Stealth"] = 1 })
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

    static Battle Start(Game g, Pack p, Dir toward, bool caught = false, bool unaware = false)
    {
        g.Level.Packs.Add(p);
        return g.Battle = new Battle(g, p, toward, caught, unaware, g.Random);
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
        var (fighter, thief, wizard, goblin) = (Find("Fighter"), Find("Thief"), Find("Wizard"), Find("the goblin"));
        void Put(Unit u, int x, int y) => (u.X, u.Y) = (x, y);
        foreach (var u in b.Units.ToList()) u.Gone = u != fighter && u != thief && u != wizard && u != goblin;
        g.Bearer = wizard.Index;       // somebody has to hold the light
        Put(goblin, 8, 7); Put(fighter, 7, 7); Put(thief, 6, 6); Put(wizard, 7, 8);
        expect(b.AttackOdds(fighter, goblin) is { Solid: 65, Glance: 20, Miss: 15 }, "fighter against goblin: 65 / 20 / 15");
        expect(b.AttackOdds(wizard, goblin) is { Solid: 40, Glance: 20, Miss: 40 }, "wizard with a cudgel: 40 / 20 / 40");
        expect(b.AttackOdds(thief, goblin) is { Solid: 60, Glance: 20, Miss: 20 }, "thief with a bow: 60 / 20 / 20");
        int near = b.AttackOdds(thief, goblin).Solid;
        Put(thief, 7, 6);
        expect(b.AttackOdds(thief, goblin).Solid == near + Rules.Current.Combat.CrowdedHit, "bows are worse with an enemy beside you");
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

        var bones = new Unit { Foe = new Monster { Kind = "skeleton", Hp = 2 }, X = 8, Y = 8 };
        expect(bones.Wound == Wound.Healthy, "skeletons ignore wounds");
        expect(b.AttackOdds(fighter, bones).Damage > b.AttackOdds(fighter, goblin).Damage && b.AttackOdds(thief, bones).Damage < b.AttackOdds(thief, goblin).Damage, "maces crush bones, arrows barely scratch them");

        WardsLast(levels, expect);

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
        Balance(levels);
        if (shots != null) Pictures(levels, shots);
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
        int mace = b.AttackOdds(fighter, ooze).Damage;
        (fighter.Hero!.Skills["Blades"], fighter.Hero.Weapon) = (1, "Short Sword");
        expect(b.AttackOdds(fighter, ooze).Damage * 2 <= mace + 1, "a sword does half as much to an ooze as a mace");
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

    /// <summary>Plays one hero's turn sensibly, if not brilliantly.</summary>
    static void Play(Battle b)
    {
        var u = b.Active;
        var c = u.Hero!;
        var foes = b.Foes.Where(f => f.Standing).ToList();
        foreach (var s in c.Spells.Where(s => b.CanCast(u, s)))
        {
            if (s.Kind == "heal")
            {
                var hurt = b.Heroes.Where(h => !h.Gone && !h.Hero!.Dead && h.Hp * 2 <= h.MaxHp && b.ValidTarget(u, s, h.X, h.Y)).MinBy(h => h.Hp);
                if (hurt != null && b.Cast(s, hurt.X, hurt.Y)) return;
            }
            else if (s.Kind == "damage")
            {
                var t = foes.Where(f => b.ValidTarget(u, s, f.X, f.Y)).MinBy(f => f.Hp);
                if (t != null && b.Cast(s, t.X, t.Y)) return;
            }
        }
        if (b.Fallen() != null && b.Help()) return;
        var target = foes.Where(f => b.CanAttack(u, f)).MinBy(f => f.Hp);
        if (target != null && u.CanAct) { b.Attack(target); return; }
        if (u.CanAct && u.CanMove && !u.Moved)
        {
            int range = b.Weapon(u).Range;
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

    /// <summary>The ready-made party with the best the shop has for them.</summary>
    static List<Character> GearedUp()
    {
        var party = Party.ReadyMade();
        foreach (var c in party)
            foreach (var i in Rules.Current.Items.Where(i => i.ShopOnly && c.CanUse(i) && (!i.TwoHanded || i.Skill == "Ranged")).OrderBy(i => i.Damage + i.Blocks)) { c.Pack.Add(i.Name); c.ToggleEquip(i); }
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
            ("1 ogre", 1, 6, 9, Dir.West, 5, 9, ["ogre"])
        ];
        foreach (var (who, make) in new (string, Func<List<Character>>)[] { ("ready-made", Party.ReadyMade), ("classic", Classic), ("geared up", GearedUp) })
            foreach (var f in fights)
            {
                const int tries = 150;
                int won = 0, stuck = 0, rounds = 0, downs = 0, dead = 0; double health = 0;
                for (int seed = 0; seed < tries; seed++)
                {
                    var g = NewGame(levels, make(), f.Depth, f.X, f.Y, seed);
                    var b = Start(g, Group(f.PackX, f.PackY, f.Kinds), f.Toward);
                    if (!RunFight(b)) stuck++;
                    rounds += b.Round;
                    downs += b.Heroes.Count(h => h.Hp <= 0);
                    dead += b.Heroes.Count(h => h.Hero!.Dead);
                    if (b.Outcome == Outcome.Won) won++;
                    health += g.Party.Sum(c => c.Hp) / (double)g.Party.Sum(c => c.MaxHp);
                }
                Console.WriteLine($"     {who,-10} v {f.Name,-22} won {won * 100 / tries,3}%   rounds {rounds / (double)tries,4:0.0}   health left {health * 100 / tries,3:0}%   fallen {downs / (double)tries:0.00}   dead {dead / (double)tries:0.00}{(stuck > 0 ? $"   STUCK {stuck}" : "")}");
            }
    }

    static void Pictures(string levels, string shots)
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
        g.Level.Packs[0] = Group(6, 8, "skeleton", "rat", "rat"); g.Turn(0);
        Save("31-skeleton-and-rats", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "spider", "spider", "spider"); g.Turn(0);
        Save("35-spiders", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "ooze"); g.Turn(0);
        Save("35-ooze", g, normal, null);
        g.Level.Packs[0] = Group(6, 8, "ogre"); g.Turn(0);
        Save("36-ogre", g, normal, null);
        g.Level.Packs.Clear();

        var b = Start(g, Group(6, 8, "goblin", "goblin", "goblin archer"), Dir.East);
        for (int i = 0; i < 9 && b.Outcome == Outcome.None; i++) if (b.Active.IsHero) Play(b); else b.MonsterStep();
        while (b.Outcome == Outcome.None && !(b.Active.IsHero && b.Active is { Moved: false, Acted: false })) if (b.Active.IsHero) b.EndTurn(); else b.MonsterStep();
        var view = new BattleView(g);
        b.Effects.Clear();
        Save("32-battle-doorway", g, normal, view);
        view.Key(Keys.F);
        Save("33-battle-aiming-small", g, new Size(884, 600), view);

        g = NewGame(levels, Classic(), 0, 3, 4, 8);
        b = Start(g, Group(2, 4, "rat", "rat", "rat", "skeleton"), Dir.West);
        b.Heroes.First(h => h.Name == "Wizard").Hp = 0; b.Heroes.First(h => h.Name == "Wizard").DownRounds = 2;
        b.Heroes.First(h => h.Name == "Thief").Hp = 6; b.Heroes.First(h => h.Name == "Fighter").Warded = 2;
        while (!b.Active.IsHero || b.Active.Name == "Wizard") if (b.Active.IsHero) b.EndTurn(); else b.MonsterStep();
        Save("34-battle-hall-fallen", g, normal, new BattleView(g));

        g = NewGame(levels, Classic(), 0, 3, 4, 8);
        b = Start(g, Group(2, 4, "ogre", "ooze", "spider", "spider"), Dir.West);
        while (!b.Active.IsHero) b.MonsterStep();
        Save("37-battle-new-monsters", g, normal, new BattleView(g));
    }
}
