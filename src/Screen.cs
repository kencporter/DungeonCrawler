using System.Drawing.Drawing2D;

namespace DungeonCrawler;

enum Overlay { None, Map, Sheet, Log, Shop, Train, Menu }

/// <summary>Lays out the exploring screen: view, auto-map, status, messages and the party.</summary>
sealed class Screen
{
    readonly Renderer renderer = new();
    int scroll, said = -1;      // how many messages back the full log is showing
    static readonly Color Ink = Ui.InkColor, Faded = Ui.FadedColor, Gold = Ui.GoldColor;

    /// <summary>Just the first-person view, filling an area.</summary>
    public void DrawView(Graphics g, Rectangle area, Game game, Camera cam, double time)
    {
        int rw = Math.Min(area.Width, 1000), rh = Math.Max(1, rw * area.Height / area.Width);
        var image = renderer.Render(game, cam, rw, rh, time);
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(image, area);
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    public void Draw(Ui ui, Game game, Camera cam, double time, Overlay overlay, int member, Action<int> showSheet, BattleView? battle = null, Action? showLog = null, Action<Keys>? press = null, Action<int, int>? march = null, TrainView? train = null)
    {
        var g = ui.G;
        g.Clear(Ui.BackColor);
        int pad = ui.Pad, w = ui.Size.Width, h = ui.Size.Height, side = Math.Max(200, Math.Min(w / 4, h * 2 / 5));
        int cards = (int)(ui.Bold.Height + ui.Small.Height * 2.3f + pad * 3), log = (int)(ui.Body.Height * 3.3f + pad);
        var view = Rectangle.FromLTRB(pad, pad, w - side - 2 * pad, h - cards - log - 3 * pad);
        if (view.Width < 50 || view.Height < 50) return;
        side = Math.Min(side, view.Height);
        var map = new Rectangle(view.Right + pad, pad, w - view.Right - 2 * pad, side);
        var status = Rectangle.FromLTRB(map.Left, map.Bottom + pad, map.Right, h - cards - 2 * pad);
        var messages = Rectangle.FromLTRB(pad, view.Bottom + pad, view.Right, status.Bottom);

        if (game.Said != said) (said, scroll) = (game.Said, 0);
        if (overlay == Overlay.Map) DrawAllMaps(g, view, game, ui.Bold, ui.Gold, ui.Panel);
        else if (overlay == Overlay.Sheet) SheetView.Draw(ui, Rectangle.FromLTRB(view.Left, view.Top, view.Right, messages.Bottom), game, member, showSheet);
        else if (overlay == Overlay.Log) DrawLog(ui, Rectangle.FromLTRB(view.Left, view.Top, view.Right, messages.Bottom), game, "Messages   (mouse wheel scrolls, L closes)");
        else if (overlay == Overlay.Train) train?.Draw(ui, Rectangle.FromLTRB(view.Left, view.Top, view.Right, messages.Bottom), member, press ?? (_ => { }));
        else if (overlay == Overlay.Shop) ShopView.Draw(ui, view, game, member, press ?? (_ => { }));
        else if (battle != null) battle.Draw(ui, view, time);
        else if (game.InTown) TownView.Draw(ui, view, game, time, press ?? (_ => { }));
        else
        {
            DrawView(g, view, game, cam, time);
            var choices = new List<(string Text, Keys Key)>();
            if (game.InRange is { } target) choices.Add(($"G   Attack from here{(target.Hunting ? "" : ", before they notice you")}", Keys.G));
            if (game.Hidden) choices.Add(("H   Keep hiding (move to stop)", Keys.H));
            else if (game.Level.Packs.Any(p => p.Visible) && game.Level.Packs.All(p => !p.Visible || !p.Hunting)) choices.Add(("H   Hide", Keys.H));
            float high = ui.Body.Height * 1.8f, room = (view.Width - pad) / (float)Math.Max(1, choices.Count) - pad, left = view.Left + pad;
            foreach (var (text, key) in choices)
            {
                float wide = Math.Min(room, ui.Body.Size * 27);
                ui.Button(text, new RectangleF(choices.Count == 1 ? view.Left + (view.Width - wide) / 2 : left + (room - wide) / 2, view.Bottom - high - pad, wide, high), () => press?.Invoke(key));
                left += room + pad;
            }
        }

        if (battle != null)
        {
            // A fight needs its messages more than the map.
            DrawLog(ui, Rectangle.FromLTRB(map.Left, map.Top, map.Right, status.Bottom), game, "Battle log");
            float bw = ui.Body.Size * 9.5f, bh = ui.Bold.Height * 1.2f;
            ui.Button($"Pace: {BattleView.PaceName} (P)", new RectangleF(map.Right - pad / 2f - bw, map.Top + pad / 2f, bw, bh), BattleView.NextPace);
        }
        else DrawStatus(ui, game, map, status, overlay);

        if (overlay is not (Overlay.Sheet or Overlay.Log or Overlay.Train))
        {
            g.FillRectangle(ui.Panel, messages);
            for (int i = 0; i < 3; i++)
            {
                var row = new RectangleF(messages.Left + pad, messages.Top + pad / 2f + i * ui.Body.Height * 1.1f, messages.Width - 2 * pad, ui.Body.Height);
                if (battle != null) ui.Text(BattleHelp[i], ui.Small, ui.Faded, row);
                else if (game.Log.Count - Math.Min(3, game.Log.Count) + i is var n && n < game.Log.Count) ui.Text(game.Log[n].Text, ui.Body, n == game.Log.Count - 1 ? ui.Ink : ui.Faded, row);
            }
            if (battle == null && showLog != null) ui.Spot(messages, showLog);
        }

        float cw = (w - pad * (Party.Size + 1f)) / Party.Size;
        for (int i = 0; i < game.Party.Count; i++)
            Card(ui, new RectangleF(pad + i * (cw + pad), h - cards - pad, cw, cards), game, i, battle != null ? i == battle.ActiveHero : overlay == Overlay.Sheet && i == member, showSheet, battle == null ? march ?? ((_, _) => { }) : null);
    }

    static readonly string[] BattleHelp =
    [
        "Arrows  step      F  attack, F again to confirm      1-6  cast, 0  more spells      Space  end turn",
        "B  brace behind a shield      R  run: move again, no action      H  help the fallen      Esc  menu",
        "Gold tiles  escape      Mouse  point for odds, click to act, wheel scrolls the log      P  pace"
    ];

    /// <summary>Scrolls the full log, by messages.</summary>
    public void Scroll(int by, Game game) => scroll = Math.Clamp(scroll + by, 0, Math.Max(0, game.Log.Count - 1));

    /// <summary>As many messages as fit, wrapped, with the newest at the bottom.</summary>
    void DrawLog(Ui ui, Rectangle area, Game game, string title)
    {
        var g = ui.G;
        int pad = ui.Pad;
        g.FillRectangle(ui.Panel, area);
        ui.Text(title, ui.Bold, ui.Gold, new RectangleF(area.Left + pad, area.Top + pad / 2f, area.Width - 2 * pad, ui.Bold.Height * 1.2f));
        float top = area.Top + pad + ui.Bold.Height * 1.2f, y = area.Bottom - pad / 2f, width = area.Width - 2 * pad;
        using var foe = new SolidBrush(Color.FromArgb(236, 140, 122));
        for (int i = game.Log.Count - 1 - scroll; i >= 0; i--)
        {
            var (text, tone) = game.Log[i];
            float height = g.MeasureString(text, ui.Body, (int)width).Height;
            if ((y -= height) < top) break;
            g.DrawString(text, ui.Body, tone switch { Tone.Heading => ui.Gold, Tone.Foe => foe, Tone.Party => ui.Ink, _ => ui.Faded }, new RectangleF(area.Left + pad, y, width, height + 1));
        }
    }

    static void DrawStatus(Ui ui, Game game, Rectangle map, Rectangle status, Overlay overlay)
    {
        var g = ui.G;
        int pad = ui.Pad;
        g.FillRectangle(ui.Panel, map);
        DrawMap(g, Rectangle.Inflate(map, -pad, -pad), game, game.Depth);

        g.FillRectangle(ui.Panel, status);
        float y = status.Top + pad / 2f;
        void Row(string text, Font f, Brush b)
        {
            if (y + f.Height > status.Bottom) return;
            ui.Text(text, f, b, new RectangleF(status.Left + pad, y, status.Width - 2 * pad, f.Height));
            y += f.Height * 1.08f;
        }
        if (game.InTown) Row("Town", ui.Bold, ui.Gold);
        else
        {
            Row($"Level {game.Depth + 1}: {game.Level.Name}", ui.Bold, ui.Gold);
            Row(game.Here.MagicDark ? $"Facing: ???     Turn: {game.Turns}" : $"Facing: {game.Facing}     Turn: {game.Turns}", ui.Body, ui.Ink);
            Row($"Light: {game.LightName}{(game.LanternBearer is { } glowing ? $"     Lantern: {glowing.Lantern} turns" : "")}{(game.Hidden ? "     Hiding" : "")}", ui.Body, ui.Ink);
        }
        Row($"Torches: {game.Torches}     Gold: {game.Gold}", ui.Body, ui.Ink);
        var steps = Rules.Current.Leveling.Xp;
        bool train = game.Party.Any(c => c.Level < game.LevelEarned);
        Row(train ? $"XP: {game.Xp}     Ready for level {game.LevelEarned}" : game.LevelEarned > steps.Length ? $"XP: {game.Xp}" : $"XP: {game.Xp} of {steps[game.LevelEarned - 1]} for level {game.LevelEarned + 1}", ui.Body, train ? ui.Gold : ui.Ink);
        y += pad / 2f;
        foreach (var help in overlay == Overlay.Shop ? ["Mouse   click to buy or sell", "1-4   choose who is shopping", "C   character sheet", "B   leave the shop", "In the dungeon, T lights a torch"]
                 : overlay == Overlay.Train ? ["Up/Down   choose what to learn", "Left/Right   take back or spend a point", "S   spells or skills", "Enter   train for the next level", "1-4   choose who is training", "T   leave the trainers"]
                 : game.InTown ? ["R   rest and restock torches", "V   revive the dead", "B   shop     T   train", "Enter   back to the dungeon", "1-4   pass the torch", "C   character sheet", "M   full map     L   all messages", "Esc   menu, save and load"]
                 : new[] { "Arrows or W/S, Q/E   move, turn", "A/D   sidestep", "Space   use door or wall torch", "F   search the wall ahead",
                     "T   light or put out torch", "1-4   pass the torch", "X   wait a turn     H   hide", "C   character sheet", "M   full map     L   all messages", "Esc   menu, save and load" })
            Row(help, ui.Small, ui.Faded);
    }

    static void Card(Ui ui, RectangleF area, Game game, int i, bool chosen, Action<int> showSheet, Action<int, int>? march)
    {
        var c = game.Party[i];
        bool torch = game.HoldsTorch(i);
        float pad = ui.Pad, x = area.X + pad, y = area.Y + pad, w = area.Width - 2 * pad;
        ui.G.FillRectangle(ui.Panel, area);
        if (chosen || torch) using (var pen = new Pen(chosen ? Ui.InkColor : Ui.GoldColor, 2)) ui.G.DrawRectangle(pen, area.X, area.Y, area.Width, area.Height);
        ui.Text($"{i + 1}  {c.Name}", ui.Bold, ui.Ink, new RectangleF(x, y, w * 0.68f, ui.Bold.Height));
        ui.Text(c.Dead ? "Dead" : c.Hp <= 0 ? "Down" : $"{c.Hp}/{c.MaxHp}", ui.Body, c.Hp * 4 <= c.MaxHp ? ui.Red : ui.Ink, new RectangleF(x + w * 0.72f, y, w * 0.28f, ui.Bold.Height));
        y += ui.Bold.Height + pad / 4;
        ui.Bar(new RectangleF(x, y, w, pad * 0.6f), (double)c.Hp / c.MaxHp, ui.Red);
        if (c.AllCasts > 0)
        {
            using var blue = new SolidBrush(Color.FromArgb(86, 128, 214));
            ui.Bar(new RectangleF(x, y + pad * 0.65f, w, pad * 0.3f), (double)c.AllCastsLeft / c.AllCasts, blue);
        }
        y += pad;
        var (main, off) = c.Hands(torch);
        // Beside what they hold: their place in the marching order, which can't change during a fight.
        float row = ui.Small.Height * 1.1f, arrow = ui.Small.Height * 1.25f, order = march == null ? 0 : arrow * 2 + pad / 2;
        ui.Text(main?.Name ?? "Empty hand", ui.Small, ui.Faded, new RectangleF(x, y, w - order, ui.Small.Height));
        ui.Text(torch ? $"Torch, {game.TorchLeft} turns" : main is { TwoHanded: true } ? "(both hands)" : off?.Name ?? "Empty hand",
            ui.Small, torch ? ui.Gold : ui.Faded, new RectangleF(x, y + row, w - order, ui.Small.Height));
        ui.Spot(area, () => showSheet(i));
        if (march == null) return;
        float left = area.Right - pad - arrow * 2;
        ui.Centre(i < Party.FrontRow ? "Front" : "Back", ui.Small, i < Party.FrontRow ? ui.Ink : ui.Faded, new RectangleF(left - pad, y, arrow * 2 + 2 * pad, ui.Small.Height));
        ui.Button("◂", new RectangleF(left, y + row, arrow - 1, ui.Small.Height * 1.15f), () => march(i, -1), i > 0);
        ui.Button("▸", new RectangleF(left + arrow + 1, y + row, arrow - 1, ui.Small.Height * 1.15f), () => march(i, 1), i < game.Party.Count - 1);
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

        if (game.InTown) return;
        if (depth == game.Depth)
            foreach (var p in level.Packs.Where(p => p.Visible || p.Heard))
            {
                float px = ox + (p.X + 0.5f) * s, py = oy + (p.Y + 0.5f) * s;
                using var danger = new SolidBrush(Color.FromArgb(226, 74, 58));
                if (p.Visible) g.FillEllipse(danger, px - s * 0.24f, py - s * 0.24f, s * 0.48f, s * 0.48f);
                else if (!game.Here.MagicDark && p.Detail >= Hearing.Direction)
                    g.DrawString(p.Detail == Hearing.Exact ? $"{p.Members.Count}" : "?", font, danger, px, py, centre);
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
