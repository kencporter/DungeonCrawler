using System.Drawing.Drawing2D;

namespace DungeonCrawler;

/// <summary>The town above the dungeon: a picture of it, and what can be done there.</summary>
static class TownView
{
    const int W = 160, H = 100;
    static readonly Bitmap scene = Paint();

    /// <summary>Draws the town. Each button works by pressing its key.</summary>
    public static void Draw(Ui ui, Rectangle area, Game game, double time, Action<Keys> press)
    {
        var g = ui.G;
        var (mode, offset) = (g.InterpolationMode, g.PixelOffsetMode);
        (g.InterpolationMode, g.PixelOffsetMode) = (InterpolationMode.NearestNeighbor, PixelOffsetMode.Half);
        g.DrawImage(scene, area);
        (g.InterpolationMode, g.PixelOffsetMode) = (mode, offset);

        // The torches beside the way down.
        float sx = area.Width / (float)W, sy = area.Height / (float)H;
        foreach (int x in new[] { 120, 146 })
        {
            float tall = 5 + (float)Math.Sin(time * 9 + x);
            g.FillRectangle(Brushes.Orange, area.X + (x - 1) * sx, area.Y + (60 - tall) * sy, 4 * sx, tall * sy);
            g.FillRectangle(Brushes.LemonChiffon, area.X + x * sx, area.Y + (60 - tall * 0.6f) * sy, 2 * sx, tall * 0.6f * sy);
        }

        float pad = ui.Pad, high = ui.Body.Height * 2;
        ui.Text("Town", ui.Title, ui.Gold, new RectangleF(area.X + pad, area.Y + pad, area.Width - 2 * pad, ui.Title.Height));
        if (game.SpellsToChoose() is { } reminder) ui.Text(reminder, ui.Bold, ui.Gold, new RectangleF(area.X + pad, area.Y + pad + ui.Title.Height, area.Width - 2 * pad, ui.Bold.Height));
        var orders = new (string Text, Keys Key, bool Enabled)[]
        {
            ("R  Rest", Keys.R, true), ("V  Revive", Keys.V, game.Party.Any(c => c.Dead)), ("B  Shop", Keys.B, true), (game.Party.Any(c => c.Level < game.LevelEarned || c.CanLearn) ? "T  Train ●" : "T  Train", Keys.T, true), ("Esc  Menu", Keys.Escape, true), ("Enter  Dungeon", Keys.Enter, true)
        };
        float wide = (area.Width - (orders.Length + 1) * pad) / orders.Length;
        for (int i = 0; i < orders.Length; i++)
        {
            var (text, key, enabled) = orders[i];
            ui.Button(text, new RectangleF(area.X + pad + i * (wide + pad), area.Bottom - pad - high, wide, high), () => press(key), enabled);
        }
    }

    static int Mix(int a, int b, double t)
    {
        int Part(int shift) => (int)((a >> shift & 255) * (1 - t) + (b >> shift & 255) * t) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    /// <summary>Paints the town at dusk, small, so it scales up in the same chunky style as the monsters.</summary>
    static Bitmap Paint()
    {
        var picture = new Bitmap(W, H);
        using var g = Graphics.FromImage(picture);
        var random = new Random(5);
        static Color Solid(int c) => Color.FromArgb(255, Color.FromArgb(c));
        void Box(int x, int y, int w, int h, int c) { using var b = new SolidBrush(Solid(c)); g.FillRectangle(b, x, y, w, h); }
        void Disc(int x, int y, int w, int h, int c)
        {
            for (int i = 0; i < h; i++) { double v = (2 * i + 1.0) / h - 1; int half = (int)Math.Round(w / 2.0 * Math.Sqrt(1 - v * v)); Box(x + w / 2 - half, y + i, 2 * half, 1, c); }
        }
        void Roof(int x, int y, int w, int h, int c) { for (int i = 0; i < h; i++) { int inset = (h - 1 - i) * w / (2 * h); Box(x + inset, y + i, w - 2 * inset, 1, i % 3 == 2 ? Mix(c, 0, 0.25) : c); } }
        void Window(int x, int y) { Box(x, y, 6, 6, 0xFFA834); Box(x + 1, y + 1, 4, 4, 0xFFE68A); Box(x + 3, y, 1, 6, 0x4A3322); Box(x, y + 3, 6, 1, 0x4A3322); }
        int Sky(int y) => Mix(0x12142A, 0x7A4650, Math.Pow(y / 70.0, 2));

        for (int y = 0; y < 80; y += 5) Box(0, y, W, 5, Sky(Math.Min(y, 70)));
        for (int i = 0; i < 45; i++) Box(random.Next(W), random.Next(36), 1, 1, i % 4 == 0 ? 0xE4DEC8 : 0x8C8A98);
        Disc(124, 7, 14, 14, 0xE4DEC8);
        Disc(120, 5, 14, 14, Sky(10));
        for (int x = 0; x < W; x++) { int y = 52 - (int)(5 * Math.Sin(x * 0.05) + 3 * Math.Sin(x * 0.13 + 2)); Box(x, y, 1, 80 - y, 0x2A2238); }

        // Houses further off.
        foreach (var (x, y, w) in new[] { (0, 58, 12), (50, 56, 14), (86, 54, 14), (106, 58, 14), (148, 57, 12) })
        {
            Box(x, y, w, 80 - y, 0x1F1A2A);
            Roof(x - 2, y - 7, w + 4, 7, 0x18141F);
            Box(x + w / 2, y + 5, 2, 3, 0xC98A3A);
        }

        // The street.
        Box(0, 78, W, H - 78, 0x2A2522);
        for (int y = 79; y < H; y += 3) for (int x = y / 3 % 2 * -3; x < W; x += 6) Box(x, y, 5, 2, Mix(0x3A322D, 0x55493E, random.NextDouble()));

        // The inn, where the party rests.
        Box(40, 30, 5, 12, 0x54483E);
        Box(8, 50, 42, 29, 0x9A7852);
        foreach (int x in new[] { 8, 21, 35, 48 }) Box(x, 50, 2, 29, 0x4A3322);
        foreach (int y in new[] { 50, 63 }) Box(8, y, 42, 2, 0x4A3322);
        Roof(3, 34, 52, 16, 0x7A342C);
        Window(12, 55); Window(25, 55); Window(40, 55); Window(12, 69); Window(40, 69);
        Box(25, 67, 8, 12, 0x3A2415); Box(31, 73, 1, 1, 0xE8B254);
        Box(50, 60, 8, 1, 0x4A3322); Box(53, 61, 6, 5, 0x9A6A36); Box(54, 62, 4, 3, 0xE8B254);

        // The temple, where the dead are brought back.
        Box(73, 24, 4, 12, 0x8B8F99);
        Disc(71, 16, 8, 8, 0xE8B254); Disc(73, 18, 4, 4, 0xFFE68A);
        Box(62, 46, 26, 33, 0x8B8F99);
        Roof(58, 34, 34, 12, 0x4C5566);
        foreach (int x in new[] { 63, 69, 79, 85 }) Box(x, 47, 2, 32, 0xB6BCC6);
        Disc(71, 49, 8, 8, 0x4C5566); Disc(72, 50, 6, 6, 0xFFE68A);
        Box(71, 65, 8, 14, 0x2B2530); Box(75, 65, 1, 14, 0x4A3322);

        // The shop.
        Box(94, 58, 18, 21, 0x6A5440);
        Roof(91, 48, 24, 10, 0x46553F);
        for (int x = 94; x < 112; x += 3) Box(x, 58, 3, 4, x % 2 == 0 ? 0xB6BCC6 : 0x5C7A4E);
        Window(96, 65);
        Box(104, 66, 6, 13, 0x3A2415); Box(108, 72, 1, 1, 0xE8B254);

        // The way down.
        Box(116, 48, 36, 31, 0x6C665F);
        for (int y = 48; y < 79; y += 4) { Box(116, y, 36, 1, 0x4D4843); for (int x = 116 + y / 4 % 2 * 4; x < 152; x += 8) Box(x, y, 1, 4, 0x4D4843); }
        Roof(114, 42, 40, 6, 0x57524C);
        Disc(125, 51, 18, 16, 0x8A837A); Box(125, 59, 18, 20, 0x8A837A);
        Disc(127, 53, 14, 14, 0x0A090C); Box(127, 60, 14, 19, 0x0A090C);
        Box(128, 76, 12, 2, 0x6A625A); Box(129, 72, 10, 2, 0x453F3A); Box(130, 68, 8, 2, 0x272320);
        foreach (int x in new[] { 120, 146 }) Box(x, 60, 2, 8, 0x9A6A36);
        return picture;
    }
}
