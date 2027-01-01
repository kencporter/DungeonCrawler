namespace DungeonCrawler;

/// <summary>The shop in town: what one character can buy, and what they can sell.</summary>
static class ShopView
{
    /// <summary>Draws the shop. The buttons along the top work by pressing their keys.</summary>
    public static void Draw(Ui ui, Rectangle area, Game game, int member, Action<Keys> press)
    {
        var r = Rules.Current;
        var c = game.Party[member];
        float pad = ui.Pad, x = area.Left + pad * 1.5f, y = area.Top + pad, b = ui.Body.Height * 1.5f, column = (area.Width - pad * 5) / 2;
        ui.G.FillRectangle(ui.Panel, area);
        ui.Text("Shop", ui.Title, ui.Gold, new RectangleF(x, y, column, ui.Title.Height));
        ui.Text($"Gold: {game.Gold}", ui.Title, ui.Gold, new RectangleF(x + column + pad * 2, y, column - b * 3 - pad, ui.Title.Height));
        ui.Button("Close", new RectangleF(area.Right - pad - b * 3, y, b * 3, b), () => press(Keys.B));
        y += ui.Title.Height + pad;

        float wide = (area.Width - pad * 6) / Party.Size;
        for (int i = 0; i < Party.Size; i++)
        {
            int who = i;
            ui.Button($"{i + 1}  {game.Party[i].Name}", new RectangleF(x + i * (wide + pad), y, wide, b), () => press(Keys.D1 + who), true, i == member);
        }
        y += b + pad;

        // What they can use well comes first, then what they would be clumsy with.
        var wares = r.Items.Where(i => i.Price > 0 && !c.Pack.Contains(i.Name)).OrderBy(i => c.Shortfall(i) > 0).ToList();
        var goods = c.Pack.Select(r.Item).OfType<Item>().Where(i => i.Price > 0).ToList();
        float top = y, line = Math.Min(ui.Body.Height * 1.4f, (area.Bottom - pad - top) / (Math.Max(wares.Count + 1, goods.Count) + 1));

        void Row(string text, string price, Action act, bool enabled, bool clumsy = false)
        {
            var spot = new RectangleF(x, y, column, line - 2);
            if (enabled) { ui.G.FillRectangle(ui.Raised, spot); ui.Spot(spot, act); }
            ui.Text(text, ui.Body, !enabled ? ui.Dim : clumsy ? ui.Red : ui.Ink, new RectangleF(x, y, column * 0.8f, line - 2));
            ui.Text(price, ui.Bold, enabled ? ui.Gold : ui.Dim, new RectangleF(x + column * 0.8f, y, column * 0.2f, line - 2));
            y += line;
        }

        ui.Text($"{c.Name} can buy", ui.Bold, ui.Gold, new RectangleF(x, y, column, line));
        y += line;
        Row($"Torch (the party has {game.Torches})", r.TorchPrice.ToString(), game.BuyTorch, game.Gold >= r.TorchPrice);
        foreach (var item in wares)
            Row($"{item.Name} ({(c.Shortfall(item) > 0 ? "needs " : "")}{c.Describe(item)})", item.Price.ToString(), () => game.Buy(member, item), game.Gold >= item.Price, c.Shortfall(item) > 0);

        x += column + pad * 2;
        y = top;
        ui.Text($"{c.Name} can sell", ui.Bold, ui.Gold, new RectangleF(x, y, column, line));
        y += line;
        foreach (var item in goods)
            Row($"{item.Name} ({item.Detail}){(c.Uses(item) ? " - in use" : "")}", item.SellPrice.ToString(), () => game.Sell(member, item), true);
    }
}
