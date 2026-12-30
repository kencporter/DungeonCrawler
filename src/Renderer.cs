using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DungeonCrawler;

/// <summary>Where the camera is. Positions are in map squares, angle 0 faces north.</summary>
record struct Camera(double X, double Y, double Angle, double PullBack = 0.4);

/// <summary>Draws the first-person view, one column of pixels at a time.</summary>
sealed class Renderer
{
    const int Tex = 128;
    readonly float[] brick = new float[Tex * Tex], wood = new float[Tex * Tex], slab = new float[Tex * Tex], rough = new float[Tex * Tex];
    int[] pixels = [];
    double[] depth = [];
    Bitmap? bitmap;

    public Renderer()
    {
        var rnd = new Random(7);
        var tone = new float[64];
        for (int i = 0; i < 64; i++) tone[i] = 0.75f + 0.25f * rnd.NextSingle();
        for (int y = 0; y < Tex; y++)
            for (int x = 0; x < Tex; x++)
            {
                int i = y * Tex + x, row = y / 16, bx = (x + (row % 2) * 16) % Tex;
                float grain = 0.9f + 0.1f * rnd.NextSingle();
                brick[i] = (y % 16 < 2 || bx % 32 < 2 ? 0.38f : tone[row * 4 + bx / 32]) * grain;
                wood[i] = (x % 16 < 1 ? 0.3f : tone[x / 16 + 40] * (0.92f + 0.08f * MathF.Sin(y * 0.35f + x / 16 * 2))) * grain;
                slab[i] = (x % 64 < 2 || y % 64 < 2 ? 0.4f : tone[y / 64 * 2 + x / 64 + 50]) * grain;
                rough[i] = 0.55f + 0.15f * rnd.NextSingle();
            }
    }

    static float Sample(float[] t, double u, double v) =>
        t[Math.Clamp((int)(v * Tex), 0, Tex - 1) * Tex + Math.Clamp((int)(u * Tex), 0, Tex - 1)];

    public Bitmap Render(Game game, Camera cam, int w, int h, double time)
    {
        if (bitmap == null || bitmap.Width != w || bitmap.Height != h)
        {
            bitmap?.Dispose();
            bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            pixels = new int[w * h];
            depth = new double[w];
        }
        Array.Clear(pixels);
        if (!game.Here.MagicDark)
        {
            Parallel.For(0, w, () => new RayPath(), (col, _, path) => { Column(game, cam, w, h, col, time, path); return path; }, _ => { });
            Monsters(game, cam, w, h, time);
        }
        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bitmap.UnlockBits(data);
        return bitmap;
    }

    /// <summary>Draws the monsters in the dungeon, farthest first, hidden by any walls in front of them.</summary>
    void Monsters(Game game, Camera cam, int w, int h, double time)
    {
        double fx = Math.Sin(cam.Angle), fy = -Math.Cos(cam.Angle), ox = cam.X - fx * cam.PullBack, oy = cam.Y - fy * cam.PullBack;
        double focal = w / 2.0 / Math.Tan(Game.FieldOfView / 2);
        var figures = new List<(double Ahead, double Across, double X, double Y, Pack Pack, Sprite Sprite)>();
        foreach (var pack in game.Level.Packs)
        {
            if (game.Level[pack.X, pack.Y].MagicDark) continue;
            int shown = Math.Min(pack.Members.Count, 5);
            for (int i = 0; i < shown; i++)
            {
                // Spread the group across the square, facing the party.
                double side = (i - (shown - 1) / 2.0) * Math.Min(0.3, 0.75 / shown), back = i % 2 * 0.2;
                double x = pack.X + 0.5 - fy * side + fx * back, y = pack.Y + 0.5 + fx * side + fy * back;
                double ahead = (x - ox) * fx + (y - oy) * fy;
                if (ahead > 0.3) figures.Add((ahead, (x - ox) * -fy + (y - oy) * fx, x, y, pack, Sprite.Of(pack.Members[i].Kind)));
            }
        }
        foreach (var f in figures.OrderByDescending(f => f.Ahead))
        {
            double size = focal * f.Sprite.Height / f.Ahead, floor = h / 2.0 + focal * 0.5 / f.Ahead, start = w / 2.0 + f.Across * focal / f.Ahead - size / 2;
            double light = game.Level.LightAt(f.Pack.X, f.Pack.Y, f.X, f.Y) + game.CarriedLight(Math.Sqrt((f.X - cam.X) * (f.X - cam.X) + (f.Y - cam.Y) * (f.Y - cam.Y)));
            for (int col = Math.Max(0, (int)start); col < Math.Min(w, start + size); col++)
            {
                int u = (int)((col + 0.5 - start) / size * Sprite.Size);
                if (u is < 0 or >= Sprite.Size || depth[col] < f.Ahead) continue;
                for (int row = Math.Max(0, (int)(floor - size)); row < Math.Min(h, floor); row++)
                {
                    int v = (int)((row + 0.5 - floor + size) / size * Sprite.Size);
                    if (v is < 0 or >= Sprite.Size) continue;
                    int i = v * Sprite.Size + u, c = f.Sprite.Pixels[i];
                    if (c == 0) continue;
                    double l = f.Sprite.Glows[i] ? Math.Max(light, 0.55) : light;
                    pixels[row * w + col] = Shade(0.95f, c >> 16 & 255, c >> 8 & 255, c & 255, l);
                }
            }
        }
    }

    void Column(Game game, Camera cam, int w, int h, int col, double time, RayPath path)
    {
        var level = game.Level;
        double fx = Math.Sin(cam.Angle), fy = -Math.Cos(cam.Angle);
        double ox = cam.X - fx * cam.PullBack, oy = cam.Y - fy * cam.PullBack;
        double tan = Math.Tan(Game.FieldOfView / 2), s = (2.0 * (col + 0.5) / w - 1) * tan;
        double dx = fx - fy * s, dy = fy + fx * s, focal = w / 2.0 / tan, mid = h / 2.0;
        double flicker = 1 + 0.035 * Math.Sin(time * 9) + 0.025 * Math.Sin(time * 23);

        path.Clear();
        var hit = level.Trace(ox, oy, dx, dy, 40, path);
        depth[col] = hit.Dist;
        double wallTop = mid - focal * 0.5 / hit.Dist, wallBottom = mid + focal * 0.5 / hit.Dist;

        double LightHere(int cx, int cy, double px, double py)
        {
            double ddx = px - cam.X, ddy = py - cam.Y;
            return (level.LightAt(cx, cy, px, py) + game.CarriedLight(Math.Sqrt(ddx * ddx + ddy * ddy))) * flicker;
        }

        double wallLight = hit.Edge == null || hit.Darkness ? 0 : LightHere(hit.X, hit.Y, ox + dx * hit.Dist, oy + dy * hit.Dist);
        for (int y = 0; y < h; y++)
        {
            double py = y + 0.5;
            int color;
            if (py >= wallTop && py < wallBottom)
            {
                if (hit.Darkness || hit.Edge == null) continue;
                color = Wall(level, hit, (wallBottom - py) / (wallBottom - wallTop), wallLight, time);
            }
            else
            {
                double t = focal * 0.5 / Math.Abs(py - mid), px = ox + dx * t, pz = oy + dy * t;
                int cx = (int)Math.Floor(px), cy = (int)Math.Floor(pz);
                if (!level.Contains(cx, cy) || level[cx, cy].MagicDark) continue;
                double l = LightHere(cx, cy, px, pz);
                color = py > mid
                    ? Shade(Sample(slab, px - cx, pz - cy), 120, 112, 104, l)
                    : Shade(Sample(rough, px - cx, pz - cy), 92, 88, 88, l);
            }
            pixels[y * w + col] = color;
        }

        // The stonework above open doorways, farthest first.
        for (int i = path.Doorways.Count - 1; i >= 0; i--)
        {
            var d = path.Doorways[i];
            double top = mid - focal * 0.5 / d.Dist, scale = focal / d.Dist, bottom = top + scale * (1 - Level.DoorTop);
            double l = LightHere(d.X, d.Y, ox + dx * d.Dist, oy + dy * d.Dist);
            for (int y = Math.Max(0, (int)Math.Ceiling(top - 0.5)); y < h && y + 0.5 < bottom; y++)
                pixels[y * w + col] = Wall(level, d, 1 - (y + 0.5 - top) / scale, l, time);
        }
    }

    /// <summary>Colour of a point on a wall: u runs along it, z from floor (0) to ceiling (1).</summary>
    int Wall(Level level, in RayHit hit, double z, double light, double time)
    {
        var cell = level[hit.X, hit.Y];
        double u = hit.Side is Dir.North or Dir.East ? hit.U : 1 - hit.U;    // left to right as seen
        if (hit.Side is Dir.East or Dir.West) light *= 0.85;
        var edge = hit.Edge!;

        if (edge.LooksLikeDoor && u > Level.DoorLeft - 0.03 && u < Level.DoorRight + 0.03 && z < Level.DoorTop + 0.03)
        {
            bool frame = u < Level.DoorLeft || u > Level.DoorRight || z > Level.DoorTop;
            if (frame) return Shade(Sample(rough, u, z), 150, 140, 125, light);
            if (Math.Abs(z - 0.2) < 0.025 || Math.Abs(z - 0.62) < 0.025) return Shade(0.6f, 90, 92, 100, light);
            if ((u - 0.73) * (u - 0.73) + (z - 0.4) * (z - 0.4) < 0.0005) return Shade(1f, 200, 170, 90, light);
            return Shade(Sample(wood, u, z), 150, 98, 55, light);
        }
        if (edge.Kind == EdgeKind.Secret && z < Level.DoorTop && (Math.Abs(u - Level.DoorLeft) < 0.004 || Math.Abs(u - Level.DoorRight) < 0.004))
            return Shade(0.25f, 135, 128, 122, light);      // a hairline crack for sharp eyes

        if (cell.Stairs != 0 && cell.StairsSide == hit.Side && u > 0.18 && u < 0.82 && z < 0.85)
        {
            if (u < 0.22 || u > 0.78 || z > 0.81) return Shade(0.9f, 150, 145, 135, light);
            // Steps shrink into the distance, upward or downward.
            double v = z / 0.81;
            if (cell.Stairs > 0) v = 1 - v;
            double step = v * 7, part = step - Math.Floor(step);
            double fade = cell.Stairs > 0 ? 0.15 + 0.85 * (1 - v) : 1 - 0.75 * v;
            if (cell.Stairs > 0) fade = 0.1 + 0.9 * (1 - z / 0.81) * 0.9;
            return Shade((float)(fade * (part < 0.3 ? 1.0 : 0.55)), 150, 142, 130, light);
        }

        if (cell.Torches[(int)hit.Side] is { } torch)
        {
            double a = Math.Abs(u - 0.5);
            if (torch.Lit)
            {
                double sway = 0.008 * Math.Sin(time * 11 + z * 20), f = (z - 0.62) / 0.17;
                if (f is > 0 and < 1)
                {
                    double width = 0.045 * Math.Sqrt(f * 4 + 0.15) * (1 - f), off = Math.Abs(u - 0.5 - sway * f);
                    if (off < width * 0.5) return Rgb(255, 240, 170);
                    if (off < width) return Rgb(255, 165, 50);
                }
            }
            if (a < 0.014 && z is > 0.46 and < 0.63) return Shade(0.8f, 130, 85, 45, light + 0.1);
            if (a < 0.035 && z is > 0.50 and < 0.53) return Shade(0.8f, 110, 110, 120, light + 0.1);
        }
        return Shade(Sample(brick, u, 1 - z), 135, 128, 122, light);
    }

    static int Shade(float tone, int r, int g, int b, double light)
    {
        // Warm torchlight over a trace of cold ambient.
        double l = Math.Min(light, 1.5) * tone;
        return Rgb((int)(r * (l * 1.35 + 0.012)), (int)(g * (l * 1.08 + 0.014)), (int)(b * (l * 0.78 + 0.022)));
    }

    static int Rgb(int r, int g, int b) => Math.Min(r, 255) << 16 | Math.Min(g, 255) << 8 | Math.Min(b, 255);
}
