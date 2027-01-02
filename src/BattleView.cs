using System.Drawing.Drawing2D;

namespace DungeonCrawler;

/// <summary>Draws a battle from above and turns keys and clicks into orders.</summary>
sealed class BattleView
{
    readonly Game game;
    readonly Battle battle;
    Spell? spell;               // being aimed
    bool aiming;                // choosing a target for a weapon or spell
    Unit? first;                // who will change places with the next target
    const int PageSize = 6;     // spells shown at a time
    int page;
    (int X, int Y) cursor;
    (int X, int Y)? hover;
    RectangleF grid;
    double nextStep;
    Unit? watched;              // the monster whose turn has been pointed out
    readonly Dictionary<Unit, PointF> shown = [];       // where units are drawn while they glide to their tile
    double drawn = -1;

    static readonly (string Name, double Speed)[] Paces = [("Slow", 0.65), ("Normal", 1), ("Fast", 2)];
    static int pace = 1;        // kept from fight to fight
    static double Wait(double seconds) => seconds / Paces[pace].Speed;
    public static string PaceName => Paces[pace].Name;
    public static void NextPace() => pace = (pace + 1) % Paces.Length;
    const double StepTime = 0.32, EffectTime = 1.5;
    string hint = "";

    public BattleView(Game game) { (this.game, battle) = (game, game.Battle!); nextStep = -1; }

    public bool For(Battle? b) => ReferenceEquals(b, battle);
    public bool Aiming => aiming && PlayersTurn;
    public int ActiveHero => PlayersTurn ? battle.Active.Index : -1;
    bool PlayersTurn => battle.Outcome == Outcome.None && battle.Active.IsHero;

    // ---- Time ----

    /// <summary>Lets monsters act at a pace people can follow. Returns true once the fight is over and has been seen.</summary>
    public bool Tick(double now)
    {
        foreach (var e in battle.Effects) if (e.Born < 0) e.Born = now;
        battle.Effects.RemoveAll(e => now - e.Born > Wait(EffectTime));
        if (nextStep < 0) nextStep = now + 0.7;     // a moment to take in the scene
        if (now < nextStep) return false;
        if (battle.Outcome != Outcome.None) return battle.Effects.Count == 0;
        var u = battle.Active;
        if (!u.IsHero)
        {
            // First show whose turn it is, then one thing at a time.
            if (watched != u) { watched = u; nextStep = now + Wait(0.6); return false; }
            bool acted = u.Acted;
            var (x, y) = (u.X, u.Y);
            battle.MonsterStep();
            nextStep = now + (u.Acted && !acted ? Wait(1.2) : (u.X, u.Y) != (x, y) ? Wait(StepTime) : 0.1);
            if (battle.Outcome != Outcome.None || battle.Active != u) watched = null;
        }
        else if (battle.Finished) { StopAiming(); battle.EndTurn(); nextStep = now + Wait(0.6); }
        return false;
    }

    // ---- Orders ----

    void StopAiming() { aiming = false; spell = null; first = null; }

    /// <summary>The spells listed beside the fight, a page at a time.</summary>
    List<Spell> Listed(Unit u) => Known(u).Skip(Page(u) * PageSize).Take(PageSize).ToList();
    static List<Spell> Known(Unit u) => u.Hero!.Spells.Where(s => s.Fights).ToList();
    static int Pages(Unit u) => Math.Max(1, (Known(u).Count + PageSize - 1) / PageSize);
    int Page(Unit u) => page % Pages(u);

    // Worked out once for each position, not on every frame.
    (Unit, int, int, int, bool, bool, Spell?) reachKey;
    HashSet<(int X, int Y)> inReach = [];

    /// <summary>The tiles whoever's turn it is could attack: from where they stand while aiming, or after walking.</summary>
    HashSet<(int X, int Y)> Threatened(Unit u)
    {
        var key = (u, u.X, u.Y, u.StepsLeft, u.CanAct, aiming, spell);
        if (key != reachKey) (reachKey, inReach) = (key, battle.InReach(u, aiming && spell != null ? spell.Range : aiming ? Math.Max(battle.Weapon(u).Range, battle.Sidearm(u)?.Range ?? 1) : battle.AttackRange(u), !aiming, aiming && spell != null ? spell.Least : 1));
        return inReach;
    }

    void After()
    {
        hint = "";
        // The rest of the darts: stay on the same enemy, or move on to the nearest.
        var u = battle.Active;
        if (spell?.Kind == "darts" && PlayersTurn && u.Darts > 0 && Targets() is { Count: > 0 } targets)
        {
            if (!targets.Contains(cursor)) cursor = targets.MinBy(t => Battle.Distance(u.X, u.Y, t.X, t.Y));
            hint = DartsLeft(u);
        }
        else StopAiming();
    }

    static string DartsLeft(Unit u) => u.Darts == 1 ? "1 dart left" : $"{u.Darts} darts left";

    List<(int X, int Y)> Targets() =>
        spell == null ? battle.Foes.Where(f => battle.CanAttack(battle.Active, f)).Select(f => (f.X, f.Y)).ToList()
        : battle.Units.Where(u => u != first && battle.ValidTarget(battle.Active, spell, u.X, u.Y)).Select(u => (u.X, u.Y)).Distinct().ToList();

    void Aim(Spell? with)
    {
        if (!PlayersTurn) return;
        bool more = with?.Kind == "darts" && battle.Active.Darts > 0;
        if (!more && !battle.Active.CanAct) { hint = battle.Active.Acted ? "Already acted this turn." : "Too badly hurt to move and act."; return; }
        if (!more && with != null && !battle.Active.Hero!.HasCast(with)) { hint = $"No level {with.Level} casts left."; return; }
        if (with is { Range: 0 })       // nothing to aim
        {
            StopAiming();
            if (battle.Cast(with, battle.Active.X, battle.Active.Y)) After(); else hint = "Nobody needs healing.";
            return;
        }
        (spell, first) = (with, null);
        aiming = true;
        hint = "";
        var u = battle.Active;
        if (with?.Kind == "blink") { cursor = (u.X, u.Y); return; }
        if (with is { AtTile: true })
        {
            // Start where it does the most good: on the most enemies and fewest friends, or between the nearest enemy and the party.
            var spots = Enumerable.Range(0, Battle.Size * Battle.Size).Select(i => (X: i % Battle.Size, Y: i / Battle.Size)).Where(t => battle.ValidTarget(u, with, t.X, t.Y)).ToList();
            if (spots.Count == 0) { StopAiming(); hint = with.Kind == "dread" ? "Nobody in reach feels fear." : "Nowhere to cast that."; return; }
            var near = battle.Foes.Where(f => f.Standing).MinBy(f => Battle.Distance(u.X, u.Y, f.X, f.Y));
            cursor = with.Kind == "ice" ? spots.MinBy(t => near == null ? 0 : Battle.Distance(t.X, t.Y, near.X, near.Y) * 4 + Battle.Distance(t.X, t.Y, u.X, u.Y) - 3 * battle.IceTiles(u, with, t.X, t.Y).Count)
                : spots.MaxBy(t => battle.Caught(with, t.X, t.Y).Sum(c => c.IsHero ? -2 : 1));
            return;
        }
        var targets = Targets();
        if (targets.Count == 0) { StopAiming(); hint = with == null ? "Nobody in reach." : with.Kind == "sleep" ? "Nobody in reach can sleep." : "Nobody to cast that on."; return; }
        cursor = with?.Kind == "heal"
            ? targets.MinBy(t => battle.Heroes.Where(h => (h.X, h.Y) == t).Min(h => (double)h.Hp / h.MaxHp))
            : targets.MinBy(t => Battle.Distance(u.X, u.Y, t.X, t.Y));
    }

    void Confirm(int x, int y)
    {
        if (!PlayersTurn) return;
        if (spell?.Kind == "swap" && first == null && battle.ValidTarget(battle.Active, spell, x, y))
        {
            first = battle.StandingAt(x, y);
            if (Targets() is { Count: > 0 } others) (cursor, hint) = (others.MinBy(t => Battle.Distance(x, y, t.X, t.Y)), $"Now choose who changes places with {first!.Name}.");
            else { StopAiming(); hint = "There is nobody to change places with."; }
            return;
        }
        bool done = spell != null ? battle.Cast(spell, x, y, first) : battle.StandingAt(x, y) is { IsHero: false } foe && battle.Attack(foe);
        if (done) After();
        else hint = spell == null ? "That's out of reach." : battle.StandingAt(x, y) is { } mindless && Battle.Immune(spell, mindless) ? "It has no mind to trouble." : spell.Kind == "sleep" && battle.StandingAt(x, y) is { Asleep: true } ? "It is already asleep." : spell.Kind == "sleep" && battle.StandingAt(x, y) is { Woken: true } ? "It won't fall asleep twice." : Battle.Distance(battle.Active.X, battle.Active.Y, x, y) < spell.Least ? "Too close for that spell." : "Can't cast there.";
    }

    void Do(Func<bool> order, string otherwise) { if (!PlayersTurn) return; if (order()) After(); else hint = otherwise; }
    void EndTurn() { if (PlayersTurn) { StopAiming(); hint = ""; battle.EndTurn(); } }

    void Click(int x, int y)
    {
        if (!PlayersTurn) return;
        if (aiming || battle.StandingAt(x, y) is { IsHero: false }) Confirm(x, y);
        else Do(() => battle.WalkTo(x, y), battle.Active.CanMove ? "Too far to walk this turn." : "No steps left.");
    }

    public bool Key(Keys key)
    {
        if (key == Keys.P) { NextPace(); return true; }
        if (!PlayersTurn) return key != Keys.Escape;
        Dir? d = key switch { Keys.Up or Keys.W => Dir.North, Keys.Right or Keys.D => Dir.East, Keys.Down or Keys.S => Dir.South, Keys.Left or Keys.A => Dir.West, _ => null };
        if (d is { } dir)
        {
            if (!aiming) Do(() => battle.Step(dir), battle.Active.CanMove ? Blocked(dir) : battle.Active.Acted && battle.Active.StepsLeft > 0 ? "Too badly hurt to move and act." : "No steps left.");
            else if (spell is { AtTile: true }) cursor = (Math.Clamp(cursor.X + Dirs.Dx[(int)dir], 0, Battle.Size - 1), Math.Clamp(cursor.Y + Dirs.Dy[(int)dir], 0, Battle.Size - 1));
            else NextTarget(dir is Dir.East or Dir.South ? 1 : -1);
            return true;
        }
        if (key is Keys.D0 or Keys.NumPad0) { page = Page(battle.Active) + 1; return true; }
        var spells = Listed(battle.Active);
        int number = key is >= Keys.D1 and <= Keys.D9 ? key - Keys.D1 : key is >= Keys.NumPad1 and <= Keys.NumPad9 ? key - Keys.NumPad1 : -1;
        if (number >= 0) { if (number < spells.Count) Aim(spells[number]); return true; }
        switch (key)
        {
            case Keys.F or Keys.Enter: if (aiming) Confirm(cursor.X, cursor.Y); else Aim(null); return true;
            case Keys.Tab: if (aiming) NextTarget(1); return true;
            case Keys.Escape: StopAiming(); return true;
            case Keys.R: Do(battle.Dash, "Can't run now."); return true;
            case Keys.B: Do(battle.Brace, battle.HasShield(battle.Active) ? "Only before moving." : "Bracing takes a shield."); return true;
            case Keys.H: Do(battle.Help, "Nobody fallen beside you."); return true;
            case Keys.Space: EndTurn(); return true;
            default: return true;
        }
    }

    string Blocked(Dir d)
    {
        var u = battle.Active;
        int x = u.X + Dirs.Dx[(int)d], y = u.Y + Dirs.Dy[(int)d];
        return battle[x, y] is Tile.Floor or Tile.Exit && battle.StandingAt(x, y) == null ? $"Getting away takes {battle.StepCost(u, u.X, u.Y, x, y)} steps." : "Something is in the way.";
    }

    void NextTarget(int by)
    {
        var targets = Targets();
        if (targets.Count > 0) cursor = targets[(targets.IndexOf(cursor) + by + targets.Count) % targets.Count];
    }

    public void Hover(PointF p)
    {
        hover = grid.Contains(p) ? ((int)((p.X - grid.X) / grid.Width * Battle.Size), (int)((p.Y - grid.Y) / grid.Height * Battle.Size)) : null;
        if (aiming && hover is { } h && (spell is { AtTile: true } || Targets().Contains(h))) cursor = h;
    }

    // ---- Drawing ----

    public void Draw(Ui ui, Rectangle area, double time)
    {
        var g = ui.G;
        g.FillRectangle(Brushes.Black, area);
        int s = (int)Math.Min(area.Height / Battle.Size, area.Width * 0.68f / Battle.Size), size = s * Battle.Size;
        grid = new RectangleF(area.X + ui.Pad / 2, area.Y + (area.Height - size) / 2, size, size);
        RectangleF At(int x, int y) => new(grid.X + x * s, grid.Y + y * s, s, s);
        double flicker = 1 + 0.03 * Math.Sin(time * 9) + 0.02 * Math.Sin(time * 23);

        var lights = new double[Battle.Size, Battle.Size];
        for (int y = 0; y < Battle.Size; y++) for (int x = 0; x < Battle.Size; x++) if (battle[x, y] is Tile.Floor or Tile.Exit || battle.Iced(x, y)) lights[x, y] = battle.LightAt(x, y) * flicker;
        using var brush = new SolidBrush(Color.Black);
        Brush Lit(int r, int gr, int b, double light)
        {
            // Never quite black, so the fight can always be followed.
            double l = 0.2 + Math.Min(light, 1.3) * 0.85;
            brush.Color = Color.FromArgb(Math.Min(255, (int)(r * l * 1.12)), Math.Min(255, (int)(gr * l)), Math.Min(255, (int)(b * (0.12 + l * 0.8))));
            return brush;
        }
        for (int y = 0; y < Battle.Size; y++)
            for (int x = 0; x < Battle.Size; x++)
            {
                var r = At(x, y);
                if (battle.Iced(x, y))
                {
                    g.FillRectangle(Lit(120, 170, 235, Math.Max(0.5, lights[x, y])), r);
                    g.FillRectangle(Lit(200, 225, 255, Math.Max(0.5, lights[x, y])), r.X + s * 0.15f, r.Y + s * 0.1f, s * 0.2f, s * 0.65f);
                    g.FillRectangle(Lit(165, 205, 255, Math.Max(0.5, lights[x, y])), r.X + s * 0.55f, r.Y + s * 0.3f, s * 0.25f, s * 0.6f);
                    continue;
                }
                switch (battle[x, y])
                {
                    case Tile.Floor or Tile.Exit:
                        double tone = 0.86 + 0.14 * ((x * 7 + y * 13 + x * y) % 5) / 4;
                        g.FillRectangle(Lit((int)(96 * tone), (int)(88 * tone), (int)(82 * tone), lights[x, y]), r);
                        g.FillRectangle(Lit(58, 53, 50, lights[x, y]), r.X, r.Y, s, 1);
                        g.FillRectangle(Lit(58, 53, 50, lights[x, y]), r.X, r.Y, 1, s);
                        break;
                    case Tile.Wall:
                        double near = 0;
                        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (battle[x + i, y + j] is Tile.Floor or Tile.Exit) near = Math.Max(near, lights[x + i, y + j]);
                        g.FillRectangle(Lit(70, 64, 60, near), r);
                        for (int row = 0; row < 3; row++)
                            for (int half = 0; half < 2; half++)
                                g.FillRectangle(Lit(158, 146, 134, near), r.X + half * s / 2f - (row % 2) * s / 4f * half + 1, r.Y + row * s / 3f + 1, s / 2f - 2, s / 3f - 2);
                        break;
                }
            }

        var active = battle.Outcome == Outcome.None ? battle.Active : null;
        using var gold = new Pen(Ui.GoldColor, 2);
        for (int y = 0; y < Battle.Size; y++) for (int x = 0; x < Battle.Size; x++) if (battle[x, y] == Tile.Exit) { var r = At(x, y); r.Inflate(-s * 0.3f, -s * 0.3f); g.DrawRectangle(gold, r.X, r.Y, r.Width, r.Height); }
        if (active is { IsHero: true })
        {
            using var way = new SolidBrush(Color.FromArgb(70, 110, 190, 255));
            using var target = new SolidBrush(Color.FromArgb(90, 255, 90, 70));
            var walk = !aiming && active.CanMove ? battle.Reach(active, active.StepsLeft).Keys.ToHashSet() : [];
            foreach (var p in walk) if (p != (active.X, active.Y)) g.FillRectangle(way, RectangleF.Inflate(At(p.X, p.Y), -2, -2));
            // Green: too far to walk, but within reach of an attack this turn.
            using var reach = new SolidBrush(Color.FromArgb(50, 120, 235, 120));
            if (spell is not { AtTile: true }) foreach (var p in Threatened(active)) if (p != (active.X, active.Y) && !walk.Contains(p)) g.FillRectangle(reach, RectangleF.Inflate(At(p.X, p.Y), -2, -2));
            if (aiming && spell is { AtTile: true })
            {
                for (int y = 0; y < Battle.Size; y++) for (int x = 0; x < Battle.Size; x++) if (battle.ValidTarget(active, spell, x, y)) g.FillRectangle(way, RectangleF.Inflate(At(x, y), -2, -2));
                // What it would fill from here.
                if (battle.ValidTarget(active, spell, cursor.X, cursor.Y))
                {
                    using var ice = new SolidBrush(Color.FromArgb(150, 170, 210, 255));
                    if (spell.Kind == "ice") foreach (var (x, y) in battle.IceTiles(active, spell, cursor.X, cursor.Y)) g.FillRectangle(ice, At(x, y));
                    for (int y = cursor.Y - spell.Area; spell.Area > 0 && y <= cursor.Y + spell.Area; y++)
                        for (int x = cursor.X - spell.Area; x <= cursor.X + spell.Area; x++)
                            if (battle[x, y] is Tile.Floor or Tile.Exit && battle.Sees(cursor.X, cursor.Y, x, y)) g.FillRectangle(target, At(x, y));
                }
            }
            else if (aiming || active.CanAct) foreach (var (x, y) in aiming ? Targets() : battle.Foes.Where(f => battle.CanAttack(active, f)).Select(f => (f.X, f.Y)).ToList()) g.FillRectangle(target, At(x, y));
        }

        foreach (var u in battle.Units.Where(u => !u.Gone && u.IsHero && u.Hp <= 0))
        {
            // The fallen lie on their side.
            var r = At(u.X, u.Y);
            var state = g.Save();
            g.TranslateTransform(r.X + s / 2f, r.Y + s / 2f);
            g.RotateTransform(90);
            Sprite.Of(u.Hero!, game.HoldsTorch(u.Index)).Draw(g, new RectangleF(-s / 2f, -s / 2f, s, s));
            g.Restore(state);
            ui.Centre(u.Hero!.Dead ? "✝" : u.Stable ? "✓" : u.DownRounds.ToString(), ui.Bold, u.Stable ? ui.Gold : ui.Red, r);
        }
        float glide = drawn < 0 ? 0 : (float)((time - drawn) / Wait(StepTime * 0.8));
        drawn = time;
        foreach (var u in battle.Units.Where(u => u.Standing))
        {
            // Single steps glide; longer walks and spells jump, so nobody slides through a wall.
            var p = shown.GetValueOrDefault(u, new PointF(u.X, u.Y));
            float dx = u.X - p.X, dy = u.Y - p.Y, far = Math.Abs(dx) + Math.Abs(dy);
            p = far > 1.5f || far <= glide ? new PointF(u.X, u.Y) : new PointF(p.X + dx / far * glide, p.Y + dy / far * glide);
            shown[u] = p;
            var r = new RectangleF(grid.X + p.X * s, grid.Y + p.Y * s, s, s);
            // Whoever strikes lunges at the target.
            if (battle.Effects.FindLast(e => e.Melee && e.Born >= 0 && (e.FromX, e.FromY) == (u.X, u.Y)) is { } blow && time - blow.Born < 0.3)
            {
                float lunge = 0.45f * s * (float)Math.Sin((time - blow.Born) / 0.3 * Math.PI);
                r.Offset(Math.Sign(blow.X - u.X) * lunge, Math.Sign(blow.Y - u.Y) * lunge);
            }
            if (u == active) { using var glow = new SolidBrush(Color.FromArgb(110, Ui.GoldColor)); g.FillRectangle(glow, r); }
            // Rings show who has magic on them: blue wards, green thorns, gold for holding the line, purple for hexes.
            float ring = 1;
            foreach (var color in u.Charms.Keys.Select(RingColor).Distinct()) { using var pen = new Pen(color, 2); g.DrawEllipse(pen, r.X + ring, r.Y + ring, s - 1 - 2 * ring, s - 1 - 2 * ring); ring += 2.5f; }
            (u.IsHero ? Sprite.Of(u.Hero!, game.HoldsTorch(u.Index)) : Sprite.Of(u.Foe!.Kind)).Draw(g, new RectangleF(r.X + s * 0.05f, r.Y, s * 0.9f, s * 0.9f));
            g.FillRectangle(Brushes.Black, r.X + 2, r.Bottom - 4, s - 4, 3);
            using var life = new SolidBrush(u.Wound switch { Wound.Critical => Color.FromArgb(240, 70, 55), Wound.Wounded => Color.FromArgb(240, 180, 60), _ => Color.FromArgb(110, 200, 90) });
            g.FillRectangle(life, r.X + 2, r.Bottom - 4, (s - 4) * (float)u.Hp / u.MaxHp, 3);
            if (u.Number > 0)
            {
                var tag = new RectangleF(r.X, r.Y, ui.Small.Height * 0.8f, ui.Small.Height * 0.85f);
                using var back = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
                g.FillRectangle(back, tag);
                ui.Centre(u.Number.ToString(), ui.Small, ui.Ink, tag);
            }
        }
        if (aiming) { using var pick = new Pen(Color.White, 2); var r = At(cursor.X, cursor.Y); g.DrawRectangle(pick, r.X, r.Y, s, s); }
        if (first != null) { var r = At(first.X, first.Y); g.DrawRectangle(gold, r.X, r.Y, s, s); }
        foreach (var u in battle.Units.Where(u => u.Standing && u.Asleep)) ui.Centre("z z", ui.Bold, ui.Ink, At(u.X, u.Y));
        foreach (var u in battle.Units.Where(u => u.Standing && u.Raised))
        {
            var r = At(u.X, u.Y);
            using var danger = new Pen(Color.FromArgb(240, 70, 55), 3);
            g.DrawRectangle(danger, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
            var tag = new RectangleF(r.Right - ui.Bold.Height * 0.8f, r.Y, ui.Bold.Height * 0.8f, ui.Bold.Height);
            using var back = new SolidBrush(danger.Color);
            g.FillRectangle(back, tag);
            ui.Centre("!", ui.Bold, Brushes.White, tag);
        }

        foreach (var e in battle.Effects.Where(e => e.Born >= 0))
        {
            double age = time - e.Born;
            var to = At(e.X, e.Y);
            if (e.FromX >= 0)
            {
                if (age < Wait(0.9)) { using var mark = new Pen(Color.FromArgb(255, 90, 70), 2); g.DrawRectangle(mark, to.X, to.Y, s, s); }
                if (e.Melee || age > 0.22) continue;
                var from = At(e.FromX, e.FromY);
                float t = (float)Math.Clamp(age / 0.22, 0, 1), px = from.X + (to.X - from.X) * t + s / 2f, py = from.Y + (to.Y - from.Y) * t + s / 2f;
                using var shot = new SolidBrush(e.Color);
                g.FillEllipse(shot, px - s * 0.14f, py - s * 0.14f, s * 0.28f, s * 0.28f);
                continue;
            }
            // Several messages on one tile stack upwards.
            int above = battle.Effects.TakeWhile(o => o != e).Count(o => o.FromX < 0 && o.X == e.X && o.Y == e.Y);
            var spot = new RectangleF(to.X - 60, to.Y - (float)(age / Wait(EffectTime) * s * 0.77) - above * ui.Bold.Height * 0.9f, s + 120, s);
            ui.Centre(e.Text, ui.Bold, Brushes.Black, new RectangleF(spot.X + 1.5f, spot.Y + 1.5f, spot.Width, spot.Height));
            using var text = new SolidBrush(e.Color);
            ui.Centre(e.Text, ui.Bold, text, spot);
        }

        ui.Spot(grid, () => { if (hover is { } h) Click(h.X, h.Y); });
        DrawOrders(ui, RectangleF.FromLTRB(grid.Right + ui.Pad, area.Top + ui.Pad / 2, area.Right - ui.Pad / 2, area.Bottom - ui.Pad / 2), active);
    }

    static Color RingColor(Charm c) => c switch
    {
        Charm.Ward => Color.FromArgb(200, 150, 190, 255), Charm.Thorns => Color.FromArgb(200, 120, 210, 110), Charm.Hold => Color.FromArgb(220, Ui.GoldColor), _ => Color.FromArgb(210, 190, 110, 230)
    };

    /// <summary>The magic on someone, in words.</summary>
    static string Charmed(Unit u) => string.Join(", ", u.Charms.Keys.Order().Select(c => c switch
    {
        Charm.Ward => "warded", Charm.Thorns => "thorns", Charm.Hold => "holding the line", Charm.Slow => "slowed", Charm.Blind => "blinded", Charm.Weaken => "weakened", Charm.Dread => "afraid", _ => "asleep"
    }));

    void DrawOrders(Ui ui, RectangleF area, Unit? active)
    {
        float y = area.Top, line = ui.Body.Height * 1.12f;
        void Line(string text, Font font, Brush brush) { if (y + font.Height <= area.Bottom) ui.Text(text, font, brush, new RectangleF(area.X, y, area.Width, font.Height)); y += font.Height * 1.1f; }
        if (active == null)
        {
            Line(battle.Outcome switch { Outcome.Won => "Victory!", Outcome.Fled => "You got away.", _ => "The party has fallen." }, ui.Title, ui.Gold);
            return;
        }
        Line($"Round {battle.Round}", ui.Small, ui.Faded);
        Line(active.Title, ui.Bold, ui.Gold);
        string wounds = active.Wound switch { Wound.Critical => "Critical: move or act", Wound.Wounded => "Wounded", _ => "" };
        if (!active.IsHero) { Line("is acting...", ui.Body, ui.Ink); return; }
        Line($"Steps {(active.CanMove ? active.StepsLeft : 0)}   {(active.CanAct ? "Can act" : "Acted")}", ui.Body, ui.Ink);
        if (wounds != "") Line(wounds, ui.Body, ui.Red);
        int crowd = battle.Crowd(active);
        if (crowd > 0 && active.CanMove) Line($"Leaving {(crowd == 1 ? "an enemy" : $"{crowd} enemies")}: +{crowd * Rules.Current.Combat.LeaveSteps} steps", ui.Small, ui.Gold);

        var spells = Listed(active);
        float bh = Math.Min(ui.Body.Height * 1.4f, (area.Height - line * 9) / (5 + Math.Max(4, spells.Count + (Pages(active) > 1 ? 1 : 0))));
        void Order(string text, Action click, bool enabled, bool chosen = false)
        {
            if (y + bh > area.Bottom) return;
            ui.Button(text, new RectangleF(area.X, y, area.Width, bh), click, enabled, chosen);
            y += bh + 3;
        }
        y += 3;
        bool can = active.CanAct;
        var sidearm = battle.Sidearm(active) ?? battle.Backup(active);
        Order($"F  Attack ({battle.Weapon(active).Name}{(sidearm == null ? "" : $" or {sidearm.Name}")})", () => Aim(null), can, aiming && spell == null);
        int n = 1;
        foreach (var s in spells)
        {
            var each = s;
            string left = active.Darts > 0 && active.Throwing == s ? DartsLeft(active) : s.Free ? "free" : $"{active.Hero!.CastsLeft(s.Attribute, s.Level)} left";
            Order($"{n++}  {s.Name} ({left})", () => Aim(each), battle.CanCast(active, s), aiming && spell == s);
        }
        if (Pages(active) > 1) Order($"0  More spells ({Page(active) + 1} of {Pages(active)})", () => page = Page(active) + 1, true);
        if (battle.Fallen() is { } friend) Order($"H  Help {friend.Name}", () => Do(battle.Help, ""), can);
        Order(battle.HasShield(active) ? "B  Brace" : "B  Brace (needs a shield)", () => Do(battle.Brace, ""), battle.HasShield(active) && !active.Moved && active.CanMove);
        Order("R  Run", () => Do(battle.Dash, ""), can && active.Wound != Wound.Critical);
        Order("Space  End turn", EndTurn, true);
        y += 4;

        if (active.Hero!.Spells.Any() && battle.SpellFailure(active) is > 0 and var fail) Line($"Armor: spells fail {fail}%", ui.Small, ui.Red);
        if (aiming && spell != null && battle.SpellSpoiled(active, spell) is > 0 and var spoiled) Line($"Enemy beside you: {spoiled}% to fail", ui.Small, ui.Red);

        if (aiming && spell is { Kind: "damage", Area: > 0 } && battle.ValidTarget(active, spell, cursor.X, cursor.Y))
        {
            var caught = battle.Caught(spell, cursor.X, cursor.Y);
            var o = battle.SpellOdds(active, spell, caught[0]);
            Line($"Burns {caught.Count(c => !c.IsHero)} for {(o.Low + 1) / 2}-{o.High}", ui.Body, ui.Ink);
            if (caught.Any(c => c.IsHero)) Line($"Also burns {string.Join(", ", caught.Where(c => c.IsHero).Select(c => c.Name))}!", ui.Bold, ui.Red);
        }

        if (aiming && spell is { Kind: "dread" } && battle.ValidTarget(active, spell, cursor.X, cursor.Y))
            foreach (var kind in battle.Caught(spell, cursor.X, cursor.Y).GroupBy(c => c.Foe!.Kind)) Line($"{kind.Count()} {kind.Key}{(kind.Count() > 1 ? "s" : "")}: {Battle.HexChance(active, spell, kind.First())}% to work", ui.Body, ui.Ink);

        // What the mouse or the aim is on.
        var at = aiming ? cursor : hover ?? (-1, -1);
        if (battle.StandingAt(at.X, at.Y) is { } u)
        {
            Line($"{u.Title}  {u.Hp}/{u.MaxHp}{(u.Wound == Wound.Healthy ? "" : u.Wound == Wound.Wounded ? "  wounded" : "  critical")}", ui.Bold, u.IsHero ? ui.Ink : ui.Red);
            if (!u.IsHero && spell?.Kind == "darts")
            {
                var o = battle.SpellOdds(active, spell, u);
                Line("Always hits", ui.Body, ui.Ink);
                Line($"Damage {(o.Low == o.High ? o.Low : $"{o.Low}-{o.High}")} a dart", ui.Body, ui.Ink);
            }
            else if (!u.IsHero && (spell == null || spell is { Kind: "damage", Area: 0 }))
            {
                var o = spell == null ? battle.AttackOdds(active, u) : battle.SpellOdds(active, spell, u);
                Line($"Hit {o.Solid}%  Graze {o.Glance}%", ui.Body, ui.Ink);
                Line($"Miss {o.Miss}%  Damage {o.Low}-{o.High}", ui.Body, ui.Ink);
                if ((spell != null || battle.Weapon(active, u).Range > 1) && battle.InShadow(u)) Line($"In the dark: {Rules.Current.Combat.DarkHit}% to hit", ui.Small, ui.Gold);
                if (spell == null && crowd > 0 && battle.Weapon(active, u).Range > 1) Line($"Enemy beside you: {Rules.Current.Combat.CrowdedHit}% to hit", ui.Small, ui.Red);
                if (spell == null && active.Hero!.HandlingHit(battle.Weapon(active, u), game.HoldsTorch(active.Index)) is < 0 and var clumsy) Line($"Clumsy with this: {clumsy}% to hit", ui.Small, ui.Red);
                if (spell == null && (sidearm != null || battle.Weapon(active, u) != battle.Weapon(active))) Line($"With the {battle.Weapon(active, u).Name.ToLower()}", ui.Small, ui.Faded);
                if (!aiming && !battle.CanAttack(active, u)) Line(Threatened(active).Contains((u.X, u.Y)) ? "Walk closer to attack" : "Out of reach this turn", ui.Small, ui.Faded);
            }
            else if (!u.IsHero && spell is { Hexes: true, Area: 0 } && battle.ValidTarget(active, spell, u.X, u.Y))
            {
                Line($"Works {Battle.HexChance(active, spell, u)}%", ui.Body, ui.Ink);
                Line(spell.Mental ? "If resisted: slowed for 1 round" : "If resisted: lasts 1 round", ui.Small, ui.Faded);
            }
            else if (u.IsHero && spell?.Kind == "heal") Line($"Heals up to {Battle.HealAmount(active.Hero!, spell)}", ui.Body, ui.Ink);
            if (u.Raised) Line("Club raised: a terrible blow is coming", ui.Small, ui.Red);
            if (u.IsHero) Line($"Blocks {battle.Blocks(u)}{(u.Braced ? ", braced" : "")}{(u.Charms.Count > 0 ? ", " + Charmed(u) : "")}", ui.Small, ui.Faded);
            else if (u.Charms.Count > 0) Line(char.ToUpper(Charmed(u)[0]) + Charmed(u)[1..], ui.Small, ui.Faded);
        }
        else if (hint == "")
        {
            Line(aiming ? "Arrows choose, F confirms" : "Click a blue tile to walk", ui.Small, ui.Faded);
            if (!aiming && active.CanAct) Line("Green tiles are in reach of an attack", ui.Small, ui.Faded);
        }
        if (hint != "") Line(hint, ui.Small, ui.Gold);
    }
}
