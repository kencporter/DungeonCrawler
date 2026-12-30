using System.Drawing.Drawing2D;

namespace DungeonCrawler;

/// <summary>Lays out the whole screen: view, auto-map, status and messages.</summary>
sealed class Screen
{
    readonly Renderer renderer = new();
    static readonly Color Back = Color.FromArgb(18, 17, 20), Panel = Color.FromArgb(30, 28, 33),
        Ink = Color.FromArgb(222, 214, 196), Faded = Color.FromArgb(140, 133, 122), Gold = Color.FromArgb(232, 178, 84);

    public void Draw(Graphics g, Size size, Game game, Camera cam, double time, bool bigMap)
    {
        g.Clear(Back);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int pad = Math.Max(8, size.Height / 80), side = Math.Clamp(size.Width / 4, 200, 460), log = Math.Max(90, size.Height / 6);
        var view = new Rectangle(pad, pad, size.Width - side - 3 * pad, size.Height - log - 3 * pad);
        var map = new Rectangle(view.Right + pad, pad, side, side);
        var status = Rectangle.FromLTRB(map.Left, map.Bottom + pad, map.Right, size.Height - pad);
        var messages = Rectangle.FromLTRB(pad, view.Bottom + pad, view.Right, size.Height - pad);
        if (view.Width < 50 || view.Height < 50) return;

        using var panel = new SolidBrush(Panel);
        using var font = new Font("Segoe UI", Math.Max(12, size.Height / 48f), GraphicsUnit.Pixel);
        using var bold = new Font(font, FontStyle.Bold);
        using var small = new Font("Segoe UI", Math.Max(11, size.Height / 60f), GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Ink);
        using var faded = new SolidBrush(Faded);
        using var gold = new SolidBrush(Gold);

        if (bigMap) DrawAllMaps(g, view, game, bold, gold, panel);
        else
        {
            int rw = Math.Min(view.Width, 1000), rh = Math.Max(1, rw * view.Height / view.Width);
            var image = renderer.Render(game, cam, rw, rh, time);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, view);
            g.PixelOffsetMode = PixelOffsetMode.Default;
        }

        g.FillRectangle(panel, map);
        DrawMap(g, Rectangle.Inflate(map, -pad, -pad), game, game.Depth);

        g.FillRectangle(panel, status);
        float y = status.Top + pad, x = status.Left + pad, line = font.Height * 1.15f;
        void Row(string text, Font f, Brush b) { g.DrawString(text, f, b, x, y); y += line * f.Size / font.Size; }
        Row($"Level {game.Depth + 1}: {game.Level.Name}", bold, gold);
        Row(game.Here.MagicDark ? "Facing: ???" : $"Facing: {game.Facing}", font, ink);
        Row($"Light: {game.LightName}", font, ink);
        Row($"Torch: {(game.Torches == 0 ? "none left" : $"{(game.TorchLit ? "lit" : "out")}, {game.TorchLeft} turns")}", font, ink);
        Row($"Torches: {game.Torches}     Turn: {game.Turns}", font, ink);
        y += pad;
        foreach (var help in new[] { "Up/Down or W/S   move", "Left/Right or Q/E   turn", "A/D   sidestep", "Space   use door or wall torch",
                     "F   search the wall ahead", "T   light or put out torch", "M   full map" })
            if (y + small.Height < status.Bottom) Row(help, small, faded);

        g.FillRectangle(panel, messages);
        int lines = Math.Max(1, (int)((messages.Height - pad) / line));
        var recent = game.Log.TakeLast(lines).ToList();
        for (int i = 0; i < recent.Count; i++)
            g.DrawString(recent[i], font, i == recent.Count - 1 ? ink : faded, messages.Left + pad, messages.Top + pad / 2f + i * line);
    }

    static void DrawAllMaps(Graphics g, Rectangle area, Game game, Font font, Brush gold, Brush panel)
    {
        g.FillRectangle(panel, area);
        var visited = Enumerable.Range(0, game.Levels.Count).Where(i => i == game.Depth || Seen(game.Levels[i])).ToList();
        int w = area.Width / visited.Count;
        for (int i = 0; i < visited.Count; i++)
        {
            var box = new Rectangle(area.Left + i * w, area.Top, w, area.Height);
            g.DrawString($"Level {visited[i] + 1}: {game.Levels[visited[i]].Name}", font, gold, box.Left + 16, box.Top + 10);
            box.Y += font.Height + 20; box.Height -= font.Height + 36;
            DrawMap(g, Rectangle.Inflate(box, -16, 0), game, visited[i]);
        }
    }

    static bool Seen(Level l)
    {
        for (int y = 0; y < l.Height; y++) for (int x = 0; x < l.Width; x++) if (l[x, y].Seen) return true;
        return false;
    }

    static void DrawMap(Graphics g, Rectangle area, Game game, int depth)
    {
        var level = game.Levels[depth];
        float s = Math.Min((float)area.Width / level.Width, (float)area.Height / level.Height);
        float ox = area.Left + (area.Width - s * level.Width) / 2, oy = area.Top + (area.Height - s * level.Height) / 2;
        using var seen = new SolidBrush(Color.FromArgb(58, 54, 60));
        using var walked = new SolidBrush(Color.FromArgb(82, 76, 80));
        using var wall = new Pen(Ink, Math.Max(1.5f, s / 12)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var door = new SolidBrush(Color.FromArgb(196, 122, 62));
        using var font = new Font("Segoe UI", Math.Max(8, s * 0.55f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var stairs = new SolidBrush(Color.FromArgb(130, 190, 235));
        using var flame = new SolidBrush(Gold);
        using var spent = new SolidBrush(Faded);
        using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        g.SmoothingMode = SmoothingMode.None;
        for (int y = 0; y < level.Height; y++)
            for (int x = 0; x < level.Width; x++)
                if (level[x, y].Seen) g.FillRectangle(level[x, y].Visited ? walked : seen, ox + x * s, oy + y * s, s + 0.5f, s + 0.5f);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int y = 0; y < level.Height; y++)
            for (int x = 0; x < level.Width; x++)
            {
                var c = level[x, y];
                float l = ox + x * s, t = oy + y * s, r = l + s, b = t + s, cx = l + s / 2, cy = t + s / 2;
                for (int d = 0; d < 4; d++)
                {
                    var e = c.Sides[d];
                    if (!e.Known || e.Kind == EdgeKind.Open) continue;
                    bool across = d is 0 or 2;
                    float ex = d == 1 ? r : l, ey = d == 2 ? b : t;
                    if (e.LooksLikeDoor && e.IsOpen)
                    {
                        if (across) { g.DrawLine(wall, l, ey, l + s * 0.2f, ey); g.DrawLine(wall, r - s * 0.2f, ey, r, ey); }
                        else { g.DrawLine(wall, ex, t, ex, t + s * 0.2f); g.DrawLine(wall, ex, b - s * 0.2f, ex, b); }
                        continue;
                    }
                    if (across) g.DrawLine(wall, l, ey, r, ey); else g.DrawLine(wall, ex, t, ex, b);
                    if (!e.LooksLikeDoor) continue;
                    if (across) g.FillRectangle(door, cx - s * 0.25f, ey - s * 0.12f, s * 0.5f, s * 0.24f);
                    else g.FillRectangle(door, ex - s * 0.12f, cy - s * 0.25f, s * 0.24f, s * 0.5f);
                }
                if (!c.Seen) continue;
                if (c.Stairs != 0) g.DrawString(c.Stairs > 0 ? "▼" : "▲", font, stairs, cx, cy, centre);
                for (int d = 0; d < 4; d++)
                    if (c.Torches[d] is { } torch)
                    {
                        float q = s * 0.1f, tx = cx + Dirs.Dx[d] * s * 0.36f, ty = cy + Dirs.Dy[d] * s * 0.36f;
                        g.FillEllipse(torch.Lit ? flame : spent, tx - q, ty - q, 2 * q, 2 * q);
                    }
            }

        if (depth != game.Depth || game.Here.MagicDark) return;
        float mx = ox + (game.X + 0.5f) * s, my = oy + (game.Y + 0.5f) * s;
        var state = g.Save();
        g.TranslateTransform(mx, my);
        g.RotateTransform((int)game.Facing * 90);
        using var marker = new SolidBrush(Color.FromArgb(240, 84, 70));
        g.FillPolygon(marker, [new PointF(0, -s * 0.34f), new PointF(s * 0.24f, s * 0.26f), new PointF(0, s * 0.12f), new PointF(-s * 0.24f, s * 0.26f)]);
        g.Restore(state);
    }
}
