namespace DungeonCrawler;

/// <summary>Starting a new game: play the ready-made party right away, or create one.</summary>
static class StartScreen
{
    public static void Draw(Ui ui, bool replacing, Action ready, Action create, Action back)
    {
        ui.G.Clear(Ui.BackColor);
        float pad = ui.Pad, w = ui.Size.Width, h = ui.Size.Height, line = ui.Body.Height * 1.3f, bh = ui.Body.Height * 2, bw = ui.Body.Size * 20, y = pad * 2;
        ui.Centre("Who will brave the dungeon?", ui.Title, ui.Gold, new RectangleF(0, y, w, ui.Title.Height));
        y += ui.Title.Height + pad * 2;

        var party = Party.ReadyMade();
        float left = Math.Max(pad * 2, (w - ui.Body.Size * 62) / 2), width = w - 2 * left, footer = bh + pad * 2;
        float card = Math.Min(ui.Body.Height * 4.2f, (h - y - footer - line * 3 - bh * 2 - pad * 8) / Party.Size), create1 = line + bh + pad * 2;
        var panel = new RectangleF(left, y, width, pad * 2 + line * 1.2f + card * Party.Size + bh + pad);
        ui.G.FillRectangle(ui.Panel, panel);
        ui.Text("The ready-made party", ui.Bold, ui.Gold, new RectangleF(left + pad, y + pad / 2, width, line));
        y += pad / 2 + line * 1.2f;
        for (int i = 0; i < party.Count; i++, y += card)
        {
            var c = party[i];
            float picture = Math.Min(card * 0.92f, ui.Body.Height * 3.6f), x = left + pad * 2 + picture, room = left + width - pad - x, small = ui.Small.Height * 1.1f;
            Sprite.Of(c, false).Draw(ui.G, new RectangleF(left + pad, y, picture, picture));
            float ty = y + (card - ui.Bold.Height * 1.1f - small * 2) / 2;
            ui.Text(c.Name, ui.Bold, ui.Ink, new RectangleF(x, ty, room, ui.Bold.Height));
            ty += ui.Bold.Height * 1.1f;
            ui.Text(Rules.Current.ReadyMade[i].About, ui.Small, ui.Ink, new RectangleF(x, ty, room, small));
            var spells = c.Spells.Select(s => s.Name).ToList();
            ui.Text($"{string.Join(", ", new[] { $"{c.MaxHp} health", c.Weapon, c.Shield }.OfType<string>())}{(spells.Count == 0 ? "" : $". Spells: {string.Join(", ", spells)}")}",
                ui.Small, ui.Faded, new RectangleF(x, ty + small, room, small));
        }
        ui.Button("Play with this party (Enter)", new RectangleF((w - bw) / 2, panel.Bottom - bh - pad, bw, bh), ready);

        y = panel.Bottom + pad;
        ui.G.FillRectangle(ui.Panel, new RectangleF(left, y, width, create1 + pad));
        ui.Centre("Or choose every name, attribute and skill yourself.", ui.Body, ui.Ink, new RectangleF(left, y + pad / 2, width, line));
        ui.Button("Create your own party (C)", new RectangleF((w - bw) / 2, y + pad / 2 + line + pad / 2, bw, bh), create);

        ui.Button("Back (Esc)", new RectangleF(left, h - bh - pad, ui.Body.Size * 9, bh), back);
        if (replacing) ui.Text("This replaces your saved game. The old one is kept as a backup.", ui.Small, ui.Faded, new RectangleF(left + ui.Body.Size * 9 + pad, h - bh - pad, width - ui.Body.Size * 9 - pad, bh));
    }
}
