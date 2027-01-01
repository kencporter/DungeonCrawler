namespace DungeonCrawler;

/// <summary>The trainers in town: paying for levels and spending the points, one character at a time.</summary>
sealed class TrainView(Game game)
{
    readonly Training training = new(game);
    int focus, spellFocus;
    bool spells;            // the right side shows spells instead of skills

    /// <summary>Everything their schools have opened, known or not.</summary>
    static List<Spell> Open(Character c) => Rules.Current.Spells.Where(c.Opened).ToList();

    public bool Key(Keys key, int member)
    {
        if (key == Keys.S) { spells = !spells; return true; }
        var open = Open(game.Party[member]);
        if (spells && open.Count > 0 && key is Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            spellFocus = Math.Min(spellFocus, open.Count - 1);
            var s = open[spellFocus];
            if (key == Keys.Up) spellFocus = (spellFocus + open.Count - 1) % open.Count;
            else if (key == Keys.Down) spellFocus = (spellFocus + 1) % open.Count;
            else if (game.Party[member].Learned.Contains(s.Name) == (key == Keys.Left)) training.Switch(member, s);
            return true;
        }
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
            bool busy = training.Refusal(i) == null || each.CanSpend || each.CanLearn;
            ui.Button($"{i + 1}  {each.Name}, {(each.Dead ? "dead" : $"level {each.Level}")}{(busy ? " ●" : "")}", new RectangleF(x + i * (wide + pad), y, wide, b), () => press(Keys.D1 + who), true, i == member);
        }
        y += b + pad;

        string? refusal = training.Refusal(member);
        float side = (width - pad) / 2;
        if (refusal == null) ui.Button($"Train {c.Name} to level {c.Level + 1} for {Training.Price(c)} gold (Enter)", new RectangleF(x, y, side, b), () => press(Keys.Enter), true, true);
        else ui.Text(refusal, ui.Body, ui.Faded, new RectangleF(x, y, side, b));
        ui.Button(spells ? "Show skills (S)" : $"Show spells (S){(c.CanLearn ? " ●" : "")}", new RectangleF(x + side + pad, y, side, b), () => press(Keys.S));
        y += b + pad;

        float bottom = area.Bottom - pad - ui.Body.Height * 2.6f, half = (width - pad) / 2;
        var left = RectangleF.FromLTRB(x, y, x + half, bottom);
        var right = RectangleF.FromLTRB(left.Right + pad, y, x + width, bottom);
        PointsView.Draw(ui, left, right, c, focus, i => focus = i, (row, by) => { focus = row; training.Adjust(member, row, by); }, (row, by) => training.Can(member, row, by), !spells);
        var open = Open(c);
        if (spells)
        {
            spellFocus = Math.Clamp(spellFocus, 0, Math.Max(0, open.Count - 1));
            string swaps = c.SpellChanges > 0 ? $"{c.SpellChanges} free swap{(c.SpellChanges == 1 ? "" : "s")}" : $"swaps cost {Rules.Current.Leveling.SpellChangeGold} gold";
            if (open.Count == 0) ui.G.DrawString("No spells yet. A rank in Elemental, Arcane, Restoration, Warding or Hexes opens the first ones.", ui.Body, ui.Faded, RectangleF.Inflate(right, -pad, -pad));
            else PointsView.DrawSpells(ui, right, Math.Min(ui.Body.Height * 1.32f, (right.Height - pad) / (open.Count + 1)), $"{c.SpellPicks} to choose, {swaps}", c, open, spellFocus, i => spellFocus = i, s => training.Switch(member, s), s => training.CanSwitch(member, s));
        }

        // What it all adds up to.
        float row = PointsView.RowHeight(ui, right), fy = left.Top + (Rules.Current.Attributes.Count + 1.5f) * row;
        var weapon = c.Hands(false).Main;
        foreach (var text in new[]
                 {
                     $"Health {c.MaxHp}, steps {c.Steps}", weapon == null ? "Bare hands" : $"{weapon.Name}: {c.DamageRange(weapon)} damage",
                     c.AllCasts > 0 ? $"Casts left: {c.CastList}" : "",
                     c.CanLearn ? $"{c.SpellPicks} spell{(c.SpellPicks == 1 ? "" : "s")} to choose (S)" : "",
                     c.CanSpend ? "" : c.AttributePointsLeft > 0 || c.SkillPointsLeft > 0 ? "Points left over are kept for next time." : ""
                 }.Where(t => t != ""))
        {
            if (fy + row > left.Bottom) break;
            ui.Text(text, ui.Body, ui.Ink, new RectangleF(left.Left + pad, fy, left.Width - 2 * pad, row));
            fy += row;
        }
        ui.G.DrawString(spells ? open.Count > 0 ? PointsView.About(open[spellFocus]) : "" : PointsView.About(c, focus), ui.Body, ui.Ink, new RectangleF(x, bottom + pad / 2, width, ui.Body.Height * 2.4f));
    }
}
