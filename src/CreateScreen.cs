namespace DungeonCrawler;

/// <summary>Creating a party: a name, attributes and first skills for each of the four.</summary>
sealed class CreateScreen(Action<List<Character>> begin, Action cancel)
{
    const int LongestName = 14;
    List<Character> party = Party.Blank();
    int current, focus;     // focus: attributes first, then skills

    public int Focus => focus;

    static Rules R => Rules.Current;
    Character Who => party[current];
    // Spells follow the skills, once a school has opened some.
    List<Spell> Open => R.Spells.Where(Who.Opened).ToList();
    int Rows => PointsView.Rows + Open.Count;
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
        if (row < PointsView.Rows) { Who.Adjust(row, by); Who.PickFirst(); }
        else if (Open[row - PointsView.Rows] is var s && Who.Learned.Contains(s.Name) == by < 0) Switch(s);
    }

    bool CanSwitch(Spell s) => Who.Learned.Contains(s.Name) || Who.Learned.Count < Who.FirstSpells;
    void Switch(Spell s) { if (!Who.Learned.Remove(s.Name) && CanSwitch(s)) Who.Learned.Add(s.Name); }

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
        focus = Math.Min(focus, Rows - 1);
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

        ui.Text("Name", ui.Bold, ui.Gold, new RectangleF(pad, y, ui.Body.Size * 5, line));
        var box = new RectangleF(pad + ui.Body.Size * 5, y, ui.Body.Size * 18, line);
        ui.G.FillRectangle(ui.Raised, box);
        ui.Text(Who.Name + "|", ui.Body, ui.Ink, box);
        ui.Text("just start typing", ui.Small, ui.Faded, new RectangleF(box.Right + pad, y, ui.Body.Size * 18, line));
        ui.Text("The first two walk in front. You can change that later.", ui.Small, ui.Faded, new RectangleF(pad * 3 + (w - 3 * pad) / 2, y, (w - 5 * pad) / 2, line));
        y += line + pad;

        float bottom = h - 2 * (line * 1.25f + pad) - pad, half = (w - 3 * pad) / 2;
        var left = RectangleF.FromLTRB(pad, y, pad + half, bottom);
        var right = RectangleF.FromLTRB(left.Right + pad, y, w - pad, bottom);
        float row = PointsView.RowHeight(ui, right);
        PointsView.Draw(ui, left, right, Who, focus, i => focus = i, Adjust);

        // What these choices add up to.
        var preview = new Character { Name = Who.Name, Attributes = Who.Attributes, Skills = Who.Skills, Learned = Who.Learned };
        preview.Outfit();
        float fy = left.Top + (R.Attributes.Count + 1) * row + pad;
        var open = Open;
        if (open.Count > 0)
        {
            string known = Who.FirstSpells == 0 ? "none without more Intellect or Spirit" : Who.FirstSpellsLeft > 0 ? $"{Who.FirstSpellsLeft} to choose" : Who.FirstSpells < open.Count ? $"{Who.FirstSpells} at most" : "";
            PointsView.DrawSpells(ui, RectangleF.FromLTRB(left.Left, fy, left.Right, left.Bottom), row, known, Who, open, focus - PointsView.Rows, i => focus = PointsView.Rows + i, Switch, CanSwitch);
            fy += (open.Count + 1) * row + pad / 2;
        }
        foreach (var text in new[]
                 {
                     $"Health: {preview.MaxHp}     Damage blocked: {preview.Blocks(false)}{(preview.AllCasts > 0 ? $"     Casts: {preview.AllCasts}" : "")}",
                     $"Starts with: {string.Join(", ", preview.Pack)}",
                     preview.OutOfReach.Count > 0 ? $"Would need more for: {string.Join(", ", preview.OutOfReach)}" : ""
                 })
        {
            if (fy + row > left.Bottom) break;
            ui.Text(text, ui.Body, ui.Ink, new RectangleF(left.Left + pad, fy, left.Width - 2 * pad, row));
            fy += row;
        }

        // The highlighted row in full, then the buttons.
        y = bottom + pad;
        ui.Text(focus < PointsView.Rows ? PointsView.About(Who, focus) : PointsView.About(open[focus - PointsView.Rows]), ui.Body, ui.Ink, new RectangleF(pad, y, w - 2 * pad, line));
        y += line * 1.25f;

        float bw = Math.Min(ui.Body.Size * 13, (w - 5 * pad) / 5);
        ui.Button("Back", new RectangleF(pad, y, bw, line * 1.25f), cancel);
        ui.Button(party.All(Untouched) ? "Ready-made party" : "Fill empty places", new RectangleF(pad * 2 + bw, y, bw, line * 1.25f), UseReadyMade, party.Any(Untouched));
        ui.Button("Enter the dungeon", new RectangleF(w - pad - bw, y, bw, line * 1.25f), Begin, Ready);
        int next = party.FindIndex(c => Party.Problem(c) != null);
        string status = next < 0 ? "Everyone is ready." : $"{(party[next].Name.Trim() == "" ? $"Character {next + 1}" : party[next].Name)} {Party.Problem(party[next])}.";
        ui.Centre(status, ui.Body, next < 0 ? ui.Gold : ui.Faded, new RectangleF(pad * 3 + bw * 2, y, w - 5 * pad - bw * 3, line * 1.25f));
    }
}
