namespace DungeonCrawler;

/// <summary>The two lists where attribute and skill points are spent, when creating a party and when training.</summary>
static class PointsView
{
    static Rules R => Rules.Current;
    public static int Rows => R.Attributes.Count + R.Skills.Count;
    public static float RowHeight(Ui ui, RectangleF right) => Math.Min(ui.Body.Height * 1.32f, (right.Height - ui.Pad) / (R.Skills.Count + 1.2f));

    /// <param name="can">Whether a row can go up or down. The buttons for the rest are grayed out.</param>
    public static void Draw(Ui ui, RectangleF left, RectangleF right, Character who, int focus, Action<int> choose, Action<int, int> adjust, Func<int, int, bool>? can = null)
    {
        float pad = ui.Pad, half = left.Width, row = RowHeight(ui, right);
        ui.G.FillRectangle(ui.Panel, left);
        ui.G.FillRectangle(ui.Panel, right);
        Header(left, "Attributes", who.AttributePointsLeft);
        for (int i = 0; i < R.Attributes.Count; i++) Row(left, i, i, R.Attributes[i].Name, who.Attribute(R.Attributes[i].Name).ToString(), R.Attributes[i].About);
        Header(right, "Skills", who.SkillPointsLeft);
        for (int i = 0; i < R.Skills.Count; i++) Row(right, i, R.Attributes.Count + i, R.Skills[i].Name, who.Skill(R.Skills[i].Name).ToString(), R.Skills[i].About);

        void Header(RectangleF area, string title, int points)
        {
            ui.Text(title, ui.Bold, ui.Gold, new RectangleF(area.Left + pad, area.Top + pad / 2, half / 2, row));
            ui.Text($"{points} point{(points == 1 ? "" : "s")} left", ui.Body, points > 0 ? ui.Gold : ui.Faded, new RectangleF(area.Left + half / 2, area.Top + pad / 2, half / 2 - pad, row));
        }

        void Row(RectangleF area, int i, int index, string name, string value, string text)
        {
            float top = area.Top + pad / 2 + (i + 1) * row, x = area.Left + pad, size = row * 0.86f, name2 = ui.Body.Size * 7.8f;
            var whole = new RectangleF(area.Left, top, area.Width, row);
            if (index == focus) ui.G.FillRectangle(ui.Raised, whole);
            ui.Spot(whole, () => choose(index));
            ui.Text(name, ui.Body, value == "0" ? ui.Faded : ui.Ink, new RectangleF(x, top, name2, row));
            x += name2;
            ui.Button("−", new RectangleF(x, top + (row - size) / 2, size, size), () => adjust(index, -1), can?.Invoke(index, -1) ?? true);
            ui.Centre(value, ui.Bold, value == "0" ? ui.Faded : ui.Ink, new RectangleF(x + size, top, size * 1.3f, row));
            ui.Button("+", new RectangleF(x + size * 2.3f, top + (row - size) / 2, size, size), () => adjust(index, 1), can?.Invoke(index, 1) ?? true);
            x += size * 3.3f + pad;
            ui.Text(text, ui.Small, ui.Faded, new RectangleF(x, top, area.Right - pad - x, row));
        }
    }

    /// <summary>The highlighted row in full, and what the next point costs.</summary>
    public static string About(Character who, int focus)
    {
        if (focus < R.Attributes.Count)
        {
            var a = R.Attributes[focus];
            int now = who.Attribute(a.Name), cost = who.RaiseCost(focus);
            return $"{a.Name}: {a.About} {(now >= R.Leveling.MaxAttribute ? "It can't go any higher." : now >= who.AttributeLimit ? $"{now} is the most for a new character." : $"The next point costs {cost}.")}";
        }
        var s = R.Skills[focus - R.Attributes.Count];
        int rank = who.Skill(s.Name);
        return $"{s.Name}{(s.Attribute == "" ? "" : $" ({s.Attribute})")}: {s.About} {(rank >= R.MaxRank ? "Mastered." : rank >= who.RankLimit ? $"Rank {rank + 1} opens at level {R.Leveling.RankAt[rank]}." : $"Rank {rank + 1} costs {rank + 1}.")}";
    }
}
