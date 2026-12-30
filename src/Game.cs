namespace DungeonCrawler;

/// <summary>The rules: where the party is, what each turn does, and what they have seen. No drawing here.</summary>
sealed class Game
{
    public const double CarriedRadius = 4.2, FieldOfView = 80 * Math.PI / 180;

    public readonly List<Level> Levels;
    public int Depth, X, Y, Turns, Torches = Rules.Current.Torches, TorchLeft = Rules.Current.TorchSteps, Bearer;
    public bool TorchLit = true;
    public Dir Facing;
    public readonly List<Character> Party;
    public readonly List<string> Log = [];

    public Level Level => Levels[Depth];
    public Cell Here => Level[X, Y];
    public Edge Ahead => Here.Sides[(int)Facing];
    public Character TorchBearer => Party[Bearer];
    public bool HoldsTorch(int member) => TorchLit && member == Bearer;

    public Game(string folder, List<Character> party, SaveGame? save = null)
    {
        Party = party;
        Bearer = DungeonCrawler.Party.BestBearer(party);
        Levels = Directory.GetFiles(folder, "level*.txt")
            .OrderBy(f => int.Parse(string.Concat(Path.GetFileName(f).Where(char.IsDigit))))
            .Select(Level.Load).ToList();
        if (Levels.Count == 0 || Levels[0].StartX < 0) throw new InvalidDataException("level1.txt needs a 'start' line");
        (X, Y, Facing) = (Level.StartX, Level.StartY, Level.StartFacing);
        if (save != null) Resume(save);
        else Say($"You descend into {Level.Name}. {TorchBearer.Name} holds the torch high.");
        Look();
    }

    void Resume(SaveGame s)
    {
        bool unchanged = true;
        for (int i = 0; i < Levels.Count; i++)
            if (i >= s.Levels.Count || !Levels[i].Restore(s.Levels[i])) unchanged &= i != s.Depth;
        (Turns, Torches, TorchLeft, TorchLit) = (s.Turns, s.Torches, s.TorchLeft, s.TorchLit && s.Torches > 0);
        Bearer = Math.Clamp(s.Bearer, 0, Party.Count - 1);
        if (unchanged && s.Depth < Levels.Count && Levels[s.Depth].Contains(s.X, s.Y))
        {
            (Depth, X, Y, Facing) = (s.Depth, s.X, s.Y, s.Facing);
            Say($"Your party gathers itself and presses on. {Level.Name}, turn {Turns}.");
        }
        else Say("The dungeon has shifted since you were last here. You start again from the entrance.");
    }

    public SaveGame Save() => new()
    {
        Party = Party, Bearer = Bearer, Depth = Depth, X = X, Y = Y, Facing = Facing, Turns = Turns,
        Torches = Torches, TorchLeft = TorchLeft, TorchLit = TorchLit, Levels = Levels.Select(l => l.Capture()).ToList()
    };

    string lastSaid = "";
    int repeats;

    /// <summary>Adds a message. Repeats are counted on one line, so each one still shows.</summary>
    public void Say(string text)
    {
        repeats = text == lastSaid ? repeats + 1 : 1;
        lastSaid = text;
        if (repeats > 1) Log[^1] = $"{text} (x{repeats})";
        else Log.Add(text);
        if (Log.Count > 50) Log.RemoveAt(0);
    }

    public void Turn(int quarterTurns)
    {
        Facing = Facing.Turn(quarterTurns);
        if (Here.MagicDark && quarterTurns != 0) Say(quarterTurns < 0 ? "You turn left." : "You turn right.");
        Look();
    }

    /// <summary>Steps one square. 0 = forward, 1 = right, 2 = back, 3 = left.</summary>
    public void Move(int relative)
    {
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
        if (target < 0) { Say("Daylight, far above. The town hasn't been built yet."); return; }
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

    /// <summary>Gives the torch, or the job of carrying it, to another party member.</summary>
    public void PassTorch(int member)
    {
        if (member == Bearer) { Say($"{TorchBearer.Name} already has the torch."); return; }
        string from = TorchBearer.Name;
        Bearer = member;
        if (!TorchLit) { Say($"{TorchBearer.Name} will carry the next torch."); return; }
        Say($"{from} hands the torch to {TorchBearer.Name}{(TorchBearer.TorchStows() is { } item ? $", who puts away the {item}" : "")}.");
        EndTurn();
    }

    void EndTurn()
    {
        Turns++;
        if (TorchLit && --TorchLeft <= 0)
        {
            Torches--;
            TorchLeft = Torches > 0 ? Rules.Current.TorchSteps : 0;
            TorchLit = false;
            Say(Torches > 0 ? "Your torch gutters out. Press T to light another." : "Your last torch gutters out.");
        }
        else if (TorchLit && TorchLeft == 20) Say("Your torch is burning low.");
        Look();
    }

    /// <summary>Light the party gives off, at a distance from them.</summary>
    public double CarriedLight(double dist)
    {
        double glow = dist < 1.2 ? 0.2 * (1 - dist / 1.2) : 0;      // enough to feel your way
        return TorchLit && dist < CarriedRadius ? glow + 1.05 * Math.Pow(1 - dist / CarriedRadius, 1.6) : glow;
    }

    double LightInCell(int x, int y) =>
        Level.LightAt(x, y, x + 0.5, y + 0.5) + CarriedLight(Math.Sqrt((x - X) * (x - X) + (y - Y) * (y - Y)));

    public string LightName => Here.MagicDark ? "Magical darkness"
        : TorchLit || LightInCell(X, Y) > 0.65 ? "Bright" : LightInCell(X, Y) > 0.27 ? "Dim" : "Dark";

    /// <summary>Adds whatever the party can currently see to the auto-map.</summary>
    void Look()
    {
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
