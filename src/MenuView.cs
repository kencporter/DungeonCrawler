namespace DungeonCrawler;

/// <summary>The menu that Esc brings up, over whatever was on screen.</summary>
static class MenuView
{
    /// <param name="saved">When the game was last saved, or null if it never was.</param>
    /// <param name="sure">Whether loading has been chosen once, and needs choosing again.</param>
    public static void Draw(Ui ui, bool fighting, DateTime? saved, bool sure, string notice, Action<Keys> press)
    {
        float w = ui.Size.Width, h = ui.Size.Height, pad = ui.Pad, bw = ui.Body.Size * 24, bh = ui.Body.Height * 2, line = ui.Small.Height * 1.3f;
        using var shade = new SolidBrush(Color.FromArgb(170, 10, 9, 12));
        ui.G.FillRectangle(shade, 0, 0, w, h);
        ui.Spot(new RectangleF(0, 0, w, h), () => { });     // nothing underneath can be clicked

        var orders = new (string Text, Keys Key, bool Enabled, bool Chosen)[]
        {
            ("Back to the game (Esc)", Keys.Escape, true, false),
            ("Save (S)", Keys.S, !fighting, false),
            (sure ? "Yes, load it (L)" : "Load the last save (L)", Keys.L, saved != null, sure),
            ("Save and go to the title screen (T)", Keys.T, true, false)
        };
        float wide = bw + pad * 6, tall = ui.Title.Height + orders.Length * (bh + pad) + line * 2 + pad * 4, x = (w - wide) / 2, y = (h - tall) / 2;
        ui.G.FillRectangle(ui.Panel, x, y, wide, tall);
        ui.Centre("Menu", ui.Title, ui.Gold, new RectangleF(x, y + pad, wide, ui.Title.Height));
        y += ui.Title.Height + pad * 2;
        foreach (var (text, key, enabled, chosen) in orders)
        {
            ui.Button(text, new RectangleF((w - bw) / 2, y, bw, bh), () => press(key), enabled, chosen);
            y += bh + pad;
        }
        string when = saved is not { } t ? "Not saved yet." : $"Last saved {(t.Date == DateTime.Today ? "today" : t.ToString("d MMMM"))} at {t:t}.";
        ui.Centre(notice != "" ? notice : sure ? "Everything since the last save will be lost." : when, ui.Small, notice != "" || sure ? ui.Red : ui.Faded, new RectangleF(x, y, wide, line));
        if (fighting) ui.Centre("You can't save in a fight. Leaving takes you back to just before it.", ui.Small, ui.Faded, new RectangleF(x, y + line, wide, line));
    }
}
