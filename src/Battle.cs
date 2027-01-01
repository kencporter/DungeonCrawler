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
    public int Index, X, Y, StepsLeft, Warded, WardedOn, Slowed, DownRounds;
    public int Darts;           // already paid for, and still to be thrown this turn
    public double Initiative;
    public bool Moved, Acted, Braced, Stable, Gone, Surprised;

    static CombatRules C => Rules.Current.Combat;
    public bool IsHero => Hero != null;
    public string Name => Hero?.Name ?? (Number > 0 ? $"{Foe!.Kind} {Number}" : "the " + Foe!.Kind);
    public string Title => char.ToUpper(Name[0]) + Name[1..];
    public int Hp { get => Hero?.Hp ?? Foe!.Hp; set { if (Hero != null) Hero.Hp = value; else Foe!.Hp = value; } }
    public int MaxHp => Hero?.MaxHp ?? Foe!.Rule.Hp;
    public int Agility => Hero?.Attribute("Agility") ?? Foe!.Rule.Agility;
    public int Dodge => Hero?.Dodge ?? Foe!.Rule.Guard;
    public int Dealt;           // damage done so far, to compare characters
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

    public readonly Pack Pack;
    public readonly List<Unit> Units = [];      // in turn order
    public readonly List<Effect> Effects = [];
    public int Round = 1, EarnedXp, EarnedGold;
    public Outcome Outcome;
    public (int X, int Y) FledTo = (-1, -1);

    static CombatRules C => Rules.Current.Combat;
    public Tile this[int x, int y] => x < 0 || y < 0 || x >= Size || y >= Size ? Tile.Void : tiles[x, y];
    public Unit Active => Units[turn];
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
        var bearer = Units.Find(u => u.IsHero && u.Index == game.Bearer && !u.Gone);
        if (game.TorchLit && bearer != null && Sees(bearer.X, bearer.Y, x, y))
            light += game.CarriedLight(Math.Sqrt((x - bearer.X) * (x - bearer.X) + (y - bearer.Y) * (y - bearer.Y)) / 4.5);
        return light;
    }

    /// <summary>Whether nothing solid lies between two tiles.</summary>
    public bool Sees(int x, int y, int tx, int ty)
    {
        int n = Distance(x, y, tx, ty) * 2;
        for (int i = 1; i < n; i++)
        {
            int px = (int)Math.Floor(x + (tx - x) * (double)i / n + 0.5), py = (int)Math.Floor(y + (ty - y) * (double)i / n + 0.5);
            if ((px, py) != (tx, ty) && (px, py) != (x, y) && this[px, py] is Tile.Wall or Tile.Void) return false;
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
    public int Crowd(Unit u) => Units.Count(o => o.Standing && !o.Surprised && o.IsHero != u.IsHero && Beside(o, u.X, u.Y));

    /// <summary>The steps it takes to move to the next tile: more for each enemy left behind.</summary>
    public int StepCost(Unit u, int x, int y, int tx, int ty) =>
        1 + C.LeaveSteps * Units.Count(o => o.Standing && !o.Surprised && o.IsHero != u.IsHero && Beside(o, x, y) && !Beside(o, tx, ty));

    // ---- Turns ----

    void Say(string text) => game.Say(text, Active.IsHero ? Tone.Party : Tone.Foe);

    void Show(int x, int y, string text, Color color, int fromX = -1, int fromY = -1) => Effects.Add(new Effect(x, y, text, color, fromX, fromY));

    public void NextTurn()
    {
        while (!CheckOver())
        {
            if (++turn >= Units.Count)
            {
                turn = 0;
                game.Say($"Round {++Round}", Tone.Heading);
                foreach (var each in Units) each.Surprised = false;
            }
            // Wards wear down as the turn order comes back to whoever cast them, so everyone gets the same protection.
            foreach (var each in Units) if (each.Warded > 0 && each.WardedOn == turn) each.Warded--;
            var u = Active;
            if (u.Down && !u.Stable && --u.DownRounds <= 0)
            {
                u.Hero!.Dead = true;
                Say($"{u.Name} has died.");
                Show(u.X, u.Y, "dead", Bad);
            }
            if (!u.Standing || u.Surprised) continue;
            u.Braced = u.Moved = u.Acted = false;
            u.Darts = 0;
            u.StepsLeft = u.MaxSteps;
            return;
        }
    }

    /// <summary>Ends the active unit's turn. Hexes on them wear down.</summary>
    public void EndTurn()
    {
        if (Outcome != Outcome.None) return;
        if (Active.Slowed > 0) Active.Slowed--;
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

    /// <summary>Gives up moving to be harder to hit until the next turn.</summary>
    public bool Brace()
    {
        if (Active.Moved || !Active.CanMove) return false;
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

    /// <summary>The furthest a hero can attack: with the weapon in hand, a sling, or a spell they have the magic for.</summary>
    public int AttackRange(Unit u) => Math.Max(Math.Max(Weapon(u).Range, Sidearm(u)?.Range ?? 1),
        u.Hero!.Spells.Where(s => s.Harms && u.Hero.Magic >= s.Cost).Select(s => s.Range).DefaultIfEmpty(1).Max());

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
                if (tiles[x, y] is Tile.Floor or Tile.Exit && from.Any(p => Distance(p.X, p.Y, x, y) is var far && far >= least && far <= range && Sees(p.X, p.Y, x, y))) found.Add((x, y));
        return found;
    }

    /// <summary>What an attack is worth before dice: half damage for glancing blows, then resistances, then armor.</summary>
    int Damage(Unit to, Item weapon, int raw, bool glancing)
    {
        double amount = raw;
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
            w.Range > 1, Damage(to, w, Math.Max(1, w.Low + bonus), false), Damage(to, w, Math.Max(1, w.High + bonus), false),
            from.IsHero ? from.Hero!.HandlingHit(w, game.HoldsTorch(from.Index)) : 0);
    }

    public bool Attack(Unit to)
    {
        var u = Active;
        if (Outcome != Outcome.None || !u.CanAct || !CanAttack(u, to)) return false;
        var w = Weapon(u, to);
        var odds = AttackOdds(u, to);
        u.Acted = true;
        Effects.Add(new Effect(to.X, to.Y, "", Plain, u.X, u.Y, w.Range <= 1));
        int roll = random.Next(100);
        if (roll >= odds.Solid + odds.Glance) { Missed(u, to); return true; }
        bool glancing = roll >= odds.Solid;
        int amount = Damage(to, w, Math.Max(1, random.Next(w.Low, w.High + 1) + Bonus(u, w)), glancing);
        Say($"{u.Title} {(glancing ? "grazes" : "hits")} {to.Name} for {amount}.");
        Hurt(to, amount);
        CheckOver();
        return true;
    }

    void Missed(Unit u, Unit to) { Say($"{u.Title} misses {to.Name}."); Show(to.X, to.Y, "miss", Plain); }

    void Hurt(Unit u, int amount)
    {
        var before = u.Wound;
        Active.Dealt += Math.Min(u.Hp, amount);
        u.Hp = Math.Max(0, u.Hp - amount);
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
            (u.DownRounds, u.Stable, u.Braced, u.Warded, u.Slowed) = (C.DownRounds, false, false, 0, 0);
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

    public bool CanCast(Unit u, Spell s) => (u.CanAct && u.Hero!.Magic >= s.Cost) || (s.Kind == "darts" && u.Darts > 0);

    public bool ValidTarget(Unit u, Spell s, int x, int y)
    {
        int far = Distance(u.X, u.Y, x, y);
        if (far > s.Range || far < s.Least && s.Least > 1 || !Sees(u.X, u.Y, x, y)) return false;
        var there = StandingAt(x, y);
        return s.Kind switch
        {
            "blink" => there == null && this[x, y] == Tile.Floor,
            "heal" => HealTarget(x, y) != null,
            "ward" => there is { IsHero: true },
            _ => there is { IsHero: false }
        };
    }

    Unit? HealTarget(int x, int y) => Units.Find(h => h.IsHero && h.X == x && h.Y == y && (h.Standing ? h.Hp < h.MaxHp : h.Down && StandingAt(x, y) == null));

    public static int HealAmount(Character caster, Spell s) => s.Power + caster.Attribute(s.Attribute) - 4;

    public Odds SpellOdds(Unit u, Spell s, Unit to)
    {
        int bonus = (u.Hero!.Attribute(s.Attribute) - 4) / 2, power = s.Power + bonus;
        if (s.Kind == "darts") return new Odds(100, 0, s.Power, s.Power + Math.Max(0, bonus / 2));     // each
        return Chances(u, to, u.Hero.Attribute(s.Attribute), u.Hero.Skill(s.Skill), true, Math.Max(1, power - 1), power + 1, steady: s.Steady);
    }

    public bool Cast(Spell s, int x, int y)
    {
        var u = Active;
        if (Outcome != Outcome.None || !u.IsHero || !CanCast(u, s) || !ValidTarget(u, s, x, y)) return false;
        bool another = s.Kind == "darts" && u.Darts > 0;        // the rest of a spell already cast
        u.Acted = true;
        if (!another) u.Hero!.Magic -= s.Cost;
        int fail = another ? 0 : SpellFailure(u), spoiled = another ? 0 : SpellSpoiled(u, s);
        if (fail + spoiled > 0 && random.Next(100) is var luck && luck < fail + spoiled)
        {
            bool armor = luck < fail;
            if (!armor) u.Hero!.Magic += s.Cost;
            Say(armor ? $"{u.Name}'s {s.Name} fizzles, spoiled by unfamiliar armor." : $"With an enemy so close, {u.Name} can't finish {s.Name}. The magic isn't spent.");
            Show(u.X, u.Y, armor ? "fizzle" : "interrupted", Magic);
            return true;
        }
        var to = StandingAt(x, y);
        switch (s.Kind)
        {
            case "damage":
                var odds = SpellOdds(u, s, to!);
                Show(x, y, "", Color.Orange, u.X, u.Y);
                int roll = random.Next(100);
                if (roll >= odds.Solid + odds.Glance) { Missed(u, to!); break; }
                int amount = random.Next(odds.Low, odds.High + 1);
                if (roll >= odds.Solid) amount = (amount + 1) / 2;
                Say($"{u.Name}'s {s.Name} {(roll >= odds.Solid ? "singes" : "burns")} {to!.Name} for {amount}.");
                Hurt(to, amount);
                break;
            case "darts":
                u.Darts = (another ? u.Darts : s.Count) - 1;
                var each = SpellOdds(u, s, to!);
                int hurt = random.Next(each.Low, each.High + 1);
                Show(x, y, "", Magic, u.X, u.Y);
                Say($"{u.Name}'s star dart strikes {to!.Name} for {hurt}.");
                Hurt(to, hurt);
                break;
            case "heal":
                to = HealTarget(x, y)!;
                int healed = Math.Min(HealAmount(u.Hero!, s), to.MaxHp - to.Hp);
                bool wasDown = to.Down;
                to.Hp += healed;
                to.Stable = false;
                Say(wasDown ? $"{u.Name} gets {to.Name} back up with {to.Hp} health." : $"{u.Name} mends {to.Name} for {healed}.");
                Show(x, y, $"+{healed}", Good);
                break;
            case "ward": (to!.Warded, to.WardedOn) = (C.SpellRounds, turn); Say($"A ward shimmers around {to.Name}."); Show(x, y, "warded", Magic); break;
            case "slow": to!.Slowed = C.SpellRounds; Say($"{to.Title} slows to a crawl."); Show(x, y, "slowed", Magic); break;
            case "blink": (u.X, u.Y) = (x, y); Say($"{u.Name} vanishes and reappears."); Show(x, y, "blink", Magic); break;
        }
        CheckOver();
        return true;
    }

    // ---- Monsters ----

    /// <summary>Does one thing for the active monster: a step, an attack, or ending its turn.</summary>
    public void MonsterStep()
    {
        var u = Active;
        var rule = u.Foe!.Rule;
        var heroes = Heroes.Where(h => h.Standing).ToList();
        if (Outcome != Outcome.None || heroes.Count == 0) { CheckOver(); return; }

        // Cowards run when badly hurt, for as long as there is somewhere to run.
        if (rule.Coward && u.Wound == Wound.Critical && u.CanMove)
        {
            int Safety(int x, int y) => (this[x, y] == Tile.Exit ? 100 : 0) + heroes.Min(h => Distance(x, y, h.X, h.Y));
            var refuge = Reach(u, u.StepsLeft, false).MaxBy(r => Safety(r.Key.X, r.Key.Y) * 100 - r.Value.Steps);
            if (Safety(refuge.Key.X, refuge.Key.Y) > Safety(u.X, u.Y)) { WalkToward(u, refuge.Key, "turns and runs"); return; }
            if (u.Moved) { EndTurn(); return; }
        }

        // Stalkers slip past the front line to whoever has the least armor.
        if (rule.Stalks && u.CanAct && heroes.MinBy(h => (Blocks(h), h.Hp)) is { } prey)
        {
            if (CanAttack(u, prey)) { Attack(prey); return; }
            var spots = Reach(u, u.StepsLeft, false).Where(r => this[r.Key.X, r.Key.Y] == Tile.Floor && Distance(r.Key.X, r.Key.Y, prey.X, prey.Y) <= rule.Range
                && Sees(r.Key.X, r.Key.Y, prey.X, prey.Y)).OrderBy(r => r.Value.Steps).ToList();
            if (spots.Count > 0 && u.CanMove && u.Wound != Wound.Critical) { WalkToward(u, spots[0].Key, $"scurries toward {prey.Name}"); return; }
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
            Attack(targets.MaxBy(h => { var o = AttackOdds(u, h); return o.Damage * (o.Solid + o.Glance / 2.0) / h.Hp + random.NextDouble() * 4; })!);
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
        if (!u.Moved && !u.Acted) Say($"{u.Title} waits.");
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
