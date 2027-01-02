namespace DungeonCrawler;

/// <summary>Whose turn a message comes from, which decides its color.</summary>
enum Tone { Plain, Party, Foe, Heading }
readonly record struct LogLine(string Text, Tone Tone);

/// <summary>The rules: where the party is, what each turn does, and what they have seen. No drawing here.</summary>
sealed class Game
{
    public const double CarriedRadius = 4.2, FieldOfView = 80 * Math.PI / 180;

    public readonly List<Level> Levels;
    public int Depth, X, Y, Turns, Torches = Rules.Current.Torches, TorchLeft = Rules.Current.TorchSteps, Bearer;
    public int Xp;
    public int Gold;
    public Battle? Battle;
    public Random Random = new();
    public bool TorchLit = true;
    public bool InTown { get; private set; }
    public bool Hidden { get; private set; }
    public Dir Facing;
    public readonly List<Character> Party;
    public readonly List<LogLine> Log = [];
    public int Said;            // how many messages there have ever been

    public Level Level => Levels[Depth];
    public Cell Here => Level[X, Y];
    public Edge Ahead => Here.Sides[(int)Facing];
    public Character TorchBearer => Party[Bearer];
    public bool HoldsTorch(int member) => TorchLit && member == Bearer;

    public Game(string folder, List<Character> party, SaveGame? save = null) : this(LoadLevels(folder), party, save) { }

    static List<Level> LoadLevels(string folder)
    {
        var levels = LevelFiles(folder).Select(Level.Load).ToList();
        return levels.Count > 0 && levels[0].StartX >= 0 ? levels : throw new InvalidDataException("level1.txt needs a 'start' line");
    }

    /// <summary>The level files in a folder, in order.</summary>
    public static List<string> LevelFiles(string folder) =>
        Directory.GetFiles(folder, "level*.txt").Where(f => Path.GetFileNameWithoutExtension(f).Any(char.IsDigit))
            .OrderBy(f => int.Parse(string.Concat(Path.GetFileName(f).Where(char.IsDigit)))).ToList();

    public Game(List<Level> levels, List<Character> party, SaveGame? save = null)
    {
        Party = party;
        if (party.Select(c => c.Look).Distinct().Count() < party.Count || party.Any(c => c.Look < 0)) for (int i = 0; i < party.Count; i++) party[i].Look = i;
        Bearer = DungeonCrawler.Party.BestBearer(party);
        Levels = levels;
        (X, Y, Facing) = (Math.Max(0, Level.StartX), Level.StartY, Level.StartFacing);
        if (save != null) Resume(save);
        else Say($"You descend into {Level.Name}. {TorchBearer.Name} holds the torch high.");
        Look();
    }

    /// <summary>A new party, which gathers in town before its first trip.</summary>
    public static Game Begin(string folder, List<Character> party)
    {
        var g = new Game(folder, party) { InTown = true, Gold = Rules.Current.StartGold };
        g.Log.Clear();
        g.Say("Your party gathers in town. The way down to the dungeon is lit and waiting.");
        return g;
    }

    /// <summary>A game that begins somewhere in particular, for trying out levels.</summary>
    public static Game At(List<Level> levels, List<Character> party, int depth, (int X, int Y)? at)
    {
        var level = levels[depth];
        var (x, y, facing) = (Math.Max(0, level.StartX), Math.Max(0, level.StartY), level.StartFacing);
        if (level.StartX < 0)
            for (int j = 0; j < level.Height; j++) for (int i = 0; i < level.Width; i++) if (level[i, j].Stairs < 0) (x, y, facing) = (i, j, level[i, j].StairsSide.Turn(2));
        if (at is { } a) (x, y) = a;
        level.Packs.RemoveAll(p => (p.X, p.Y) == (x, y));
        var g = new Game(levels, party) { Depth = depth, X = x, Y = y, Facing = facing };
        g.Log.Clear();
        g.Say("Test walk. Press Esc to go back to the editor.");
        g.Look();
        return g;
    }

    void Resume(SaveGame s)
    {
        bool unchanged = true;
        for (int i = 0; i < Levels.Count; i++)
            if (i >= s.Levels.Count || !Levels[i].Restore(s.Levels[i])) unchanged &= i != s.Depth;
        (Xp, Gold) = (s.Xp, s.Gold);
        (Turns, Torches, TorchLeft, TorchLit) = (s.Turns, s.Torches, s.TorchLeft, s.TorchLit && s.Torches > 0);
        Bearer = Math.Clamp(s.Bearer, 0, Party.Count - 1);
        (InTown, Hidden) = (s.InTown, s.Hidden);
        if (InTown) Say("Your party is in town, ready when you are.");
        else if (unchanged && s.Depth < Levels.Count && Levels[s.Depth].Contains(s.X, s.Y))
        {
            (Depth, X, Y, Facing) = (s.Depth, s.X, s.Y, s.Facing);
            Say($"Your party gathers itself and presses on. {Level.Name}, turn {Turns}.");
        }
        else Say("The dungeon has shifted since you were last here. You start again from the entrance.");
        if (s.Unordered) Say($"{Party[0].Name} and {Party[1].Name} now walk in front. The arrows on the party's cards change the order.");
    }

    SaveGame? beforeBattle;

    /// <summary>What to save. During a fight that is the moment before it began, so quitting is no way out.</summary>
    public SaveGame Save() => (Battle != null ? beforeBattle : null) ?? Snapshot();

    SaveGame Snapshot() => new()
    {
        Party = Party, Bearer = Bearer, Depth = Depth, X = X, Y = Y, Facing = Facing, Turns = Turns, Xp = Xp, Gold = Gold, InTown = InTown, Hidden = Hidden,
        Torches = Torches, TorchLeft = TorchLeft, TorchLit = TorchLit, Levels = Levels.Select(l => l.Capture()).ToList()
    };

    string lastSaid = "";
    int repeats;

    /// <summary>Adds a message. Repeats are counted on one line, so each one still shows.</summary>
    public void Say(string text, Tone tone = Tone.Plain)
    {
        Said++;
        repeats = text == lastSaid ? repeats + 1 : 1;
        lastSaid = text;
        if (repeats > 1) Log[^1] = new($"{text} (x{repeats})", tone);
        else Log.Add(new(text, tone));
        if (Log.Count > 300) Log.RemoveAt(0);
    }

    public void Turn(int quarterTurns)
    {
        if (Battle != null) return;
        Facing = Facing.Turn(quarterTurns);
        if (Here.MagicDark && quarterTurns != 0) Say(quarterTurns < 0 ? "You turn left." : "You turn right.");
        Look();
    }

    /// <summary>Steps one square. 0 = forward, 1 = right, 2 = back, 3 = left.</summary>
    public void Move(int relative)
    {
        if (Battle != null) return;
        var dir = Facing.Turn(relative);
        var edge = Here.Sides[(int)dir];
        if (Here.Stairs != 0 && Here.StairsSide == dir) { UseStairs(); return; }
        if (edge.Kind == EdgeKind.Door && !edge.IsOpen)
        {
            edge.IsOpen = true;
            Level.UpdateLight();
            Say("The door creaks open.");
            EndTurn();
            return;
        }
        if (!edge.Passable)
        {
            // With nothing to see, the messages have to say exactly what happened.
            Say(!Here.MagicDark ? "A wall blocks your way."
                : $"You bump into a wall {relative switch { 0 => "ahead", 1 => "on your right", 2 => "behind you", _ => "on your left" }}.");
            return;
        }
        if (Level.PackAt(X + Dirs.Dx[(int)dir], Y + Dirs.Dy[(int)dir]) is { } pack) { Turns++; Fight(pack, dir); return; }
        bool wasDark = Here.MagicDark;
        X += Dirs.Dx[(int)dir]; Y += Dirs.Dy[(int)dir];
        if (Here.MagicDark && !wasDark) Say("Unnatural darkness swallows your light. You lose your bearings.");
        if (Here.MagicDark && wasDark) Say(relative switch { 0 => "You step forward.", 1 => "You step to the right.", 2 => "You step back.", _ => "You step to the left." });
        if (!Here.MagicDark && wasDark) Say("You stumble out of the darkness.");
        if (Here.Stairs != 0) Say(Here.Stairs > 0 ? "Stairs lead down. Walk into them to descend." : "Stairs lead up. Walk into them to climb.");
        EndTurn();
    }

    void UseStairs()
    {
        int target = Depth + Here.Stairs, cameFrom = -Here.Stairs;
        if (target < 0) { EnterTown(); return; }
        if (target >= Levels.Count) { Say("The stairs below have collapsed."); return; }
        var next = Levels[target];
        for (int y = 0; y < next.Height; y++)
            for (int x = 0; x < next.Width; x++)
                if (next[x, y].Stairs == cameFrom)
                {
                    (Depth, X, Y, Facing) = (target, x, y, next[x, y].StairsSide.Turn(2));
                    Say($"You arrive in {next.Name}.");
                    EndTurn();
                    return;
                }
        Say("The stairs below have collapsed.");
    }

    /// <summary>Opens or closes a door, or lights or puts out a wall torch, straight ahead.</summary>
    public void Use()
    {
        if (Here.Stairs != 0 && Here.StairsSide == Facing) { UseStairs(); return; }
        if (Here.Torches[(int)Facing] is { } torch)
        {
            if (Here.MagicDark) { Say("No flame will burn here."); return; }
            if (!torch.Lit && !TorchLit) { Say("You need a lit torch to light this one."); return; }
            torch.Lit = !torch.Lit;
            Say(torch.Lit ? "The wall torch flares to life." : "You put out the wall torch.");
        }
        else if (Ahead.Kind == EdgeKind.Door)
        {
            Ahead.IsOpen = !Ahead.IsOpen;
            Say(Ahead.IsOpen ? "The door creaks open." : "You pull the door shut.");
        }
        else { Say("There is nothing to use here."); return; }
        Level.UpdateLight();
        EndTurn();
    }

    public void Search()
    {
        if (Ahead.Kind == EdgeKind.Secret) { Ahead.Kind = EdgeKind.Door; Say("Your fingers find a hidden catch. A secret door!"); }
        else Say("You search the way ahead, but find nothing.");
        EndTurn();
    }

    public void ToggleTorch()
    {
        if (TorchLit) { TorchLit = false; Say($"{TorchBearer.Name} puts out the torch."); }
        else if (Torches == 0) { Say("You have no torches left."); return; }
        else { TorchLit = true; Say($"{TorchBearer.Name} lights a torch{Stowing()}."); }
        EndTurn();
    }

    string Stowing() => TorchBearer.TorchStows() is { } item ? $" and puts away the {item}" : "";

    /// <summary>Moves someone forward (-1) or back (1) in the marching order, changing places with whoever is there. Takes no time.</summary>
    public bool March(int member, int by)
    {
        int to = member + by;
        if (Battle != null || to < 0 || to >= Party.Count) return false;
        (Party[member], Party[to]) = (Party[to], Party[member]);
        if (Bearer == member) Bearer = to; else if (Bearer == to) Bearer = member;
        const int row = DungeonCrawler.Party.FrontRow;
        if (member < row != to < row) Say($"{Party[Math.Min(member, to)].Name} now walks in front, and {Party[Math.Max(member, to)].Name} behind.");
        return true;
    }

    /// <summary>Gives the torch, or the job of carrying it, to another party member.</summary>
    public void PassTorch(int member)
    {
        if (Party[member].Dead) { Say($"{Party[member].Name} is beyond holding anything."); return; }
        if (member == Bearer) { Say($"{TorchBearer.Name} already has the torch."); return; }
        string from = TorchBearer.Name;
        Bearer = member;
        if (!TorchLit) { Say($"{TorchBearer.Name} will carry the next torch."); return; }
        Say($"{from} hands the torch to {TorchBearer.Name}{(TorchBearer.TorchStows() is { } item ? $", who puts away the {item}" : "")}.");
        EndTurn();
    }

    void EndTurn(bool still = false)
    {
        if (InTown) return;     // the dungeon waits
        Turns++;
        if (Hidden && !still) { Hidden = false; Say("You leave your hiding place."); }
        if (TorchLit && --TorchLeft <= 0)
        {
            Torches--;
            TorchLeft = Torches > 0 ? Rules.Current.TorchSteps : 0;
            TorchLit = false;
            Say(Torches > 0 ? "Your torch gutters out. Press T to light another." : "Your last torch gutters out.");
        }
        else if (TorchLit && TorchLeft == 20) Say("Your torch is burning low.");
        foreach (var c in Party.Where(c => c.Lantern > 0))
            if (--c.Lantern == 20) Say($"{c.Name}'s lantern is fading."); else if (c.Lantern == 0) Say($"{c.Name}'s lantern goes out.");
        MovePacks();
        Look();
    }

    public void Wait() { Say(Hidden ? "You keep still." : "You wait, listening."); EndTurn(true); }

    /// <summary>Puts out the torch and keeps still, so that monsters might pass by. It lasts until the party does something else.</summary>
    public void Hide()
    {
        if (Battle != null || InTown) return;
        if (Hidden) { Wait(); return; }
        if (Level.Packs.Any(p => p.Hunting && Math.Sqrt((p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y)) <= 6 && Level.Clear(p.X, p.Y, X, Y)))
        {
            Say("You are being watched. Get out of their sight first.");
            return;
        }
        Say($"{(TorchLit ? $"{TorchBearer.Name} puts out the torch, and you" : LanternBearer != null ? "The lantern dims, and you" : "You")} hide{(LightInCell(X, Y) - CarriedLight(0) > 0.27 ? ", but it is bright here" : " in the dark")}.");
        (Hidden, TorchLit) = (true, false);
        EndTurn(true);
    }

    /// <summary>Whether someone can cast a spell outside battle. Only healing is any use in town.</summary>
    public bool CanCast(int caster, Spell spell) => Battle == null && spell.Explores && !Party[caster].Dead && Party[caster].HasCast(spell) && (!InTown || spell.Kind == "heal");

    /// <summary>Casts a spell outside battle. Healing goes to whoever needs it most.</summary>
    public void Cast(int caster, Spell spell)
    {
        if (!CanCast(caster, spell)) return;
        var c = Party[caster];
        switch (spell.Kind)
        {
            case "heal":
                var hurt = Party.Where(p => !p.Dead && p.Hp < p.MaxHp).OrderBy(p => (double)p.Hp / p.MaxHp).Take(spell.Area > 0 ? Party.Count : 1).ToList();
                if (hurt.Count == 0) { Say("Nobody needs healing."); return; }
                foreach (var who in hurt)
                {
                    int healed = Math.Min(DungeonCrawler.Battle.HealAmount(c, spell), who.MaxHp - who.Hp);
                    who.Hp += healed;
                    Say($"{c.Name} mends {who.Name} for {healed}.");
                }
                break;
            case "reveal":
                if (Here.MagicDark) { Say("The darkness swallows the spell before it can show you anything."); return; }
                for (int y = Y - spell.Power; y <= Y + spell.Power; y++)
                    for (int x = X - spell.Power; x <= X + spell.Power; x++)
                        if (Level.Contains(x, y) && !Level[x, y].MagicDark)
                        {
                            Level[x, y].Seen = true;
                            foreach (var side in Level[x, y].Sides) side.Known = true;
                        }
                Say($"{c.Name} closes their eyes, and the halls around you draw themselves on the map.");
                break;
            case "light":
                c.Lantern = spell.Power;
                Say($"A lantern of pale light rises beside {c.Name}.{(TorchLit ? " You could save the torch now (T)." : "")}");
                break;
        }
        c.UseCast(spell);
        EndTurn();
    }

    public Character? LanternBearer => Party.Where(c => c.Lantern > 0 && !c.Dead).MaxBy(c => c.Lantern);
    /// <summary>Whether the party brings its own light. A conjured lantern dims while they hide.</summary>
    public bool CarriesLight => TorchLit || (!Hidden && LanternBearer != null);

    // ---- Town ----

    void EnterTown()
    {
        (InTown, Hidden) = (true, false);
        Say("You climb out into the evening air. The town's lights are a welcome sight.");
    }

    /// <summary>Heals the living and restocks torches. Free, until there is gold to charge.</summary>
    public void Rest()
    {
        foreach (var c in Party.Where(c => !c.Dead)) c.Recover();
        Torches = Math.Max(Torches, Rules.Current.Torches);
        if (TorchLeft == 0) TorchLeft = Rules.Current.TorchSteps;
        Say("A hot meal and a soft bed. The party is rested, with fresh torches packed.");
    }

    /// <summary>Brings back the dead, barely. Free, until there is gold to charge.</summary>
    public void Revive()
    {
        var dead = Party.Where(c => c.Dead).ToList();
        if (dead.Count == 0) { Say("Nobody needs reviving."); return; }
        foreach (var c in dead) { (c.Dead, c.Hp) = (false, 1); c.Exhaust(); }
        Say($"The temple bell rings. {string.Join(" and ", dead.Select(c => c.Name))} {(dead.Count == 1 ? "draws" : "draw")} breath again, but {(dead.Count == 1 ? "needs" : "need")} rest.");
    }

    /// <summary>Buys an item for one character, who readies it if it beats what they use now.</summary>
    public void Buy(int member, Item item)
    {
        var c = Party[member];
        if (!InTown || item.Price <= 0 || Gold < item.Price || c.Pack.Contains(item.Name)) return;
        Gold -= item.Price;
        c.Pack.Add(item.Name);
        var now = Rules.Current.Item(item.Kind switch { "weapon" => c.Weapon, "shield" => c.Shield, _ => c.Armor });
        bool better = c.Shortfall(item) == 0 && (now == null || c.Shortfall(now) > 0 || item.Average + item.Blocks > now.Average + now.Blocks);
        // Taking up a two-handed weapon would cost them their shield, or be no use beside the torch.
        bool ready = better && (!item.TwoHanded || now is { TwoHanded: true } || (c.Shield == null && !HoldsTorch(member)));
        if (ready) c.ToggleEquip(item);
        Say($"{c.Name} buys the {item.Name} for {item.Price} gold{(ready ? " and readies it" : "")}.");
    }

    /// <summary>Sells one of a character's items for half its price.</summary>
    public void Sell(int member, Item item)
    {
        var c = Party[member];
        if (!InTown || item.Price <= 0 || !c.Pack.Contains(item.Name)) return;
        if (c.Uses(item)) c.ToggleEquip(item);
        c.Pack.Remove(item.Name);
        Gold += item.SellPrice;
        Say($"{c.Name} sells the {item.Name} for {item.SellPrice} gold.");
    }

    public void BuyTorch()
    {
        if (!InTown || Gold < Rules.Current.TorchPrice) return;
        Gold -= Rules.Current.TorchPrice;
        Torches++;
        if (TorchLeft == 0) TorchLeft = Rules.Current.TorchSteps;
        Say($"You buy a torch for {Rules.Current.TorchPrice} gold. In the dungeon, T lights one.");
    }

    /// <summary>Who still has a new spell to choose, in words, or null if nobody does.</summary>
    public string? SpellsToChoose()
    {
        var who = Party.Where(c => !c.Dead && c.CanLearn).Select(c => c.Name).ToList();
        return who.Count == 0 ? null
            : $"{(who.Count == 1 ? who[0] : $"{string.Join(", ", who.SkipLast(1))} and {who[^1]}")} {(who.Count == 1 ? "has" : "have")} a new spell to choose: press T, then S.";
    }

    /// <summary>Goes back down to the top of the dungeon, where the monsters have returned.</summary>
    public void LeaveTown()
    {
        (InTown, Depth, X, Y, Facing) = (false, 0, Levels[0].StartX, Levels[0].StartY, Levels[0].StartFacing);
        for (int y = 0; y < Level.Height; y++)
            for (int x = 0; x < Level.Width; x++)
                if (Level[x, y].Stairs < 0) (X, Y, Facing) = (x, y, Level[x, y].StairsSide.Turn(2));
        foreach (var l in Levels) l.ResetPacks();
        Say(Turns == 0 ? $"You descend into {Level.Name}. {(TorchLit ? $"{TorchBearer.Name} holds the torch high." : "")}".TrimEnd() : $"You return to {Level.Name}. The dungeon has stirred again while you were gone.");
        if (!CarriesLight) Say(Torches > 0 ? "Your torch is out. Press T to light it." : "You have no torches, and no light of your own.");
        EndTurn();
    }

    // ---- Monsters in the dungeon ----

    void MovePacks()
    {
        int[,] walk = Level.Distances(X, Y, false), doors = Level.Distances(X, Y, true);
        double lit = LightInCell(X, Y);
        bool found = false;
        foreach (var p in Level.Packs.ToList())
        {
            if (p.Resting > 0) { p.Resting--; p.Hunting = false; continue; }
            bool canOpen = p.OpensDoors;
            var d = canOpen ? doors : walk;
            int away = d[p.X, p.Y], sight = Here.MagicDark ? 0 : lit > 0.27 ? 6 : 3;
            double line = Math.Sqrt((p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y));
            bool sees = line <= sight && Level.Clear(p.X, p.Y, X, Y), near = walk[p.X, p.Y] is >= 0 and <= 2;
            p.News = "";
            if (Hidden && away >= 0 && (sees || near)) p.Close = true;
            else if (Hidden && p is { Close: true, Hunting: false, Slipped: false }) SlipPast(p);
            else if (!Hidden) p.Close = false;
            // Someone hunting the party loses track of them when they hide, and has to find them again.
            if (away >= 0 && (sees || near) && (!p.Hunting || Hidden))
            {
                int chance = p.Wary && !Hidden ? 100 : NoticeChance(sees, lit > 0.27, line, p.Uneasy), roll = Random.Next(100);
                p.Uneasy = roll >= chance && roll < chance + 25;
                bool one = p.Members.Count == 1;
                if (p.Uneasy) p.News = $"{Capital(p.Describe())} {(one ? "grows" : "grow")} uneasy.";
                if (roll < chance)
                {
                    (p.Hunting, p.SeenX, p.SeenY, p.Searched) = (true, X, Y, 0);
                    p.News = $"{Capital(p.Describe())} {(one ? "has" : "have")} noticed you!";
                    if (Hidden)
                    {
                        Say(p.Visible ? $"{Capital(p.Describe())} {(one ? "has" : "have")} found you!" : "Something has found you!");
                        (p.News, p.Found, found) = ("", true, true);
                    }
                    if (away > 1) continue;     // noticing takes them a turn
                }
            }
            else
            {
                p.Uneasy = false;
                if (p.Hunting && !Hidden && (sees || near)) (p.SeenX, p.SeenY, p.Searched) = (X, Y, 0);
            }
            if (away is < 0 or > 8) p.Hunting = false;
            if (!p.Hunting) p.Found = false;

            int best = -1;
            int Closer(int[,] to)
            {
                int found = -1;
                for (int s = 0; s < 4; s++) if (CanEnter(p, s, canOpen) && to[p.X + Dirs.Dx[s], p.Y + Dirs.Dy[s]] == to[p.X, p.Y] - 1) found = s;
                return found;
            }
            int[,]? home = p.Hunting || p.Patrol ? null : Level.Distances(p.HomeX, p.HomeY, canOpen);
            if (p.Hunting && Hidden && !p.Found)
            {
                // Looks around where it last saw them, then gives up.
                if (p.SeenX >= 0 && (p.X, p.Y) != (p.SeenX, p.SeenY)) best = Closer(Level.Distances(p.SeenX, p.SeenY, canOpen));
                if (best < 0 && ++p.Searched > 3)
                {
                    (p.Hunting, p.Searched) = (false, 0);
                    if (p.Visible || p.Heard) Say($"{(p.Visible ? Capital(p.Describe()) : "Whatever was hunting you")} {(p.Visible && p.Members.Count > 1 ? "give" : "gives")} up the search.");
                }
            }
            else if (p.Hunting) best = Closer(d);
            else if (p.Patrol)
            {
                // Walks its route, with a pause now and then, and a longer one at each stop.
                var route = Level.Route(p);
                var stop = route[p.RouteStep % route.Count];
                if ((p.X, p.Y) == stop) { if (Random.Next(4) == 0) p.RouteStep++; }
                else if (Random.Next(4) > 0)
                {
                    best = Closer(Level.Distances(stop.X, stop.Y, canOpen));
                    if (best < 0) p.RouteStep++;        // something is in the way, so try elsewhere
                }
            }
            else if (home![p.X, p.Y] > 2) { if (Random.Next(2) == 0) best = Closer(home); }       // back from a chase
            else if (Random.Next(3) == 0)
            {
                int s = Random.Next(4), nx = p.X + Dirs.Dx[s], ny = p.Y + Dirs.Dy[s];
                if (CanEnter(p, s, false) && (nx, ny) != (X, Y) && Math.Abs(nx - p.HomeX) + Math.Abs(ny - p.HomeY) <= 2) best = s;
            }
            if (best < 0) continue;
            var edge = Level[p.X, p.Y].Sides[best];
            if (!edge.Passable)
            {
                edge.IsOpen = true;
                Level.UpdateLight();
                if (doors[p.X, p.Y] is >= 0 and var far && far <= HearingRange) Say("Somewhere close by, a door creaks open.");
                continue;
            }
            int tx = p.X + Dirs.Dx[best], ty = p.Y + Dirs.Dy[best];
            if ((tx, ty) == (X, Y)) { Fight(p, ((Dir)best).Turn(2), even: Hidden || p.Found); return; }
            (p.X, p.Y) = (tx, ty);
            // Patrols close doors behind them, so they don't slowly open up the whole level.
            if (p.Patrol && !p.Hunting && edge.Kind == EdgeKind.Door) { edge.IsOpen = false; Level.UpdateLight(); }
        }
        if (found) Hidden = false;
    }

    /// <summary>The level the party has the XP for. Reaching it takes training in town.</summary>
    public int LevelEarned => Rules.Current.LevelFor(Xp);

    /// <summary>What beating a monster is worth: less for each level the party has outgrown it by, down to nothing.</summary>
    public int XpFor(MonsterRule m) => (int)Math.Ceiling(m.Xp * Math.Clamp(100 - Rules.Current.Leveling.LessXp * (LevelEarned - m.Level), 0, 100) / 100.0);

    /// <summary>Adds XP, and gives the words to tell the party about it.</summary>
    string Earn(int xp)
    {
        int before = LevelEarned;
        Xp += xp;
        return (xp > 0 ? $" The party earns {xp} XP." : " There was nothing to learn from that.") + (LevelEarned > before ? $" That's enough for level {LevelEarned}: train in town." : "");
    }

    /// <summary>Rewards hiding from monsters that could have found the party, once for each group.</summary>
    void SlipPast(Pack p)
    {
        (p.Slipped, p.Close) = (true, false);
        Say($"The danger passes without finding you.{Earn(p.Members.Sum(m => XpFor(m.Rule)) / 2)}");
    }

    /// <summary>The chance, in percent, that monsters notice the party this turn. The stealthiest of the party guides the rest.</summary>
    int NoticeChance(bool seen, bool lit, double squares, bool uneasy)
    {
        var n = Rules.Current.Notice;
        int stealth = Party.Where(c => !c.Dead).Select(c => c.Skill("Stealth")).DefaultIfEmpty(0).Max();
        double chance = seen ? n.Beside + n.PerSquare * (squares - 1) + (lit ? 0 : n.Dark) : n.Unseen;
        if (Hidden) chance += n.Hiding + n.NoisyArmor * Party.Count(c => !c.Dead && Rules.Current.Item(c.Armor) is { Slows: > 0 });
        return Math.Clamp((int)chance + (uneasy ? n.Uneasy : 0) + n.PerStealth * stealth, n.Least, 100);
    }

    /// <summary>The monsters in sight exactly two squares straight ahead, with nothing in between.</summary>
    Pack? TwoAhead()
    {
        if (Battle != null || InTown || Here.MagicDark) return null;
        int side = (int)Facing, x = X + Dirs.Dx[side], y = Y + Dirs.Dy[side];
        if (!Here.Sides[side].Passable || Level.PackAt(x, y) != null || !Level[x, y].Sides[side].Passable) return null;
        return Level.PackAt(x + Dirs.Dx[side], y + Dirs.Dy[side]) is { Visible: true } pack ? pack : null;
    }

    /// <summary>Monsters the party could attack from where they stand.</summary>
    public Pack? InRange => TwoAhead() is { Wary: false } pack ? pack : null;

    /// <summary>Starts a fight from two squares away.</summary>
    public void AttackFromHere()
    {
        if (Battle != null || InTown) return;
        if (InRange is { } pack) { Turns++; Fight(pack, Facing, true); }
        else Say(TwoAhead() != null ? "They have fought you before, and keep to cover. You will have to go to them."
            : "To attack from a distance, face monsters you can see two squares ahead.");
    }

    bool CanEnter(Pack p, int side, bool openDoors)
    {
        var e = Level[p.X, p.Y].Sides[side];
        int x = p.X + Dirs.Dx[side], y = p.Y + Dirs.Dy[side];
        if (!e.Passable && !(openDoors && e.Kind == EdgeKind.Door)) return false;
        return (x, y) == (X, Y) || (Level[x, y].Stairs == 0 && Level.PackAt(x, y) == null);
    }

    /// <summary>Starts a fight. When it is even, nobody is surprised.</summary>
    void Fight(Pack pack, Dir toward, bool distant = false, bool even = false)
    {
        if (Battle != null || Party.All(c => c.Dead)) return;
        beforeBattle = Snapshot().Copy();
        bool caughtOut = !even && !pack.Visible && !pack.Heard, unaware = !even && !pack.Hunting && !pack.Wary;
        Hidden = false;
        Facing = toward;
        Say(distant ? $"You attack {pack.Describe()} from a distance{(unaware ? ", before they notice you" : "")}!"
            : caughtOut && !unaware ? $"Ambush! {Capital(pack.Describe())} rush out at you!"
            : unaware && !caughtOut ? $"You catch {pack.Describe()} by surprise!" : $"You face {pack.Describe()}!");
        Battle = new Battle(this, pack, toward, caughtOut && !unaware, unaware && !caughtOut, Random, distant);
    }

    static string Capital(string s) => char.ToUpper(s[0]) + s[1..];

    /// <summary>Settles a finished battle and returns to exploring.</summary>
    public void FinishBattle()
    {
        if (Battle is not { Outcome: not Outcome.None } b) return;
        Battle = null;
        int earned = b.EarnedXp - (b.Pack.Slipped ? b.EarnedXp / 2 : 0);       // they had the other half for hiding
        string gained = earned > 0 || b.Outcome == Outcome.Won ? Earn(earned) : "";
        if (b.Outcome == Outcome.Won)
        {
            Level.Packs.Remove(b.Pack);
            if (b.Pack.Boss) Level.BeatBoss();
            foreach (var c in Party.Where(c => !c.Dead && c.Hp <= 0)) c.Hp = 1;
            Gold += b.EarnedGold;
            Say($"Victory!{gained}{(b.EarnedGold > 0 ? $" You find {b.EarnedGold} gold." : "")}");
            if (b.Pack.Boss) Say($"The master of {Level.Name} is beaten, and will never trouble you again.");
        }
        else
        {
            // A boss can't be worn down by coming back again and again.
            b.Pack.Members = b.Pack.Boss ? b.Pack.Fresh().Members : b.Foes.Where(f => f.Standing).Select(f => f.Foe!).ToList();
            (b.Pack.Resting, b.Pack.Wary) = (5, true);
            foreach (var c in Party.Where(c => c.Hp <= 0)) c.Dead = true;
            if (b.Outcome == Outcome.Fled)
            {
                if (b.FledTo.X >= 0) (X, Y) = b.FledTo;
                Say($"You get away{(Party.Any(c => c.Dead) ? ", dragging the fallen with you" : "")}.{gained}");
            }
            else
            {
                (Depth, X, Y, Facing) = (0, Levels[0].StartX, Levels[0].StartY, Levels[0].StartFacing);
                foreach (var c in Party) { c.Recover(); c.Hp = (c.MaxHp + 1) / 2; c.Exhaust(); }
                InTown = true;
                int lost = Gold / 2;
                Gold -= lost;
                Say($"Darkness... You wake in town, battered but alive{(lost > 0 ? $", and {lost} gold lighter" : "")}. Somebody dragged you out.");
            }
        }
        if (TorchBearer.Dead) Bearer = DungeonCrawler.Party.BestBearer(Party);
        Look();
    }

    int SharpestPerception => Party.Where(c => !c.Dead).Select(c => c.Attribute("Perception")).DefaultIfEmpty(0).Max();
    /// <summary>How many squares away, on foot, the party can hear something.</summary>
    int HearingRange => SharpestPerception - 2;
    /// <summary>How much they can tell from a sound: only that there is one at the edge of their hearing, and one thing more for each square closer.</summary>
    Hearing Clarity(int squares) => (Hearing)Math.Clamp(HearingRange - squares, 0, (int)Hearing.Exact);

    /// <summary>Works out which monsters the party can see, and which they can only hear.</summary>
    void Sense()
    {
        double fx = Dirs.Dx[(int)Facing], fy = Dirs.Dy[(int)Facing];
        var walk = Level.Distances(X, Y, true);
        foreach (var p in Level.Packs)
        {
            double dx = p.X - X, dy = p.Y - Y, ahead = dx * fx + dy * fy, across = Math.Abs(dx * fy - dy * fx);
            bool visible = !Here.MagicDark && !Level[p.X, p.Y].MagicDark && ahead > 0 && across <= ahead * Math.Tan(FieldOfView / 2) + 0.4
                && LightInCell(p.X, p.Y) > 0.07 && Level.Clear(X, Y, p.X, p.Y);
            bool heard = walk[p.X, p.Y] >= 0 && walk[p.X, p.Y] <= (p.Silent ? Math.Min(1, HearingRange) : HearingRange);
            // Once they have seen or worked out something, they don't forget it until the sound is gone.
            bool known = p.Visible || p.Heard;
            var before = p.Visible ? Hearing.Exact : p.Heard ? p.Detail : Hearing.Noise;
            var detail = visible ? Hearing.Exact : heard ? (Hearing)Math.Max((int)before, (int)Clarity(walk[p.X, p.Y])) : Hearing.Noise;
            if (visible && !p.Visible) Say($"You see {p.Describe()}.");
            else if (heard && !visible && (!known || detail > before))
            {
                bool placed = detail >= Hearing.Direction && !Here.MagicDark;
                string side = Math.Abs(dx) > Math.Abs(dy) ? dx > 0 ? "east" : "west" : dy > 0 ? "south" : "north";
                string where = placed ? $"to the {side}" : "somewhere near";
                if (!known) Say($"You hear {p.Members[0].Rule.Sound} {where}.{(detail >= Hearing.Kind ? $" It sounds like {p.Guess(detail)}." : "")}");
                else if (detail >= Hearing.Kind) Say($"Now you can make out {p.Guess(detail)} {where}.");
                else if (placed) Say($"The sound is coming from the {side}.");
            }
            (p.Visible, p.Heard, p.Detail) = (visible, heard, detail);
            if (visible && p.News != "") Say(p.News);
            p.News = "";
        }
    }

    /// <summary>Light the party gives off, at a distance from them.</summary>
    public double CarriedLight(double dist)
    {
        double glow = dist < 1.2 ? 0.2 * (1 - dist / 1.2) : 0;      // enough to feel your way
        return CarriesLight && dist < CarriedRadius ? glow + 1.05 * Math.Pow(1 - dist / CarriedRadius, 1.6) : glow;
    }

    double LightInCell(int x, int y) =>
        Level.LightAt(x, y, x + 0.5, y + 0.5) + CarriedLight(Math.Sqrt((x - X) * (x - X) + (y - Y) * (y - Y)));

    public string LightName => Here.MagicDark ? "Magical darkness"
        : CarriesLight || LightInCell(X, Y) > 0.65 ? "Bright" : LightInCell(X, Y) > 0.27 ? "Dim" : "Dark";

    /// <summary>Adds whatever the party can currently see to the auto-map.</summary>
    void Look()
    {
        if (Battle != null || InTown) return;
        Sense();
        if (Here.MagicDark) return;
        Here.Seen = Here.Visited = true;
        foreach (var side in Here.Sides) side.Known = true;
        double angle = (int)Facing * Math.PI / 2, ex = X + 0.5, ey = Y + 0.5;
        var path = new RayPath();
        const int rays = 240;
        for (int i = 0; i <= rays; i++)
        {
            double a = angle + FieldOfView * ((double)i / rays - 0.5);
            path.Clear();
            var hit = Level.Trace(ex, ey, Math.Sin(a), -Math.Cos(a), 30, path);
            foreach (var (x, y) in path.Cells) if (LightInCell(x, y) > 0.07) Level[x, y].Seen = true;
            foreach (var d in path.Doorways) if (LightInCell(d.X, d.Y) > 0.07) d.Edge!.Known = true;
            if (hit.Edge != null && LightInCell(hit.X, hit.Y) > 0.07) hit.Edge.Known = true;
        }
    }
}
