namespace DungeonCrawler;

enum Tile { Void, Floor, Wall, Exit }
enum Wound { Healthy, Wounded, Critical }
enum Outcome { None, Won, Fled, Lost }

/// <summary>Someone on the battlefield: a party member or a monster.</summary>
sealed class Unit
{
    public Character? Hero;
    public Monster? Foe;
    public int Number;          // tells apart monsters of the same kind; 0 when there is only one
    public int Index, X, Y, StepsLeft, DownRounds;
    public int Darts;           // already paid for, and still to be thrown this turn
    public Spell? Throwing;     // the spell they belong to
    // The magic on them: how many rounds are left, and whose place in the turn order it wears down on (-1 for the end of their own turn).
    public readonly Dictionary<Charm, (int Rounds, int On)> Charms = [];
    public int ThornDamage;
    public double Initiative;
    public bool Moved, Acted, Braced, Stable, Gone, Surprised;

    static CombatRules C => Rules.Current.Combat;
    public bool IsHero => Hero != null;
    public int Has(Charm charm) => Charms.GetValueOrDefault(charm).Rounds;
    public void Enchant(Charm charm, int rounds, int on = -1) { if (rounds > 0) Charms[charm] = (rounds, on); else Charms.Remove(charm); }
    public void WearDown(int on) { foreach (var (charm, left) in Charms.ToList()) if (left.On == on) Enchant(charm, left.Rounds - 1, on); }
    public int Warded { get => Has(Charm.Ward); set => Enchant(Charm.Ward, value, Charms.TryGetValue(Charm.Ward, out var now) ? now.On : -1); }
    public int Slowed { get => Has(Charm.Slow); set => Enchant(Charm.Slow, value); }
    public bool Asleep => Has(Charm.Sleep) > 0;
    public bool Woken;          // has slept in this fight, and won't again
    /// <summary>What they resist hexes with: the mind against sleep and dread, and the body against the rest.</summary>
    public int Resistance(Spell s) => s.Mental ? Hero?.Attribute("Spirit") ?? Foe!.Rule.Mind : Hero?.Attribute("Endurance") ?? Foe!.Rule.Body;
    /// <summary>Up, awake and aware, so a danger to enemies beside them.</summary>
    public bool Alert => Standing && !Surprised && !Asleep;
    public string Name => Hero?.Name ?? (Number > 0 ? $"{Foe!.Kind} {Number}" : "the " + Foe!.Kind);
    public string Title => char.ToUpper(Name[0]) + Name[1..];
    public int Hp { get => Hero?.Hp ?? Foe!.Hp; set { if (Hero != null) Hero.Hp = value; else Foe!.Hp = value; } }
    public int MaxHp => Hero?.MaxHp ?? Foe!.Rule.Hp;
    public int Agility => Hero?.Attribute("Agility") ?? Foe!.Rule.Agility;
    public int Dodge => Hero?.Dodge ?? Foe!.Rule.Guard;
    public int StrikesLeft;     // attacks a monster can still make this turn
    public bool Raised;         // about to smash someone on its next turn
    public bool Smashed;        // has tried that in this fight, and won't again
    public int Dealt;           // damage done so far, to compare characters
    public Unit? LastHurtBy;
    public readonly Dictionary<Unit, int> HurtBy = [];      // how much each enemy has hurt them
    public bool Standing => !Gone && Hp > 0;
    public bool Down => IsHero && !Gone && Hp <= 0 && !Hero!.Dead;

    public Wound Wound => Foe is { Rule.Painless: true } ? Wound.Healthy
        : Hp * 100 <= MaxHp * C.CriticalAt ? Wound.Critical : Hp * 100 <= MaxHp * C.WoundedAt ? Wound.Wounded : Wound.Healthy;

    public int MaxSteps
    {
        get
        {
            int steps = Foe?.Rule.Steps ?? Hero!.Steps;
            if (Wound != Wound.Healthy) steps--;
            if (Slowed > 0) steps -= C.SlowedSteps;
            return Math.Max(1, steps);
        }
    }

    // The badly hurt can move or act, but not both.
    public bool CanMove => StepsLeft > 0 && !(Acted && Wound == Wound.Critical);
    public bool CanAct => !Acted && !(Moved && Wound == Wound.Critical);
}

/// <summary>The chances of an attack, in percent, and the least and most a solid hit does.</summary>
readonly record struct Odds(int Solid, int Glance, int Low, int High)
{
    public double Damage => (Low + High) / 2.0;
    public int Miss => 100 - Solid - Glance;
}

/// <summary>Something to show briefly on the battlefield.</summary>
sealed record Effect(int X, int Y, string Text, Color Color, int FromX = -1, int FromY = -1, bool Melee = false) { public double Born = -1; }

/// <summary>One fight. The 3x3 squares around the party become a grid, with 4 tiles to a square and walls between them.</summary>
sealed class Battle
{
    public const int Size = 16;
    static readonly Item Fists = new("Fists", "weapon", [1, 1], Type: "bludgeoning");
    static readonly Color Bad = Color.FromArgb(255, 110, 90), Good = Color.FromArgb(130, 220, 130), Plain = Color.FromArgb(235, 230, 215), Magic = Color.FromArgb(150, 190, 255);

    readonly Game game;
    readonly Random random;
    readonly int left, top;         // the map square in the top left corner
    readonly Tile[,] tiles = new Tile[Size, Size];
    int turn = -1;
    Unit? again, extra;             // who will get another turn, and who is having one now
    readonly Dictionary<(int X, int Y), (int Rounds, int On)> ice = [];

    public readonly Pack Pack;
    public readonly List<Unit> Units = [];      // in turn order
    public readonly List<Effect> Effects = [];
    public int Round = 1, EarnedXp, EarnedGold;
    public Outcome Outcome;
    public (int X, int Y) FledTo = (-1, -1);

    static CombatRules C => Rules.Current.Combat;
    public Tile this[int x, int y] => x < 0 || y < 0 || x >= Size || y >= Size ? Tile.Void : Iced(x, y) ? Tile.Wall : tiles[x, y];
    /// <summary>Whether a conjured wall of ice stands there. It blocks like any other wall, but lets light through.</summary>
    public bool Iced(int x, int y) => ice.ContainsKey((x, y));
    public Unit Active => extra ?? Units[turn];
    public IEnumerable<Unit> Heroes => Units.Where(u => u.IsHero);
    public IEnumerable<Unit> Foes => Units.Where(u => !u.IsHero);
    public Unit? StandingAt(int x, int y) => Units.Find(u => u.Standing && u.X == x && u.Y == y);
    public static int Distance(int x, int y, int tx, int ty) => Math.Max(Math.Abs(tx - x), Math.Abs(ty - y));
    static int Distance(Unit a, Unit b) => Distance(a.X, a.Y, b.X, b.Y);

    public Battle(Game game, Pack pack, Dir toward, bool partySurprised, bool foesSurprised, Random random, bool distant = false)
    {
        (this.game, this.Pack, this.random) = (game, pack, random);
        // The party's square is in the middle, or the empty one between them when they attack from a distance.
        (left, top) = distant ? (game.X + Dirs.Dx[(int)toward] - 1, game.Y + Dirs.Dy[(int)toward] - 1) : (game.X - 1, game.Y - 1);
        BuildTiles();

        // Both sides start in their own square, facing each other. "Deep" counts tiles away from the enemy, 0 to 3.
        (int X, int Y) Spot(int cellX, int cellY, Dir facing, int deep, int lane)
        {
            int x = (cellX - left) * 5 + 1, y = (cellY - top) * 5 + 1;
            return facing switch { Dir.North => (x + lane, y + deep), Dir.South => (x + lane, y + 3 - deep), Dir.East => (x + 3 - deep, y + lane), _ => (x + deep, y + lane) };
        }
        var party = Enumerable.Range(0, game.Party.Count).Where(i => !game.Party[i].Dead).ToList();
        // The marching order, unless they are caught off guard. If someone in front is dead, the next one steps up.
        if (partySurprised) party = party.OrderBy(_ => random.Next()).ToList();
        for (int n = 0; n < party.Count; n++)
        {
            var u = new Unit { Hero = game.Party[party[n]], Index = party[n], Surprised = partySurprised };
            (u.X, u.Y) = Spot(game.X, game.Y, toward, (n < DungeonCrawler.Party.FrontRow ? 1 : 3) - (distant ? 1 : 0), 1 + n % 2);
            Units.Add(u);
        }
        int close = 0, far = 0;
        for (int i = 0; i < pack.Members.Count; i++)
        {
            var m = pack.Members[i];
            bool back = m.Rule.Range > 1 ? far < 4 : close >= 4;
            int n = back ? far++ : close++;
            var u = new Unit { Foe = m, Index = i, Surprised = foesSurprised };
            (u.X, u.Y) = Spot(pack.X, pack.Y, toward.Turn(2), back ? 3 : 1, new[] { 1, 2, 0, 3 }[n % 4]);
            Units.Add(u);
        }
        foreach (var kind in Foes.GroupBy(f => f.Foe!.Kind).Where(k => k.Count() > 1))
        {
            int number = 0;
            foreach (var u in kind) u.Number = ++number;
        }
        foreach (var u in Units) u.Initiative = u.Agility + random.NextDouble() * 4;
        Units.Sort((a, b) => b.Initiative.CompareTo(a.Initiative));
        NextTurn();
    }


    // ---- The ground ----

    void BuildTiles()
    {
        var level = game.Level;
        Edge? Between(int cx, int cy, bool vertical)      // the edge on the left (or top) of a square
        {
            if (level.Contains(left + cx, top + cy)) return level[left + cx, top + cy].Sides[(int)(vertical ? Dir.West : Dir.North)];
            int bx = left + cx - (vertical ? 1 : 0), by = top + cy - (vertical ? 0 : 1);
            return level.Contains(bx, by) ? level[bx, by].Sides[(int)(vertical ? Dir.East : Dir.South)] : null;
        }
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int lx = x % 5, ly = y % 5;
                if (lx == 0 && ly == 0) { tiles[x, y] = Tile.Wall; continue; }
                if (lx != 0 && ly != 0) { tiles[x, y] = level.Contains(left + x / 5, top + y / 5) ? Tile.Floor : Tile.Void; continue; }
                bool vertical = lx == 0;
                int along = vertical ? ly : lx, line = vertical ? x : y;
                var edge = Between(x / 5, y / 5, vertical);
                bool open = edge != null && (edge.Kind == EdgeKind.Open || (edge.Passable && along is 2 or 3 && edge.Passable));
                tiles[x, y] = !open ? Tile.Wall : line is 0 or 15 ? Tile.Exit : Tile.Floor;
            }
        // Where four open squares meet there is no pillar.
        for (int y = 5; y < 15; y += 5)
            for (int x = 5; x < 15; x += 5)
                if (tiles[x - 1, y] == Tile.Floor && tiles[x + 1, y] == Tile.Floor && tiles[x, y - 1] == Tile.Floor && tiles[x, y + 1] == Tile.Floor) tiles[x, y] = Tile.Floor;

        // Rooms nobody can reach from here stay hidden.
        var seen = new HashSet<(int, int)>();
        var todo = new Stack<(int X, int Y)>([(7, 7)]);
        while (todo.TryPop(out var p))
        {
            if (this[p.X, p.Y] is not (Tile.Floor or Tile.Exit) || !seen.Add(p)) continue;
            for (int d = 0; d < 4; d++) todo.Push((p.X + Dirs.Dx[d], p.Y + Dirs.Dy[d]));
        }
        var hidden = new List<(int, int)>();
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (!seen.Contains((x, y)) && (tiles[x, y] != Tile.Wall || !Enumerable.Range(0, 9).Any(i => seen.Contains((x + i % 3 - 1, y + i / 3 - 1))))) hidden.Add((x, y));
        foreach (var (x, y) in hidden) tiles[x, y] = Tile.Void;
    }

    (int Cell, double Part) Place(int t) => t == 15 ? (2, 1) : t % 5 == 0 ? (t / 5, 0) : (t / 5, (t % 5 - 0.5) / 4);

    /// <summary>How brightly a tile is lit, by wall torches and by whoever carries (or dropped) the party's torch.</summary>
    public double LightAt(int x, int y)
    {
        var ((cx, fx), (cy, fy)) = (Place(x), Place(y));
        cx += left; cy += top;
        if (!game.Level.Contains(cx, cy)) return 0;
        if (game.Level[cx, cy].MagicDark) return 0;
        double light = game.Level.LightAt(cx, cy, cx + fx, cy + fy);
        // The torch, and a conjured lantern. Two lights together are no brighter than the nearer one.
        double carried = 0;
        foreach (var u in Units)
            if (u.IsHero && !u.Gone && (game.HoldsTorch(u.Index) || u.Hero == game.LanternBearer) && Clear(u.X, u.Y, x, y, true))
                carried = Math.Max(carried, game.CarriedLight(Math.Sqrt((x - u.X) * (x - u.X) + (y - u.Y) * (y - u.Y)) / 4.5));
        return light + carried;
    }

    /// <summary>Whether nothing solid lies between two tiles.</summary>
    public bool Sees(int x, int y, int tx, int ty) => Clear(x, y, tx, ty, false);

    bool Clear(int x, int y, int tx, int ty, bool throughIce)
    {
        int n = Distance(x, y, tx, ty) * 2;
        for (int i = 1; i < n; i++)
        {
            int px = (int)Math.Floor(x + (tx - x) * (double)i / n + 0.5), py = (int)Math.Floor(y + (ty - y) * (double)i / n + 0.5);
            if ((px, py) != (tx, ty) && (px, py) != (x, y) && this[px, py] is Tile.Wall or Tile.Void && !(throughIce && Iced(px, py))) return false;
        }
        return true;
    }

    /// <summary>Every tile a unit can get to and the way there. Friends can be passed, but not stopped on.</summary>
    public Dictionary<(int X, int Y), (int Steps, (int X, int Y) From)> Reach(Unit u, int steps, bool passFriends = true)
    {
        var found = new Dictionary<(int X, int Y), (int Steps, (int X, int Y) From)> { [(u.X, u.Y)] = (0, (u.X, u.Y)) };
        // The nearest first, and among those the first found, so the same fight always goes the same way.
        var todo = new PriorityQueue<(int X, int Y), (int, int)>([((u.X, u.Y), (0, 0))]);
        int order = 0;
        while (todo.TryDequeue(out var p, out var rank))
        {
            if (rank.Item1 > found[p].Steps || this[p.X, p.Y] == Tile.Exit) continue;
            for (int d = 0; d < 4; d++)
            {
                (int X, int Y) next = (p.X + Dirs.Dx[d], p.Y + Dirs.Dy[d]);
                if (this[next.X, next.Y] is Tile.Wall or Tile.Void) continue;
                int cost = found[p].Steps + StepCost(u, p.X, p.Y, next.X, next.Y);
                if (cost > steps || (found.TryGetValue(next, out var known) && known.Steps <= cost)) continue;
                if (StandingAt(next.X, next.Y) is { } other && (!passFriends || other.IsHero != u.IsHero)) continue;
                found[next] = (cost, p);
                todo.Enqueue(next, (cost, ++order));
            }
        }
        foreach (var o in Units) if (o != u && o.Standing) found.Remove((o.X, o.Y));
        return found;
    }

    /// <summary>Whether someone has an enemy ready to fight right beside a tile.</summary>
    bool Beside(Unit enemy, int x, int y) => Distance(enemy.X, enemy.Y, x, y) <= 1 && Sees(enemy.X, enemy.Y, x, y);

    /// <summary>The enemies right beside someone, who get in the way of shooting, casting and leaving.</summary>
    public int Crowd(Unit u) => Units.Count(o => o.Alert && o.IsHero != u.IsHero && Beside(o, u.X, u.Y));

    /// <summary>Whether someone holding the line beside a tile stops a monster from leaving it.</summary>
    public bool Held(Unit u, int x, int y) => !u.IsHero && Units.Any(h => h.Has(Charm.Hold) > 0 && h.Standing && Beside(h, x, y));

    /// <summary>The steps it takes to move to the next tile: more for each enemy left behind, and more than anyone has where the line is held.</summary>
    public int StepCost(Unit u, int x, int y, int tx, int ty) => Held(u, x, y) ? 1000 :
        1 + C.LeaveSteps * Units.Count(o => o.Alert && o.IsHero != u.IsHero && Beside(o, x, y) && !Beside(o, tx, ty));

    // ---- Turns ----

    void Say(string text) => game.Say(text, Active.IsHero ? Tone.Party : Tone.Foe);

    void Show(int x, int y, string text, Color color, int fromX = -1, int fromY = -1) => Effects.Add(new Effect(x, y, text, color, fromX, fromY));

    public void NextTurn()
    {
        while (!CheckOver())
        {
            (extra, again) = (again is { Standing: true } ? again : null, null);
            if (extra != null) { Begin(extra); return; }
            if (++turn >= Units.Count)
            {
                turn = 0;
                game.Say($"Round {++Round}", Tone.Heading);
                foreach (var each in Units) each.Surprised = false;
            }
            // Protection wears down as the turn order comes back to whoever cast it, so everyone gets as much. So does ice.
            foreach (var each in Units) each.WearDown(turn);
            foreach (var (at, left) in ice.Where(i => i.Value.On == turn).ToList()) if (left.Rounds > 1) ice[at] = (left.Rounds - 1, turn); else ice.Remove(at);
            var u = Active;
            if (u.Down && !u.Stable && --u.DownRounds <= 0)
            {
                u.Hero!.Dead = true;
                Say($"{u.Name} has died.");
                Show(u.X, u.Y, "dead", Bad);
            }
            if (!u.Standing || u.Surprised) continue;
            if (u.Asleep)
            {
                Say($"{u.Title} sleeps on.");
                Show(u.X, u.Y, "zzz", Magic);
                u.WearDown(-1);
                if (!u.Asleep) Wake(u);
                continue;
            }
            Begin(u);
            return;
        }
    }

    void Wake(Unit u)
    {
        u.Enchant(Charm.Sleep, 0);
        u.Woken = true;
        Say($"{u.Title} wakes up, and won't be caught that way again.");
    }

    static void Begin(Unit u)
    {
        u.Braced = u.Moved = u.Acted = false;
        u.Darts = 0;
        u.StrikesLeft = u.Foe?.Rule.Strikes ?? 1;
        u.StepsLeft = u.MaxSteps;
    }

    /// <summary>Ends the active unit's turn. Hexes on them wear down.</summary>
    public void EndTurn()
    {
        if (Outcome != Outcome.None) return;
        if (extra == null) Active.WearDown(-1);
        NextTurn();
    }

    bool CheckOver()
    {
        if (Outcome != Outcome.None) return true;
        if (!Foes.Any(f => f.Standing)) Outcome = Outcome.Won;
        else if (!Heroes.Any(h => h.Standing)) Outcome = Heroes.Any(h => h.Gone) ? Outcome.Fled : Outcome.Lost;
        return Outcome != Outcome.None;
    }

    /// <summary>Whether the active unit has anything left to do this turn.</summary>
    public bool Finished => !Active.CanAct && !Active.CanMove && !(Active.Darts > 0 && Active.Hero!.Spells.Any(s => CanCast(Active, s) && Foes.Any(f => f.Standing && ValidTarget(Active, s, f.X, f.Y))));

    public bool Step(Dir d)
    {
        var u = Active;
        int x = u.X + Dirs.Dx[(int)d], y = u.Y + Dirs.Dy[(int)d];
        if (Outcome != Outcome.None || !u.CanMove || this[x, y] is Tile.Wall or Tile.Void || StandingAt(x, y) != null) return false;
        int cost = StepCost(u, u.X, u.Y, x, y);
        if (cost > u.StepsLeft) return false;
        u.StepsLeft -= cost;
        Place(u, x, y);
        return true;
    }

    /// <summary>Walks the active unit to a tile, if it is close enough.</summary>
    public bool WalkTo(int x, int y)
    {
        var u = Active;
        if (Outcome != Outcome.None || !u.CanMove || (x, y) == (u.X, u.Y) || !Reach(u, u.StepsLeft).TryGetValue((x, y), out var way)) return false;
        u.StepsLeft -= way.Steps;
        Place(u, x, y);
        return true;
    }

    void Place(Unit u, int x, int y)
    {
        (u.X, u.Y, u.Moved) = (x, y, true);
        if (this[x, y] != Tile.Exit) return;
        u.Gone = true;
        Say($"{u.Title} escapes.");
        if (u.IsHero)
        {
            int cx = left + (x == 0 ? -1 : x == 15 ? 3 : x / 5), cy = top + (y == 0 ? -1 : y == 15 ? 3 : y / 5);
            if (game.Level.Contains(cx, cy) && game.Level.PackAt(cx, cy) == null) FledTo = (cx, cy);
        }
        else EarnedXp += game.XpFor(u.Foe!.Rule);       // driving something off counts as beating it
        NextTurn();
    }

    /// <summary>Gives up the action to move again.</summary>
    public bool Dash()
    {
        if (!Active.CanAct || Active.Wound == Wound.Critical) return false;
        Active.Acted = true;
        Active.StepsLeft += Active.MaxSteps;
        return true;
    }

    /// <summary>Whether someone has a shield ready. One put away to hold the torch doesn't count.</summary>
    public bool HasShield(Unit u) => u.Hero?.Hands(game.HoldsTorch(u.Index)).Off is { Kind: "shield" };

    /// <summary>Gives up moving to be harder to hit until the next turn, behind a shield.</summary>
    public bool Brace()
    {
        if (!HasShield(Active) || Active.Moved || !Active.CanMove) return false;
        (Active.Braced, Active.Moved, Active.StepsLeft) = (true, true, 0);
        Show(Active.X, Active.Y, "braced", Plain);
        return true;
    }

    public Unit? Fallen() => Heroes.FirstOrDefault(h => h.Down && !h.Stable && Distance(Active, h) <= 1);

    /// <summary>Stops a fallen ally nearby from dying.</summary>
    public bool Help()
    {
        if (!Active.CanAct || Fallen() is not { } friend) return false;
        (friend.Stable, Active.Acted) = (true, true);
        Say($"{Active.Name} stops {friend.Name}'s bleeding.");
        Show(friend.X, friend.Y, "stable", Good);
        return true;
    }

    // ---- Attacks ----

    /// <summary>What someone attacks with. Against a distant target that can mean a sling instead of the weapon in hand, and against a close one something other than a bow.</summary>
    public Item Weapon(Unit u, Unit? to = null)
    {
        bool close = to != null && Distance(u, to) <= 1;
        if (u is { Raised: true, Foe.Rule: var big }) return new Item(big.Name, "weapon", [big.Damage[0] * big.Smash, big.Damage[1] * big.Smash], Type: big.Type, Range: big.Range);
        if (u.Foe is { Rule: var rule })
            return close && rule.Range > 1 ? new Item(rule.Name, "weapon", rule.CloseDamage ?? rule.Damage, Type: rule.Type) : new Item(rule.Name, "weapon", rule.Damage, Type: rule.Type, Range: rule.Range);
        var main = u.Hero!.Hands(game.HoldsTorch(u.Index)).Main;
        if (close && u.Hero.TooClose(main)) return Backup(u) ?? Fists;
        return (to != null && !close ? Sidearm(u) : null) ?? main ?? Fists;
    }

    public Item? Backup(Unit u) => u.Hero?.Backup(game.HoldsTorch(u.Index));
    public Item? Sidearm(Unit u) => u.Hero?.Sidearm(game.HoldsTorch(u.Index));
    public int SpellFailure(Unit u) => u.Hero!.SpellFailure(game.HoldsTorch(u.Index));

    /// <summary>The chance, in percent, that an enemy right beside them spoils a spell.</summary>
    public int SpellSpoiled(Unit u, Spell s) => !s.Steady && Crowd(u) > 0 ? C.CrowdedSpell : 0;

    public int Blocks(Unit u) => (u.IsHero ? u.Hero!.Blocks(game.HoldsTorch(u.Index)) : u.Foe!.Rule.Blocks) + (u.Warded > 0 ? C.WardBlocks : 0);

    public bool InRange(Unit from, Unit to, int range) => Distance(from, to) <= range && Sees(from.X, from.Y, to.X, to.Y);
    public bool CanAttack(Unit from, Unit to) => from.IsHero != to.IsHero && to.Standing && InRange(from, to, Weapon(from, to).Range);

    /// <summary>The furthest a hero can attack: with the weapon in hand, a sling, or a spell they have a cast for.</summary>
    public int AttackRange(Unit u) => Math.Max(Math.Max(Weapon(u).Range, Sidearm(u)?.Range ?? 1),
        u.Hero!.Spells.Where(s => s.Harms && u.Hero.HasCast(s)).Select(s => s.Range).DefaultIfEmpty(1).Max());

    /// <summary>Every tile a unit could attack this turn, after walking first if that helps.</summary>
    public HashSet<(int X, int Y)> InReach(Unit u, int range, bool walking = true, int least = 1)
    {
        var found = new HashSet<(int X, int Y)>();
        if (!u.CanAct && u.Darts == 0) return found;
        var from = new List<(int X, int Y)> { (u.X, u.Y) };
        // The critically wounded can move or act, but not both. Stepping onto an exit leaves the fight.
        if (walking && u.CanMove && u.Wound != Wound.Critical) from.AddRange(Reach(u, u.StepsLeft).Keys.Where(p => this[p.X, p.Y] == Tile.Floor));
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (this[x, y] is Tile.Floor or Tile.Exit && from.Any(p => Distance(p.X, p.Y, x, y) is var far && far >= least && far <= range && Sees(p.X, p.Y, x, y))) found.Add((x, y));
        return found;
    }

    /// <summary>What an attack is worth before dice: resistances, half damage for glancing blows and the weakened, then armor.</summary>
    int Damage(Unit from, Unit to, Item weapon, int raw, bool glancing)
    {
        double amount = raw;
        if (from.Has(Charm.Weaken) > 0) amount /= 2;
        if (to.Foe != null) amount *= to.Foe.Rule.WeakTo == weapon.Type ? 1.5 : to.Foe.Rule.Resists == weapon.Type ? 0.5 : 1;
        if (glancing) amount /= 2;
        int armor = Blocks(to);
        if (weapon.Type == "bludgeoning") armor /= 2;       // crushing blows ignore half of it
        return Math.Max(1, (int)Math.Ceiling(amount) - armor);
    }

    /// <summary>Whether someone is too poorly lit to aim at well from a distance.</summary>
    public bool InShadow(Unit u) => LightAt(u.X, u.Y) < 0.12;

    static int Bonus(Unit from, Item weapon) => from.Hero?.DamageBonus(weapon) ?? 0;

    Odds Chances(Unit from, Unit to, int attribute, int rank, bool ranged, int low, int high, int handling = 0, bool steady = false)
    {
        int solid = C.HitBase + handling + C.HitPerPoint * (attribute - to.Dodge) + C.HitPerRank * rank;
        solid += from.Wound switch { Wound.Critical => C.CriticalHit, Wound.Wounded => C.WoundedHit, _ => 0 };
        if (from.Slowed > 0) solid += C.SlowedHit;
        if (from.Has(Charm.Blind) > 0) solid += C.BlindHit;
        if (to.Braced) solid += C.BracedHit;
        if (ranged)
        {
            if (from.IsHero && InShadow(to)) solid += C.DarkHit;
            if (!steady && Crowd(from) > 0) solid += C.CrowdedHit;
        }
        solid = Math.Clamp(solid, 5, 100 - C.LeastMiss);
        return new Odds(solid, Math.Min(C.GlanceBand, 100 - C.LeastMiss - solid), low, high);
    }

    public Odds AttackOdds(Unit from, Unit to)
    {
        var w = Weapon(from, to);
        int bonus = Bonus(from, w);
        string skill = w.Skill;
        return Chances(from, to, from.IsHero ? from.Hero!.Attribute(from.Hero.AttackAttribute(w)) : from.Foe!.Rule.Aim, from.IsHero && skill != "" ? from.Hero!.Skill(skill) : 0,
            w.Range > 1, Damage(from, to, w, Math.Max(1, w.Low + bonus), false), Damage(from, to, w, Math.Max(1, w.High + bonus), false),
            from.IsHero ? from.Hero!.HandlingHit(w, game.HoldsTorch(from.Index)) : 0);
    }

    public bool Attack(Unit to)
    {
        var u = Active;
        if (Outcome != Outcome.None || !u.CanAct || !CanAttack(u, to)) return false;
        var w = Weapon(u, to);
        var odds = AttackOdds(u, to);
        bool smash = u.Raised;
        u.Raised = false;
        u.Acted = smash || --u.StrikesLeft <= 0;
        if (smash) Say($"{u.Title} brings its club crashing down!");
        Effects.Add(new Effect(to.X, to.Y, "", Plain, u.X, u.Y, w.Range <= 1));
        bool thorny = to.Has(Charm.Thorns) > 0 && Distance(u, to) <= 1;
        int roll = random.Next(100);
        if (roll >= odds.Solid + odds.Glance) Missed(u, to);
        else
        {
            bool glancing = roll >= odds.Solid;
            int amount = Damage(u, to, w, Math.Max(1, random.Next(w.Low, w.High + 1) + Bonus(u, w)), glancing);
            Say($"{u.Title} {(glancing ? "grazes" : "hits")} {to.Name} for {amount}.");
            Hurt(to, amount);
        }
        if (thorny)
        {
            Say($"The thorns around {to.Name} tear at {u.Name} for {to.ThornDamage}.");
            Hurt(u, to.ThornDamage);
        }
        CheckOver();
        return true;
    }

    void Missed(Unit u, Unit to) { Say($"{u.Title} misses {to.Name}."); Show(to.X, to.Y, "miss", Plain); }

    void Hurt(Unit u, int amount)
    {
        var before = u.Wound;
        if (u.IsHero != Active.IsHero)
        {
            Active.Dealt += Math.Min(u.Hp, amount);
            u.LastHurtBy = Active;
            u.HurtBy[Active] = u.HurtBy.GetValueOrDefault(Active) + Math.Min(u.Hp, amount);
        }
        u.Hp = Math.Max(0, u.Hp - amount);
        if (u.Asleep && u.Hp > 0) Wake(u);
        Show(u.X, u.Y, $"-{amount}", Bad);
        if (u.Hp > 0)
        {
            if (u.Wound == before) return;
            string state = u.Wound == Wound.Critical ? "critically hurt" : "wounded";
            Say($"{u.Title} is {state}.");
            Show(u.X, u.Y, state, Plain);
        }
        else if (u.IsHero)
        {
            (u.DownRounds, u.Stable, u.Braced) = (C.DownRounds, false, false);
            u.Charms.Clear();
            Say($"{u.Name} falls!{(game.HoldsTorch(u.Index) ? " The torch rolls across the floor." : "")}");
        }
        else
        {
            EarnedXp += game.XpFor(u.Foe!.Rule);
            EarnedGold += u.Foe.Rule.Gold;      // whoever gets away keeps theirs
            Say($"{u.Title} {(u.Foe.Rule.Painless ? "collapses" : "dies")}.");
        }
    }

    // ---- Spells ----

    public bool CanCast(Unit u, Spell s) => s.Fights && ((u.CanAct && u.Hero!.HasCast(s)) || (u.Darts > 0 && u.Throwing == s));

    public bool ValidTarget(Unit u, Spell s, int x, int y)
    {
        if (s.Range == 0) return (x, y) == (u.X, u.Y) && (s.Kind != "heal" || Heroes.Any(h => HealTarget(h.X, h.Y) == h));
        int far = Distance(u.X, u.Y, x, y);
        if (far > s.Range || far < s.Least && s.Least > 1 || !Sees(u.X, u.Y, x, y)) return false;
        var there = StandingAt(x, y);
        return s.Kind switch
        {
            "blink" => there == null && this[x, y] == Tile.Floor,
            "ice" => CanFreeze(x, y),
            "swap" => there != null,
            "heal" => HealTarget(x, y) != null,
            "wind" => there is { IsHero: true } && there != u,
            "ward" or "thorns" or "hold" => there is { IsHero: true },
            _ when s.Area > 0 => this[x, y] is Tile.Floor or Tile.Exit && Caught(s, x, y).Any(c => !c.IsHero),
            "sleep" when there is { Asleep: true } or { Woken: true } => false,
            _ => there is { IsHero: false } && !Immune(s, there)
        };
    }

    /// <summary>Everyone an area spell reaches from a spot. Dread only troubles enemies with a mind to be afraid, and protection only helps friends.</summary>
    public List<Unit> Caught(Spell s, int x, int y) =>
        Units.Where(c => c.Standing && Covers(s, x, y, c.X, c.Y) && Sees(x, y, c.X, c.Y) && (s.Harms || c.IsHero != s.Hexes)
            && !Immune(s, c)).ToList();

    /// <summary>Whether an area spell aimed at one tile reaches another, walls aside. Square ones go a tile further on the sides away from the caster, so they fill a whole square of the map.</summary>
    public bool Covers(Spell s, int x, int y, int tx, int ty)
    {
        bool Within(int from, int aim, int to) => (to - aim) * (aim >= from ? 1 : -1) is var far && far >= -s.Area && far <= s.Area + (s.Square ? 1 : 0);
        return Within(Active.X, x, tx) && Within(Active.Y, y, ty);
    }

    public static bool Immune(Spell s, Unit u) => s.Mental && u.Foe is { Rule.Mindless: true };

    /// <summary>The chance, in percent, that a hex works fully. Otherwise it is resisted, and does much less.</summary>
    public static int HexChance(Unit u, Spell s, Unit to) =>
        Math.Clamp(C.HexBase + C.HexPerPoint * (u.Hero!.Attribute(s.Attribute) - to.Resistance(s)) + C.HexPerRank * (u.Hero.Skill(s.Skill) - s.Level), 5, 95);

    bool CanFreeze(int x, int y) => this[x, y] == Tile.Floor && !Units.Any(u => (u.Standing || u.Down) && (u.X, u.Y) == (x, y));

    /// <summary>The tiles an ice wall fills: a line across the caster's view, as far as it is free.</summary>
    public List<(int X, int Y)> IceTiles(Unit u, Spell s, int x, int y)
    {
        var line = new List<(int X, int Y)>();
        if (!CanFreeze(x, y)) return line;
        line.Add((x, y));
        bool across = Math.Abs(y - u.Y) >= Math.Abs(x - u.X);
        foreach (int way in new[] { -1, 1 })
            for (int i = 1; i <= s.Count / 2 && (across ? (x + i * way, y) : (x, y + i * way)) is var (tx, ty) && CanFreeze(tx, ty); i++) line.Add((tx, ty));
        return line;
    }

    Unit? HealTarget(int x, int y) => Units.Find(h => h.IsHero && h.X == x && h.Y == y && (h.Standing ? h.Hp < h.MaxHp : h.Down && StandingAt(x, y) == null));

    public static int HealAmount(Character caster, Spell s) => s.Power + caster.Attribute(s.Attribute) - 4;

    public Odds SpellOdds(Unit u, Spell s, Unit to)
    {
        int bonus = (u.Hero!.Attribute(s.Attribute) - 4) / 2, power = s.Power + bonus;
        if (s.Kind == "darts") return new Odds(100, 0, s.Power, s.Power + Math.Max(0, bonus / 2));     // each
        return Chances(u, to, u.Hero.Attribute(s.Attribute), u.Hero.Skill(s.Skill), true, Math.Max(1, power - 1), power + 1, steady: s.Steady);
    }

    /// <param name="with">Who changes places with the target, for the spell that does that.</param>
    public bool Cast(Spell s, int x, int y, Unit? with = null)
    {
        var u = Active;
        if (Outcome != Outcome.None || !u.IsHero || !CanCast(u, s) || !ValidTarget(u, s, x, y)) return false;
        if (s.Kind == "swap" && (with == null || with == StandingAt(x, y) || !ValidTarget(u, s, with.X, with.Y))) return false;
        bool another = u.Darts > 0;        // the rest of a spell already cast
        u.Acted = true;
        if (!another) u.Hero!.UseCast(s);
        int fail = another ? 0 : SpellFailure(u), spoiled = another ? 0 : SpellSpoiled(u, s);
        if (fail + spoiled > 0 && random.Next(100) is var luck && luck < fail + spoiled)
        {
            bool armor = luck < fail;
            if (!armor) u.Hero!.UseCast(s, -1);
            Say(armor ? $"{u.Name}'s {s.Name} fizzles, spoiled by unfamiliar armor." : $"With an enemy so close, {u.Name} can't finish {s.Name}.{(s.Free ? "" : " The cast isn't used up.")}");
            Show(u.X, u.Y, armor ? "fizzle" : "interrupted", Magic);
            return true;
        }
        var to = StandingAt(x, y);
        switch (s.Kind)
        {
            case "damage" when s.Area > 0:
                Say($"{u.Name}'s {s.Name} fills the air with flame!");
                foreach (var each in Caught(s, x, y)) Strike(u, s, each, u, true);
                break;
            case "damage":
                Strike(u, s, to!, u);
                if (s.Also != "jump") break;
                var next = Foes.Where(f => f != to && f.Standing && Distance(f, to!) <= C.JumpRange && Sees(to!.X, to.Y, f.X, f.Y)).MinBy(f => Distance(f, to!));
                if (next != null) Strike(u, s, next, to!);
                break;
            case "darts":
                u.Darts = (another ? u.Darts : s.Count) - 1;
                u.Throwing = s;
                var dart = SpellOdds(u, s, to!);
                int hurt = random.Next(dart.Low, dart.High + 1);
                Show(x, y, "", Magic, u.X, u.Y);
                Say($"{u.Name}'s star dart strikes {to!.Name} for {hurt}.");
                Hurt(to, hurt);
                break;
            case "heal":
                foreach (var h in s.Area > 0 ? Heroes.Where(h => HealTarget(h.X, h.Y) == h).ToList() : [HealTarget(x, y)!]) Heal(u, s, h);
                break;
            case "blink": (u.X, u.Y) = (x, y); Say($"{u.Name} vanishes and reappears."); Show(x, y, "blink", Magic); break;
            case "swap":
                (to!.X, to.Y, with!.X, with.Y) = (with.X, with.Y, to.X, to.Y);
                Say($"{to.Title} and {with.Name} change places.");
                Show(to.X, to.Y, "swapped", Magic); Show(with.X, with.Y, "swapped", Magic);
                break;
            case "ice":
                foreach (var at in IceTiles(u, s, x, y)) ice[at] = (C.SpellRounds, Units.IndexOf(u));
                Say($"{u.Name} raises a wall of ice.");
                break;
            case "wind": again = to; Say($"{to!.Name} gets a second wind, and will act right after {u.Name}."); Show(x, y, "again!", Magic); break;
            case "light":
                u.Hero!.Lantern = s.Power;
                Say($"A lantern of pale light rises beside {u.Name}.");
                Show(x, y, "light", Magic);
                break;
            default:
                foreach (var who in s.Area > 0 ? Caught(s, x, y) : [to!])
                    if (s.Hexes && random.Next(100) >= HexChance(u, s, who)) Resist(s, who); else Enchant(u, s, who);
                break;
        }
        CheckOver();
        return true;
    }

    /// <summary>One strike of a damaging spell. Someone caught in a blast takes at least half.</summary>
    void Strike(Unit u, Spell s, Unit to, Unit from, bool blast = false)
    {
        var odds = SpellOdds(u, s, to);
        Show(to.X, to.Y, "", s.Also == "" ? Color.Orange : Magic, from.X, from.Y);
        int roll = random.Next(100);
        if (roll >= odds.Solid + odds.Glance && !blast) { Missed(u, to); return; }
        bool barely = roll >= odds.Solid;
        int amount = random.Next(odds.Low, odds.High + 1);
        if (barely) amount = (amount + 1) / 2;
        Say($"{u.Name}'s {s.Name} {(barely ? "barely " : "")}{s.Verb} {to.Name} for {amount}.");
        Hurt(to, amount);
        if (s.Also == "slow" && to.Standing) Put(u, to, Charm.Slow, "slowed");
    }

    void Heal(Unit u, Spell s, Unit to)
    {
        int healed = Math.Min(HealAmount(u.Hero!, s), to.MaxHp - to.Hp);
        bool wasDown = to.Down;
        to.Hp += healed;
        to.Stable = false;
        Say(wasDown ? $"{u.Name} gets {to.Name} back up with {to.Hp} health." : $"{u.Name} mends {to.Name} for {healed}.");
        Show(to.X, to.Y, $"+{healed}", Good);
    }

    void Put(Unit u, Unit to, Charm charm, string shown)
    {
        to.Enchant(charm, charm switch { Charm.Dread => C.DreadRounds, Charm.Sleep => C.SleepRounds, _ => C.SpellRounds }, charm < Charm.Slow ? Units.IndexOf(u) : -1);
        Show(to.X, to.Y, shown, Magic);
    }

    /// <summary>A resisted hex still does something, like a glancing blow: it is brief, and sleep and dread only slow.</summary>
    void Resist(Spell s, Unit to)
    {
        var charm = s.Mental ? Charm.Slow : s.Charm!.Value;
        to.Enchant(charm, Math.Max(to.Has(charm), C.ResistedRounds));
        Say($"{to.Title} resists {s.Name}, and is only {charm switch { Charm.Slow => "slowed", Charm.Blind => "blinded", _ => "weakened" }} for a moment.");
        Show(to.X, to.Y, "resists", Plain);
    }

    void Enchant(Unit u, Spell s, Unit to)
    {
        var (shown, said) = s.Charm switch
        {
            Charm.Ward => ("warded", $"A ward shimmers around {to.Name}."),
            Charm.Thorns => ("thorns", $"Thorns of light bristle around {to.Name}."),
            Charm.Hold => ("holds", $"{to.Name} holds the line. Nothing beside them gets past."),
            Charm.Slow => ("slowed", $"{to.Title} slows to a crawl."),
            Charm.Blind => ("blinded", $"{to.Title} can't see a thing."),
            Charm.Weaken => ("weakened", $"{to.Title} goes weak at the knees."),
            Charm.Dread => ("afraid", $"{to.Title} is seized with dread."),
            _ => ("asleep", $"{to.Title} falls fast asleep.")
        };
        if (s.Kind == "thorns") to.ThornDamage = s.Power + (u.Hero!.Attribute(s.Attribute) - 4) / 2;
        if (s.Kind == "sleep") to.Braced = false;
        Put(u, to, s.Charm!.Value, shown);
        Say(said);
        if (s.Mental && to.Raised)
        {
            to.Raised = false;
            Say("The great club sinks to the floor.");
        }
    }

    // ---- Monsters ----

    /// <summary>The one a monster is set on, whoever else is closer. Most only choose among those in reach.</summary>
    Unit? Prey(Unit u) => u.Foe!.Rule.Attacks switch
    {
        "least armored" => Heroes.Where(h => h.Standing).MinBy(h => (Blocks(h), h.Hp)),
        "most wounded" => Heroes.Where(h => h.Standing && h.Hp < h.MaxHp).MinBy(h => (h.Hp / (double)h.MaxHp, h.Hp)),
        "last to hurt it" => u.LastHurtBy is { Standing: true } last ? last : null,
        "hurt it most" => u.HurtBy.Where(h => h.Key.Standing).OrderByDescending(h => h.Value).Select(h => h.Key).FirstOrDefault(),
        _ => null
    };

    /// <summary>Who a monster attacks among those in reach. Only the cunning work out whom they would hurt the most.</summary>
    Unit Choose(Unit u, List<Unit> targets)
    {
        if (u.Foe!.Rule.Attacks == "weakest") return targets.MaxBy(h => { var o = AttackOdds(u, h); return o.Damage * (o.Solid + o.Glance / 2.0) / h.Hp + random.NextDouble() * 4; })!;
        int near = targets.Min(h => Distance(u, h));
        var closest = targets.Where(h => Distance(u, h) == near).ToList();
        return closest[random.Next(closest.Count)];
    }

    /// <summary>An attack or, once in a fight when it is hurt, giving up the last one of a turn to make ready for a terrible blow.</summary>
    void Strike(Unit u, Unit to)
    {
        if (u.Foe!.Rule.Smash == 0 || u.Smashed || u.StrikesLeft > 1 || u.Wound == Wound.Healthy) { Attack(to); return; }
        u.Raised = u.Smashed = true;
        Say($"{u.Title} raises its club high. Stop it, or get out of its way!");
        Show(u.X, u.Y, "raises club", Bad);
        EndTurn();
    }

    /// <summary>Does one thing for the active monster: a step, an attack, or ending its turn.</summary>
    public void MonsterStep()
    {
        var u = Active;
        var rule = u.Foe!.Rule;
        var heroes = Heroes.Where(h => h.Standing).ToList();
        if (Outcome != Outcome.None || heroes.Count == 0) { CheckOver(); return; }
        if (!u.Standing) { EndTurn(); return; }        // killed by striking at thorns

        bool RunAway()
        {
            int Safety(int x, int y) => (this[x, y] == Tile.Exit ? 100 : 0) + heroes.Min(h => Distance(x, y, h.X, h.Y));
            var refuge = Reach(u, u.StepsLeft, false).MaxBy(r => Safety(r.Key.X, r.Key.Y) * 100 - r.Value.Steps);
            return u.CanMove && Safety(refuge.Key.X, refuge.Key.Y) > Safety(u.X, u.Y) && WalkToward(u, refuge.Key, "turns and runs");
        }

        // Dread drives anyone away, and the cornered can only cower.
        if (u.Has(Charm.Dread) > 0)
        {
            if (RunAway()) return;
            if (!u.Moved) Say($"{u.Title} cowers in fear.");
            EndTurn();
            return;
        }

        // Cowards run when badly hurt, for as long as there is somewhere to run.
        if (rule.Coward && u.Wound == Wound.Critical && u.CanMove)
        {
            if (RunAway()) return;
            if (u.Moved) { EndTurn(); return; }
        }

        // Some are set on one of the party, and slip past the others if they can get there.
        if (u.CanAct && Prey(u) is { } prey)
        {
            if (CanAttack(u, prey)) { Strike(u, prey); return; }
            var spots = Reach(u, u.StepsLeft, false).Where(r => this[r.Key.X, r.Key.Y] == Tile.Floor && Distance(r.Key.X, r.Key.Y, prey.X, prey.Y) <= rule.Range
                && Sees(r.Key.X, r.Key.Y, prey.X, prey.Y)).OrderBy(r => r.Value.Steps).ToList();
            if (spots.Count > 0 && u.CanMove && u.Wound != Wound.Critical) { WalkToward(u, spots[0].Key, $"{(rule.Steps > 5 ? "scurries toward" : "goes for")} {prey.Name}"); return; }
        }

        var targets = u.CanAct ? heroes.Where(h => CanAttack(u, h)).ToList() : [];
        if (targets.Count > 0)
        {
            // Archers get clear before shooting, if they can.
            if (rule.Range > 1 && u.CanMove && u.Wound != Wound.Critical && heroes.Any(h => Distance(u, h) <= 1))
            {
                var away = Reach(u, u.StepsLeft, false).Where(r => this[r.Key.X, r.Key.Y] == Tile.Floor && heroes.All(h => Distance(r.Key.X, r.Key.Y, h.X, h.Y) > 1)
                    && heroes.Any(h => Sees(r.Key.X, r.Key.Y, h.X, h.Y))).OrderBy(r => r.Value.Steps).ToList();
                if (away.Count > 0) { WalkToward(u, away[0].Key, "backs away"); return; }
            }
            Strike(u, Choose(u, targets));
            return;
        }

        if (u.CanAct && u.CanMove)
        {
            int range = rule.Range;
            var ways = Reach(u, 99, false).Where(r => this[r.Key.X, r.Key.Y] == Tile.Floor).ToList();
            var spots = ways.Where(r => heroes.Any(h => Distance(r.Key.X, r.Key.Y, h.X, h.Y) <= range && Sees(r.Key.X, r.Key.Y, h.X, h.Y)))
                .OrderBy(r => range > 1 && heroes.Any(h => Beside(h, r.Key.X, r.Key.Y))).ThenBy(r => r.Value.Steps).ToList();
            var goal = spots.Count > 0 ? spots[0].Key : ways.MinBy(r => heroes.Min(h => Distance(r.Key.X, r.Key.Y, h.X, h.Y)) * 100 + r.Value.Steps).Key;
            if (goal != (u.X, u.Y) && WalkToward(u, goal, range > 1 ? "looks for a clear shot" : "moves in")) return;
        }
        if (u.Raised)
        {
            u.Raised = false;
            Say($"{u.Title} can't reach anyone, and its club comes down on bare stone.");
        }
        else if (!u.Moved && !u.Acted && u.StrikesLeft == u.Foe.Rule.Strikes) Say($"{u.Title} waits.");
        EndTurn();
    }

    /// <summary>Takes the first step of the way to a tile, if there are steps enough. Says what they are up to as they set off, but not again on every step.</summary>
    bool WalkToward(Unit u, (int X, int Y) goal, string what)
    {
        var ways = Reach(u, 99, false);
        while (ways[goal].From != (u.X, u.Y)) goal = ways[goal].From;
        if (ways[goal].Steps > u.StepsLeft) return false;
        if (!u.Moved) Say($"{u.Title} {what}.");
        u.StepsLeft -= ways[goal].Steps;
        Place(u, goal.X, goal.Y);
        return true;
    }
}
