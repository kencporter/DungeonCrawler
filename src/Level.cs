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
    string signature = "";
    public int Width, Height, StartX = -1, StartY;
    public Dir StartFacing;
    Cell[,] cells = new Cell[0, 0];
    float[] light = [];

    public Cell this[int x, int y] => cells[x, y];
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public static Level Load(string path)
    {
        var lines = File.ReadAllLines(path).Where(l => l.Trim() != "" && l[0] != '#').ToList();
        var map = lines.TakeWhile(l => l[0] is '+' or '|' or 'D' or 'S').Select(l => l.TrimEnd()).ToList();
        var level = new Level { Width = (map[0].Length - 1) / 4, Height = (map.Count - 1) / 2 };
        int w = level.Width, h = level.Height;
        Exception Bad(string why) => new InvalidDataException($"{Path.GetFileName(path)}: {why}");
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
        level.signature = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines))))[..16];
        level.UpdateLight();
        return level;
    }

    IEnumerable<Cell> AllCells() { for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) yield return cells[x, y]; }

    /// <summary>What the party has discovered and changed here.</summary>
    public SaveGame.LevelState Capture() => new()
    {
        Map = signature,
        Cells = string.Concat(AllCells().Select(c => (c.Seen ? 1 : 0) + (c.Visited ? 2 : 0))),
        Edges = string.Concat(AllCells().SelectMany(c => c.Sides).Select(e => (e.Known ? 1 : 0) + (e.IsOpen ? 2 : 0) + (e.Kind == EdgeKind.Door ? 4 : 0))),
        Torches = string.Concat(AllCells().SelectMany(c => c.Torches).Select(t => t is { Lit: true } ? 1 : 0))
    };

    /// <summary>Puts a saved state back. Returns false if the map file has changed since, leaving the level fresh.</summary>
    public bool Restore(SaveGame.LevelState s)
    {
        int n = Width * Height;
        if (s.Map != signature || s.Cells.Length != n || s.Edges.Length != 4 * n || s.Torches.Length != 4 * n) return false;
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
                    for (int i = 0; i < map.Length; i++)
                    {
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
