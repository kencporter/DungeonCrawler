namespace DungeonCrawler;

/// <summary>The trainers in town: paying for levels and spending the points, one character at a time.</summary>
sealed class TrainView(Game game)
{
    readonly Training training = new(game);
    int focus;

    public bool Key(Keys key, int member)
    {
        switch (key)
        {
            case Keys.Up: focus = (focus + PointsView.Rows - 1) % PointsView.Rows; return true;
            case Keys.Down: focus = (focus + 1) % PointsView.Rows; return true;
            case Keys.Left: training.Adjust(member, focus, -1); return true;
            case Keys.Right: training.Adjust(member, focus, 1); return true;
            case Keys.Enter: training.Train(member); return true;
            default: return false;
        }
    }

    /// <summary>Draws the trainers. The buttons along the top work by pressing their keys.</summary>
    public void Draw(Ui ui, RectangleF area, int member, Action<Keys> press)
    {
        var c = game.Party[member];
        float pad = ui.Pad, x = area.Left + pad, y = area.Top + pad, b = ui.Body.Height * 1.5f, width = area.Width - 2 * pad;
        ui.G.FillRectangle(ui.Panel, area);
        ui.Text("Training", ui.Title, ui.Gold, new RectangleF(x, y, width / 2, ui.Title.Height));
        ui.Text($"Gold: {game.Gold}", ui.Title, ui.Gold, new RectangleF(x + width / 2, y, width / 2 - b * 3 - pad, ui.Title.Height));
        ui.Button("Close", new RectangleF(area.Right - pad - b * 3, y, b * 3, b), () => press(Keys.T));
        y += ui.Title.Height + pad;

        float wide = (width - pad * (Party.Size - 1)) / Party.Size;
        for (int i = 0; i < Party.Size; i++)
        {
            int who = i;
            var each = game.Party[i];
            bool busy = training.Refusal(i) == null || each.CanSpend;
            ui.Button($"{i + 1}  {each.Name}, {(each.Dead ? "dead" : $"level {each.Level}")}{(busy ? " ●" : "")}", new RectangleF(x + i * (wide + pad), y, wide, b), () => press(Keys.D1 + who), true, i == member);
        }
        y += b + pad;

        string? refusal = training.Refusal(member);
        if (refusal == null) ui.Button($"Train {c.Name} to level {c.Level + 1} for {Training.Price(c)} gold (Enter)", new RectangleF(x, y, width, b), () => press(Keys.Enter), true, true);
        else ui.Text(refusal, ui.Body, ui.Faded, new RectangleF(x, y, width, b));
        y += b + pad;

        float bottom = area.Bottom - pad - ui.Body.Height * 2.6f, half = (width - pad) / 2;
        var left = RectangleF.FromLTRB(x, y, x + half, bottom);
        var right = RectangleF.FromLTRB(left.Right + pad, y, x + width, bottom);
        PointsView.Draw(ui, left, right, c, focus, i => focus = i, (row, by) => { focus = row; training.Adjust(member, row, by); }, (row, by) => training.Can(member, row, by));

        // What it all adds up to.
        float row = PointsView.RowHeight(ui, right), fy = left.Top + (Rules.Current.Attributes.Count + 1.5f) * row;
        var weapon = c.Hands(false).Main;
        foreach (var text in new[]
                 {
                     $"Health {c.MaxHp}, steps {c.Steps}", weapon == null ? "Bare hands" : $"{weapon.Name}: {c.DamageRange(weapon)} damage",
                     c.MaxMagic > 0 ? $"Magic {c.MaxMagic}. Spells: {string.Join(", ", c.Spells.Select(s => s.Name))}" : "",
                     c.CanSpend ? "" : c.AttributePointsLeft > 0 || c.SkillPointsLeft > 0 ? "Points left over are kept for next time." : ""
                 }.Where(t => t != ""))
        {
            if (fy + row > left.Bottom) break;
            ui.Text(text, ui.Body, ui.Ink, new RectangleF(left.Left + pad, fy, left.Width - 2 * pad, row));
            fy += row;
        }
        ui.G.DrawString(PointsView.About(c, focus), ui.Body, ui.Ink, new RectangleF(x, bottom + pad / 2, width, ui.Body.Height * 2.4f));
    }
}
