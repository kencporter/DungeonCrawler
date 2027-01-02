namespace DungeonCrawler;

enum Dir { North, East, South, West }
enum EdgeKind { Open, Wall, Door, Secret }

static class Dirs
{
    public static readonly int[] Dx = [0, 1, 0, -1];
    public static readonly int[] Dy = [-1, 0, 1, 0];
    public static Dir Turn(this Dir d, int quarterTurns) => (Dir)(((int)d + quarterTurns + 4) % 4);
}

/// <summary>The thin boundary between two squares.</summary>
sealed class Edge
{
    public EdgeKind Kind;
    public bool IsOpen;     // doors only
    public bool Known;      // drawn on the auto-map
    public bool LooksLikeDoor => Kind == EdgeKind.Door;
    public bool Passable => Kind == EdgeKind.Open || (Kind == EdgeKind.Door && IsOpen);
}

sealed class WallTorch { public bool Lit; }

sealed class Cell
{
    // Each side is looked up separately, so one-way doors can be added later.
    public readonly Edge[] Sides = new Edge[4];
    public readonly WallTorch?[] Torches = new WallTorch?[4];
    public bool MagicDark, Seen, Visited;
    public int Stairs;              // -1 up, +1 down, 0 none
    public Dir StairsSide;
}

struct RayHit
{
    public double Dist, U;
    public int X, Y;
    public Dir Side;
    public Edge? Edge;              // null when nothing was hit
    public bool Darkness;
}

/// <summary>What a ray passed through on its way to a hit.</summary>
sealed class RayPath
{
    public readonly List<(int X, int Y)> Cells = [];
    public readonly List<RayHit> Doorways = [];
    public void Clear() { Cells.Clear(); Doorways.Clear(); }
}

sealed class Level
{
    public const double DoorLeft = 0.2, DoorRight = 0.8, DoorTop = 0.8;
    const int LightRes = 8;
    const double TorchRadius = 4.6;

    public string Name = "";
    string signature = "", oldSignature = "";
    List<string> comments = [];
    public int Width, Height, StartX = -1, StartY;
    public Dir StartFacing;
    Cell[,] cells = new Cell[0, 0];
    float[] light = [];
    readonly List<Pack> startPacks = [];
    public List<Pack> StartPacks => startPacks;
    public List<Pack> Packs = [];
    string beaten = "";             // the boss the party has beaten here. A different one, put there later, is a new fight.

    /// <summary>The one group here that is fought only once.</summary>
    public Pack? Boss => startPacks.Find(p => p.Boss);
    public bool BossBeaten => Boss is { } boss && beaten == boss.Describe();
    public void BeatBoss() => beaten = Boss?.Describe() ?? "";

    public Cell this[int x, int y] => cells[x, y];
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public static Level Load(string path) => Parse(File.ReadAllLines(path), Path.GetFileName(path));

    /// <summary>An empty level: one big open space inside solid outer walls.</summary>
    public static Level Blank(int w, int h, string name)
    {
        string wall = "+" + string.Concat(Enumerable.Repeat("---+", w)), open = "+" + string.Concat(Enumerable.Repeat("   +", w)), row = "|" + new string(' ', 4 * w - 1) + "|";
        var lines = new List<string> { wall };
        for (int y = 0; y < h; y++) { lines.Add(row); lines.Add(y == h - 1 ? wall : open); }
        lines.Add("name " + name);
        return Parse(lines, name);
    }

    public static Level Parse(IEnumerable<string> text, string label)
    {
        var all = text.Select(l => l.TrimEnd('\r')).ToList();
        var lines = all.Where(l => l.Trim() != "" && l[0] != '#').ToList();
        if (lines.Count == 0 || lines[0][0] != '+') throw new InvalidDataException($"{label} doesn't start with a map");
        var map = lines.TakeWhile(l => l[0] is '+' or '|' or 'D' or 'S').Select(l => l.TrimEnd()).ToList();
        var level = new Level { Width = (map[0].Length - 1) / 4, Height = (map.Count - 1) / 2, comments = all.Where(l => l.StartsWith('#')).ToList() };
        int w = level.Width, h = level.Height;
        Exception Bad(string why) => new InvalidDataException($"{label}: {why}");
        for (int i = 0; i < map.Count; i++)
            if (map[i].Length != 4 * w + 1) throw Bad($"map row {i + 1} should be {4 * w + 1} characters wide");

        static Edge Parse(char c) => new()
        {
            Kind = c switch { ' ' => EdgeKind.Open, 'D' => EdgeKind.Door, 'S' => EdgeKind.Secret, _ => EdgeKind.Wall }
        };
        level.cells = new Cell[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = level.cells[x, y] = new Cell();
                c.Sides[(int)Dir.North] = y > 0 ? level.cells[x, y - 1].Sides[(int)Dir.South] : Parse(map[0][4 * x + 2]);
                c.Sides[(int)Dir.West] = x > 0 ? level.cells[x - 1, y].Sides[(int)Dir.East] : Parse(map[2 * y + 1][0]);
                c.Sides[(int)Dir.South] = Parse(map[2 * y + 2][4 * x + 2]);
                c.Sides[(int)Dir.East] = Parse(map[2 * y + 1][4 * x + 4]);
                foreach (Dir d in Enum.GetValues<Dir>())
                    if (!level.Contains(x + Dirs.Dx[(int)d], y + Dirs.Dy[(int)d]) && c.Sides[(int)d].Kind != EdgeKind.Wall)
                        throw Bad($"the outside wall at {x},{y} {d} has a gap");
            }

        foreach (var line in lines.Skip(map.Count))
        {
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p[0] == "name") { level.Name = line[5..].Trim(); continue; }
            (int X, int Y) At(string s)
            {
                var n = s.Split(',').Select(int.Parse).ToArray();
                return level.Contains(n[0], n[1]) ? (n[0], n[1]) : throw Bad($"{s} is off the map");
            }
            var (cx, cy) = At(p[1]);
            var cell = level.cells[cx, cy];
            if (p[0] is "monsters" or "patrol" or "boss")
            {
                if (cell.Stairs != 0) throw Bad($"'{line}' is on the stairs, which are kept safe");
                if (p[0] == "boss" && level.Boss != null) throw Bad("a level can only have one boss");
                var pack = new Pack { X = cx, Y = cy, HomeX = cx, HomeY = cy, Patrol = p[0] == "patrol", Boss = p[0] == "boss" };
                foreach (var group in p.Skip(2))
                {
                    var parts = group.Split('*');
                    string kind = parts[0].Replace('_', ' ');
                    var rule = Rules.Current.Monster(kind) ?? throw Bad($"monsters.json has no monster called '{kind}'");
                    for (int i = 0; i < (parts.Length > 1 ? int.Parse(parts[1]) : 1); i++) pack.Members.Add(new Monster { Kind = kind, Hp = rule.Hp });
                }
                if (pack.Members.Count is 0 or > 8) throw Bad($"'{line}' needs 1 to 8 monsters");
                level.startPacks.Add(pack);
                continue;
            }
            if (p[0] == "dark")
            {
                var (ex, ey) = At(p[2]);
                for (int y = cy; y <= ey; y++) for (int x = cx; x <= ex; x++) level.cells[x, y].MagicDark = true;
                continue;
            }
            var side = Enum.Parse<Dir>(p[2], true);
            if (p[0] == "start") { (level.StartX, level.StartY, level.StartFacing) = (cx, cy, side); continue; }
            if (cell.Sides[(int)side].Kind != EdgeKind.Wall) throw Bad($"'{line}' needs a solid wall");
            switch (p[0])
            {
                case "torch": cell.Torches[(int)side] = new WallTorch { Lit = p[3] == "lit" }; break;
                case "up": cell.Stairs = -1; cell.StairsSide = side; break;
                case "down": cell.Stairs = 1; cell.StairsSide = side; break;
                default: throw Bad($"unknown line '{line}'");
            }
        }
        level.oldSignature = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines.Where(l => !l.StartsWith("monsters") && !l.StartsWith("patrol") && !l.StartsWith("boss"))))))[..16];
        level.signature = Hash(level.Structure());
        level.ResetPacks();
        level.UpdateLight();
        return level;
    }

    /// <summary>Puts every monster back where the map says, unharmed, except for a boss who has been beaten.</summary>
    public void ResetPacks() => Packs = startPacks.Where(p => !(p.Boss && BossBeaten)).Select(p => p.Fresh()).ToList();

    public Pack? PackAt(int x, int y) => Packs.Find(p => p.X == x && p.Y == y);

    /// <summary>Walking distance from a square to every other, or -1 where there is no way through.</summary>
    public int[,] Distances(int x, int y, bool throughDoors)
    {
        var d = new int[Width, Height];
        for (int j = 0; j < Height; j++) for (int i = 0; i < Width; i++) d[i, j] = -1;
        var todo = new Queue<(int X, int Y)>([(x, y)]);
        d[x, y] = 0;
        while (todo.TryDequeue(out var p))
            for (int s = 0; s < 4; s++)
            {
                var e = cells[p.X, p.Y].Sides[s];
                int nx = p.X + Dirs.Dx[s], ny = p.Y + Dirs.Dy[s];
                if (!(e.Passable || (throughDoors && e.Kind == EdgeKind.Door)) || d[nx, ny] >= 0) continue;
                d[nx, ny] = d[p.X, p.Y] + 1;
                todo.Enqueue((nx, ny));
            }
        return d;
    }

    /// <summary>Whether the middle of one square can be seen from the middle of another, light aside.</summary>
    public bool Clear(int x, int y, int tx, int ty) => (x == tx && y == ty) || Trace(x + 0.5, y + 0.5, tx - x, ty - y, 1).Edge == null;

    // ---- Writing and editing ----

    static string Hash(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];

    IEnumerable<string> MapLines()
    {
        static char Mark(Edge e) => e.Kind switch { EdgeKind.Door => 'D', EdgeKind.Secret => 'S', EdgeKind.Wall => '#', _ => ' ' };
        for (int y = 0; y <= Height; y++)
        {
            string across = "+", row = "";
            for (int x = 0; x < Width; x++)
            {
                char c = Mark(y < Height ? cells[x, y].Sides[(int)Dir.North] : cells[x, y - 1].Sides[(int)Dir.South]);
                across += c switch { '#' => "---+", ' ' => "   +", _ => $" {c} +" };
                if (y == Height) continue;
                if (x == 0) row = "|";
                row += "   " + Mark(cells[x, y].Sides[(int)Dir.East]).ToString().Replace('#', '|');
            }
            yield return across;
            if (y < Height) yield return row;
        }
    }

    IEnumerable<string> Features(bool torchState)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var c = cells[x, y];
                if (c.Stairs != 0) yield return $"{(c.Stairs < 0 ? "up" : "down")} {x},{y} {Side(c.StairsSide)}";
                for (int d = 0; d < 4; d++) if (c.Torches[d] is { } t) yield return $"torch {x},{y} {Side((Dir)d)}{(torchState ? t.Lit ? " lit" : " unlit" : "")}";
            }
        // Magical darkness is written as rectangles, as few as an easy search finds.
        var done = new bool[Width, Height];
        bool Free(int x, int y) => cells[x, y].MagicDark && !done[x, y];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (!Free(x, y)) continue;
                int ex = x, ey = y;
                while (ex + 1 < Width && Free(ex + 1, y)) ex++;
                while (ey + 1 < Height && Enumerable.Range(x, ex - x + 1).All(i => Free(i, ey + 1))) ey++;
                for (int j = y; j <= ey; j++) for (int i = x; i <= ex; i++) done[i, j] = true;
                yield return $"dark {x},{y} {ex},{ey}";
            }
    }

    static string Side(Dir d) => d.ToString().ToLowerInvariant();

    /// <summary>The parts of a level that a saved game depends on: walls, torches, stairs and darkness, but not names or monsters.</summary>
    string Structure() => string.Join("\n", MapLines().Concat(Features(false)));

    /// <summary>The level in the same format it is loaded from.</summary>
    public string ToText()
    {
        var lines = comments.Concat(MapLines()).Append("name " + (Name.Trim() == "" ? "Unnamed" : Name.Trim()));
        if (StartX >= 0) lines = lines.Append($"start {StartX},{StartY} {Side(StartFacing)}");
        lines = lines.Concat(Features(true)).Concat(startPacks.Select(p =>
            $"{(p.Boss ? "boss" : p.Patrol ? "patrol" : "monsters")} {p.X},{p.Y} " + string.Join(" ", p.Members.GroupBy(m => m.Kind).Select(g => $"{g.Key.Replace(' ', '_')}*{g.Count()}"))));
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>Changes the boundary on one side of a square. The outer walls can't be opened.</summary>
    public bool SetEdge(int x, int y, Dir side, EdgeKind kind)
    {
        int nx = x + Dirs.Dx[(int)side], ny = y + Dirs.Dy[(int)side];
        if (!Contains(x, y) || !Contains(nx, ny) || cells[x, y].Sides[(int)side].Kind == kind) return false;
        cells[x, y].Sides[(int)side].Kind = kind;
        if (kind == EdgeKind.Wall) return true;
        // Torches and stairs need a solid wall behind them.
        foreach (var (c, d) in new[] { (cells[x, y], side), (cells[nx, ny], side.Turn(2)) })
        {
            c.Torches[(int)d] = null;
            if (c.Stairs != 0 && c.StairsSide == d) c.Stairs = 0;
        }
        return true;
    }

    /// <summary>Places a group of monsters. A new boss takes over from the old one, who stays as an ordinary group.</summary>
    public void SetPack(int x, int y, IEnumerable<string> kinds, bool patrol = false, bool boss = false)
    {
        startPacks.RemoveAll(p => p.X == x && p.Y == y);
        var members = kinds.Select(k => new Monster { Kind = k, Hp = Rules.Current.Monster(k)!.Hp }).ToList();
        if (members.Count == 0 || cells[x, y].Stairs != 0) return;
        if (boss && Boss is { } old) old.Boss = false;
        startPacks.Add(new Pack { X = x, Y = y, HomeX = x, HomeY = y, Patrol = patrol, Boss = boss, Members = members });
    }

    /// <summary>
    /// The stops a patrol walks between, in order: its home, then up to three squares as far as possible from the others.
    /// Always the same for the same map, so a route can be learned. Stops are never close to where the party comes in.
    /// </summary>
    public List<(int X, int Y)> Route(Pack p)
    {
        var stops = new List<(int X, int Y)> { (p.HomeX, p.HomeY) };
        var away = new List<int[,]> { Distances(p.HomeX, p.HomeY, p.OpensDoors) };
        var entrances = new List<int[,]>();
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) if (cells[x, y].Stairs < 0 || (x, y) == (StartX, StartY)) entrances.Add(Distances(x, y, true));
        while (stops.Count < 4)
        {
            var (best, far) = ((X: -1, Y: -1), 3);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    if (away[0][x, y] < 0 || cells[x, y].Stairs != 0 || entrances.Any(e => e[x, y] is >= 0 and <= 3)) continue;
                    int near = away.Min(d => d[x, y]);
                    if (near > far) (best, far) = ((x, y), near);
                }
            if (best.X < 0) break;
            stops.Add(best);
            away.Add(Distances(best.X, best.Y, p.OpensDoors));
        }
        return stops;
    }

    /// <summary>The squares a patrol passes through on its way round, for the editor.</summary>
    public List<(int X, int Y)> RoutePath(Pack p)
    {
        var stops = Route(p);
        var path = new List<(int X, int Y)> { stops[0] };
        foreach (var stop in stops.Skip(1).Append(stops[0]))
        {
            var d = Distances(stop.X, stop.Y, p.OpensDoors);
            for (var (x, y) = path[^1]; d[x, y] > 0; path.Add((x, y))) { int s = Toward(d, x, y, p.OpensDoors); x += Dirs.Dx[s]; y += Dirs.Dy[s]; }
        }
        return path;
    }

    /// <summary>The side of a square that leads one step closer, by a table of distances.</summary>
    int Toward(int[,] d, int x, int y, bool doors) => Enumerable.Range(0, 4).First(s =>
        cells[x, y].Sides[s] is var e && (e.Passable || (doors && e.Kind == EdgeKind.Door)) && d[x + Dirs.Dx[s], y + Dirs.Dy[s]] == d[x, y] - 1);

    /// <summary>A copy with squares added or removed on the east and south sides.</summary>
    public Level Resized(int w, int h)
    {
        var n = Blank(w, h, Name);
        n.comments = comments;
        for (int y = 0; y < Math.Min(h, Height); y++)
            for (int x = 0; x < Math.Min(w, Width); x++)
            {
                var (from, to) = (cells[x, y], n.cells[x, y]);
                foreach (var d in new[] { Dir.East, Dir.South })
                    if (Contains(x + Dirs.Dx[(int)d], y + Dirs.Dy[(int)d])) n.SetEdge(x, y, d, from.Sides[(int)d].Kind);
                to.MagicDark = from.MagicDark;
            }
        for (int y = 0; y < Math.Min(h, Height); y++)
            for (int x = 0; x < Math.Min(w, Width); x++)
            {
                var (from, to) = (cells[x, y], n.cells[x, y]);
                for (int d = 0; d < 4; d++) if (from.Torches[d] is { } t && to.Sides[d].Kind == EdgeKind.Wall) to.Torches[d] = new WallTorch { Lit = t.Lit };
                if (from.Stairs != 0 && to.Sides[(int)from.StairsSide].Kind == EdgeKind.Wall) (to.Stairs, to.StairsSide) = (from.Stairs, from.StairsSide);
            }
        if (StartX >= 0) (n.StartX, n.StartY, n.StartFacing) = (Math.Min(StartX, w - 1), Math.Min(StartY, h - 1), StartFacing);
        n.startPacks.AddRange(startPacks.Where(p => p.X < w && p.Y < h));
        n.UpdateLight();
        return n;
    }

    IEnumerable<Cell> AllCells() { for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) yield return cells[x, y]; }

    /// <summary>What the party has discovered and changed here.</summary>
    public SaveGame.LevelState Capture() => new()
    {
        Map = signature,
        Packs = Packs,
        Beaten = beaten,
        Cells = string.Concat(AllCells().Select(c => (c.Seen ? 1 : 0) + (c.Visited ? 2 : 0))),
        Edges = string.Concat(AllCells().SelectMany(c => c.Sides).Select(e => (e.Known ? 1 : 0) + (e.IsOpen ? 2 : 0) + (e.Kind == EdgeKind.Door ? 4 : 0))),
        Torches = string.Concat(AllCells().SelectMany(c => c.Torches).Select(t => t is { Lit: true } ? 1 : 0))
    };

    /// <summary>Puts a saved state back. Returns false if the map file has changed since, leaving the level fresh.</summary>
    public bool Restore(SaveGame.LevelState s)
    {
        int n = Width * Height;
        beaten = s.Beaten;      // even if the walls have changed
        ResetPacks();
        if ((s.Map != signature && s.Map != oldSignature) || s.Cells.Length != n || s.Edges.Length != 4 * n || s.Torches.Length != 4 * n) return false;
        int i = 0;
        foreach (var c in AllCells())
        {
            (c.Seen, c.Visited) = ((s.Cells[i] & 1) != 0, (s.Cells[i] & 2) != 0);
            for (int d = 0; d < 4; d++)
            {
                int bits = s.Edges[4 * i + d] - '0';
                c.Sides[d].Known = (bits & 1) != 0;
                c.Sides[d].IsOpen = (bits & 2) != 0;
                if ((bits & 4) != 0 && c.Sides[d].Kind == EdgeKind.Secret) c.Sides[d].Kind = EdgeKind.Door;
                if (c.Torches[d] is { } t) t.Lit = s.Torches[4 * i + d] == '1';
            }
            i++;
        }
        foreach (var p in s.Packs ?? []) p.Members.RemoveAll(m => m.Hp <= 0);       // a save from the middle of a fight
        if (s.Packs != null) Packs = s.Packs.Where(p => Contains(p.X, p.Y) && p.Members.Count > 0 && p.Members.All(m => Rules.Current.Monster(m.Kind) != null)).ToList();
        foreach (var p in Packs) (p.Patrol, p.Boss) = startPacks.Find(o => (o.HomeX, o.HomeY) == (p.HomeX, p.HomeY)) is { } home ? (home.Patrol, home.Boss) : (false, false);
        UpdateLight();
        return true;
    }

    /// <summary>Follows a ray until something blocks it. Distances are in multiples of (dx, dy).</summary>
    public RayHit Trace(double ox, double oy, double dx, double dy, double max, RayPath? path = null)
    {
        int x = (int)Math.Floor(ox), y = (int)Math.Floor(oy);
        double stepX = dx == 0 ? double.MaxValue : Math.Abs(1 / dx), stepY = dy == 0 ? double.MaxValue : Math.Abs(1 / dy);
        double nextX = dx == 0 ? double.MaxValue : (dx > 0 ? x + 1 - ox : ox - x) * stepX;
        double nextY = dy == 0 ? double.MaxValue : (dy > 0 ? y + 1 - oy : oy - y) * stepY;
        while (true)
        {
            path?.Cells.Add((x, y));
            bool alongX = nextX < nextY;
            double t = alongX ? nextX : nextY;
            if (t >= max) return new RayHit { Dist = max, X = x, Y = y };
            var side = alongX ? (dx > 0 ? Dir.East : Dir.West) : (dy > 0 ? Dir.South : Dir.North);
            double along = alongX ? oy + dy * t : ox + dx * t;
            var edge = cells[x, y].Sides[(int)side];
            var hit = new RayHit { Dist = t, U = along - Math.Floor(along), X = x, Y = y, Side = side, Edge = edge };
            if (!edge.Passable) return hit;
            if (edge.Kind == EdgeKind.Door)
            {
                if (hit.U < DoorLeft || hit.U > DoorRight) return hit;
                path?.Doorways.Add(hit);
            }
            x += Dirs.Dx[(int)side]; y += Dirs.Dy[(int)side];
            if (cells[x, y].MagicDark) { hit.Darkness = true; return hit; }
            if (alongX) nextX += stepX; else nextY += stepY;
        }
    }

    /// <summary>Works out where wall-torch light falls. Call after a door or torch changes.</summary>
    public void UpdateLight()
    {
        int w = Width * LightRes, h = Height * LightRes;
        var map = new float[w * h];
        for (int cy = 0; cy < Height; cy++)
            for (int cx = 0; cx < Width; cx++)
                for (int d = 0; d < 4; d++)
                {
                    if (cells[cx, cy].Torches[d] is not { Lit: true } || cells[cx, cy].MagicDark) continue;
                    double tx = cx + 0.5 + Dirs.Dx[d] * 0.4, ty = cy + 0.5 + Dirs.Dy[d] * 0.4;
                    int x0 = Math.Max(0, (int)((tx - TorchRadius) * LightRes)), x1 = Math.Min(w - 1, (int)((tx + TorchRadius) * LightRes));
                    int y0 = Math.Max(0, (int)((ty - TorchRadius) * LightRes)), y1 = Math.Min(h - 1, (int)((ty + TorchRadius) * LightRes));
                    for (int j = y0; j <= y1; j++) for (int k = x0; k <= x1; k++)
                    {
                        int i = j * w + k;
                        double dx = (i % w + 0.5) / LightRes - tx, dy = (i / w + 0.5) / LightRes - ty;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist >= TorchRadius) continue;
                        if (dist > 0.01 && Trace(tx, ty, dx, dy, 1).Edge != null) continue;
                        map[i] += (float)(1.15 * Math.Pow(1 - dist / TorchRadius, 1.6));
                    }
                }
        light = map;
    }

    /// <summary>Wall-torch light at a point inside a square, blended only within that square so it can't leak through walls.</summary>
    public double LightAt(int cx, int cy, double px, double py)
    {
        double fx = Math.Clamp((px - cx) * LightRes - 0.5, 0, LightRes - 1.001), fy = Math.Clamp((py - cy) * LightRes - 0.5, 0, LightRes - 1.001);
        int ix = (int)fx, iy = (int)fy, w = Width * LightRes, i = (cy * LightRes + iy) * w + cx * LightRes + ix;
        fx -= ix; fy -= iy;
        return (light[i] * (1 - fx) + light[i + 1] * fx) * (1 - fy) + (light[i + w] * (1 - fx) + light[i + w + 1] * fx) * fy;
    }
}
