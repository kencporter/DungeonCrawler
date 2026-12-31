namespace DungeonCrawler;

/// <summary>Creating a party: a name, attributes and first skills for each of the four.</summary>
sealed class CreateScreen(Action<List<Character>> begin, Action cancel)
{
    const int LongestName = 14;
    List<Character> party = Party.Blank();
    int current, focus;     // focus: attributes first, then skills

    static Rules R => Rules.Current;
    int Rows => R.Attributes.Count + R.Skills.Count;
    Character Who => party[current];
    bool Ready => party.All(c => Party.Problem(c) == null);

    static bool Untouched(Character c) => c.Name.Trim() == "" && c.AttributePointsLeft == R.AttributePoints && c.SkillPointsLeft == R.SkillPoints
        && R.Attributes.All(a => c.Attribute(a.Name) == R.StartAttribute);

    /// <summary>Fills the empty places with ready-made characters, leaving any the player has started.</summary>
    public void UseReadyMade()
    {
        var ready = Party.ReadyMade();
        for (int i = 0; i < Party.Size; i++) if (Untouched(party[i])) party[i] = ready[i];
    }

    void Adjust(int row, int by)
    {
        focus = row;
        if (row < R.Attributes.Count) Who.AdjustAttribute(R.Attributes[row].Name, by);
        else Who.AdjustSkill(R.Skills[row - R.Attributes.Count].Name, by);
    }

    void Begin()
    {
        if (!Ready) return;
        foreach (var c in party) { c.Name = c.Name.Trim(); c.Outfit(); }
        begin(party);
    }

    public bool Key(Keys key)
    {
        switch (key)
        {
            case Keys.Up: focus = (focus + Rows - 1) % Rows; return true;
            case Keys.Down: focus = (focus + 1) % Rows; return true;
            case Keys.Left: Adjust(focus, -1); return true;
            case Keys.Right: Adjust(focus, 1); return true;
            case Keys.Tab: current = (current + 1) % Party.Size; return true;
            case Keys.Tab | Keys.Shift: current = (current + Party.Size - 1) % Party.Size; return true;
            case Keys.Enter: if (Ready) Begin(); else current = (current + 1) % Party.Size; return true;
            case Keys.Escape: cancel(); return true;
            default: return false;
        }
    }

    public void Type(char c)
    {
        if (c == '\b') { if (Who.Name.Length > 0) Who.Name = Who.Name[..^1]; }
        else if (!char.IsControl(c) && Who.Name.Length < LongestName) Who.Name += c;
    }

    public void Draw(Ui ui)
    {
        ui.G.Clear(Ui.BackColor);
        float pad = ui.Pad, w = ui.Size.Width, h = ui.Size.Height, line = ui.Body.Height * 1.32f, y = pad;
        ui.Text("Create your party", ui.Title, ui.Gold, new RectangleF(pad, y, w - 2 * pad, ui.Title.Height));
        y += ui.Title.Height + pad;

        float tab = (w - 5 * pad) / Party.Size;
        for (int i = 0; i < Party.Size; i++)
        {
            int who = i;
            string name = party[i].Name.Trim() == "" ? $"Character {i + 1}" : party[i].Name;
            ui.Button(Party.Problem(party[i]) == null ? $"{name}  ✓" : name, new RectangleF(pad + i * (tab + pad), y, tab, line * 1.2f), () => current = who, true, i == current);
        }
        y += line * 1.2f + pad;

        ui.Text("Name", ui.Bold, ui.Gold, new RectangleF(pad, y, 80, line));
        var box = new RectangleF(pad + ui.Body.Size * 5, y, ui.Body.Size * 18, line);
        ui.G.FillRectangle(ui.Raised, box);
        ui.Text(Who.Name + "|", ui.Body, ui.Ink, box);
        ui.Text("just start typing", ui.Small, ui.Faded, new RectangleF(box.Right + pad, y, 300, line));
        ui.Text("The first two walk in front. You can change that later.", ui.Small, ui.Faded, new RectangleF(pad * 3 + (w - 3 * pad) / 2, y, (w - 5 * pad) / 2, line));
        y += line + pad;

        float bottom = h - 2 * (line * 1.25f + pad) - pad, half = (w - 3 * pad) / 2;
        var left = RectangleF.FromLTRB(pad, y, pad + half, bottom);
        var right = RectangleF.FromLTRB(left.Right + pad, y, w - pad, bottom);
        ui.G.FillRectangle(ui.Panel, left);
        ui.G.FillRectangle(ui.Panel, right);
        float row = Math.Min(line, (right.Height - pad) / (R.Skills.Count + 1.2f));

        Header(left, "Attributes", Who.AttributePointsLeft);
        for (int i = 0; i < R.Attributes.Count; i++)
        {
            var a = R.Attributes[i];
            Row(left, i, i, a.Name, Who.Attribute(a.Name).ToString(), a.About);
        }
        Header(right, "Skills", Who.SkillPointsLeft);
        for (int i = 0; i < R.Skills.Count; i++)
        {
            var s = R.Skills[i];
            Row(right, i, R.Attributes.Count + i, s.Name, Who.Skill(s.Name).ToString(), s.About);
        }

        // What these choices add up to.
        var preview = new Character { Name = Who.Name, Attributes = Who.Attributes, Skills = Who.Skills };
        preview.Outfit();
        float fy = left.Top + (R.Attributes.Count + 2) * row + pad;
        foreach (var text in new[]
                 {
                     $"Health: {preview.MaxHp}", preview.SpellsMissed > 0 ? $"Spells: {(preview.Spells.Any() ? string.Join(", ", preview.Spells.Select(s => s.Name)) + ", but more" : "none, magic")} needs Intellect or Spirit"
                         : preview.Spells.Any() ? $"Spells: {string.Join(", ", preview.Spells.Select(s => s.Name))} (can know {preview.SpellsKnown})" : $"Spells they can know: {preview.SpellsKnown}", $"Damage blocked: {preview.Blocks(false)}",
                     $"Starts with: {string.Join(", ", preview.Pack)}"
                 })
        {
            if (fy + row > left.Bottom) break;
            ui.Text(text, ui.Body, ui.Ink, new RectangleF(left.Left + pad, fy, left.Width - 2 * pad, row));
            fy += row;
        }

        // The highlighted row in full, then the buttons.
        y = bottom + pad;
        bool attribute = focus < R.Attributes.Count;
        var skill = attribute ? null : R.Skills[focus - R.Attributes.Count];
        string about = skill == null ? $"{R.Attributes[focus].Name}: {R.Attributes[focus].About} Going above {R.ExpensiveFrom} costs 2 points."
            : $"{skill.Name}{(skill.Attribute == "" ? "" : $" ({skill.Attribute})")}: {skill.About} Rank 2 costs 2 points.";
        ui.Text(about, ui.Body, ui.Ink, new RectangleF(pad, y, w - 2 * pad, line));
        y += line * 1.25f;

        float bw = Math.Min(ui.Body.Size * 13, (w - 5 * pad) / 5);
        ui.Button("Back", new RectangleF(pad, y, bw, line * 1.25f), cancel);
        ui.Button(party.All(Untouched) ? "Ready-made party" : "Fill empty places", new RectangleF(pad * 2 + bw, y, bw, line * 1.25f), UseReadyMade, party.Any(Untouched));
        ui.Button("Enter the dungeon", new RectangleF(w - pad - bw, y, bw, line * 1.25f), Begin, Ready);
        int next = party.FindIndex(c => Party.Problem(c) != null);
        string status = next < 0 ? "Everyone is ready." : $"{(party[next].Name.Trim() == "" ? $"Character {next + 1}" : party[next].Name)} {Party.Problem(party[next])}.";
        ui.Centre(status, ui.Body, next < 0 ? ui.Gold : ui.Faded, new RectangleF(pad * 3 + bw * 2, y, w - 5 * pad - bw * 3, line * 1.25f));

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
            ui.Spot(whole, () => focus = index);
            ui.Text(name, ui.Body, value == "0" ? ui.Faded : ui.Ink, new RectangleF(x, top, name2, row));
            x += name2;
            ui.Button("−", new RectangleF(x, top + (row - size) / 2, size, size), () => Adjust(index, -1));
            ui.Centre(value, ui.Bold, value == "0" ? ui.Faded : ui.Ink, new RectangleF(x + size, top, size * 1.3f, row));
            ui.Button("+", new RectangleF(x + size * 2.3f, top + (row - size) / 2, size, size), () => Adjust(index, 1));
            x += size * 3.3f + pad;
            ui.Text(text, ui.Small, ui.Faded, new RectangleF(x, top, area.Right - pad - x, row));
        }
    }
}
