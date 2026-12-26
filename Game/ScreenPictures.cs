using Keen.VRage.Library.Mathematics;

namespace SE2ConsoleBlock.Game;

/// <summary>What our screens show. Runs while the game draws a screen, a few times a second.</summary>
internal static class ScreenPictures
{
    private static readonly ColorSRGB Back = new(3, 12, 20), Grid = new(18, 58, 78), Frame = new(40, 130, 165), Bright = new(150, 225, 245), Dim = new(85, 145, 165),
        Friendly = new(90, 220, 120), Neutral = new(235, 235, 235), Hostile = new(255, 75, 60), Unowned = new(150, 160, 170), Rock = new(135, 110, 80), Warn = new(255, 190, 60);
    private const int MostNames = 24;

    public static void Draw(Pen p, ScreenMode mode, ConsoleView view, HologramView? hologram, List<Contact> rocks)
    {
        p.Fill(0, 0, p.Width, p.Height, Back);
        switch (mode)
        {
            case ScreenMode.Map: Map(p, view, rocks); break;
            case ScreenMode.Ship: Ship(p, view); break;
            case ScreenMode.Projection: Projection(p, view, hologram); break;
        }
        p.Outline(Frame, 4, new Vector2(2, 2), new Vector2(p.Width - 2, 2), new Vector2(p.Width - 2, p.Height - 2), new Vector2(2, p.Height - 2));
    }

    private static ColorSRGB ColourOf(Side side) => side switch { Side.Hostile => Hostile, Side.Own => Friendly, Side.Neutral => Neutral, _ => Unowned };

    private static string Metres(float m) => m >= 1000 ? $"{m / 1000:0.#} km" : $"{m:0} m";

    /// <summary>From above, the console in the middle. The top of the map is the way the block faces, seen from its front screen.</summary>
    private static void Map(Pen p, ConsoleView view, List<Contact> rocks)
    {
        float range = view.Settings.Range, cx = p.Width / 2, cy = p.Height / 2, radius = Math.Min(p.Width, p.Height) / 2 - 24, perMetre = radius / range;
        float unit = Math.Min(p.Width, p.Height) / 744f * 0.8f, text = 22 * unit;
        for (int i = 1; i <= 4; i++)
        {
            p.Circle(cx, cy, radius * i / 4, i == 4 ? Frame : Grid);
            p.Text(Metres(range * i / 4), cx + 6, cy - radius * i / 4 + 4, text * 0.8f, Dim);
        }
        p.Line(cx, 10, cx, p.Height - 10, Grid);
        p.Line(10, cy, p.Width - 10, cy, Grid);

        // the own ship
        float s = 13 * unit;
        p.Shape(Bright, new(cx, cy - s * 1.3f), new(cx - s, cy + s), new(cx, cy + s * 0.5f), new(cx + s, cy + s));

        int names = 0;
        foreach (var c in rocks.Concat(view.Contacts.OrderByDescending(c => c.Side == Side.Hostile).ThenBy(c => c.At.LengthSquared())))
        {
            float x = cx + c.At.X * perMetre, y = cy + c.At.Z * perMetre;
            if (x < 14 || y < 14 || x > p.Width - 14 || y > p.Height - 14)
                continue;
            if (c.Kind == ContactKind.Asteroid)
            {
                float r = 9 * unit;
                p.Outline(Rock, 2, new(x, y - r), new(x - r, y), new(x, y + r), new(x + r, y));
                continue;
            }
            var colour = ColourOf(c.Side);
            if (c.Kind == ContactKind.Person)
            {
                float r = 4 * unit;
                p.Shape(colour, new(x - r, y - r), new(x - r, y + r), new(x + r, y + r), new(x + r, y - r));
                continue;
            }
            float size = Math.Clamp(c.Radius * perMetre, 8 * unit, 60 * unit);
            p.Shape(colour, new(x, y - size), new(x - size, y), new(x, y + size), new(x + size, y));
            // where it will be in ten seconds
            var (dx, dy) = (c.Velocity.X * 10 * perMetre, c.Velocity.Z * 10 * perMetre);
            if (dx * dx + dy * dy > size * size)
                p.Line(x, y, Math.Clamp(x + dx, 4, p.Width - 4), Math.Clamp(y + dy, 4, p.Height - 4), colour, 2);
            if (names++ >= MostNames)
                continue;
            string height = MathF.Abs(c.At.Y) < range * 0.01f ? "level" : (c.At.Y > 0 ? "+" : "-") + Metres(MathF.Abs(c.At.Y));
            string name = p.Fit(c.Name, text, p.Width * 0.24f);
            bool left = x > p.Width * 0.72f;
            float tx = left ? x - size - 6 : x + size + 6;
            p.Text(name, tx, y - text * 1.1f, text, colour, left ? 1 : 0);
            p.Text($"{Metres(c.At.Length())}  {height}", tx, y, text * 0.8f, Dim, left ? 1 : 0);
        }
        p.Text("TACTICAL", 22, 16, text * 1.3f, Bright);
        p.Text(Metres(range), p.Width - 22, 16, text * 1.3f, Bright, 1);
        int hostile = view.Contacts.Count(c => c.Side == Side.Hostile);
        p.Text(hostile == 0 ? "No hostiles" : hostile == 1 ? "1 hostile" : $"{hostile} hostiles", 22, p.Height - 20 - text * 1.4f, text * 1.1f, hostile == 0 ? Friendly : Hostile);
    }

    private static void Ship(Pen p, ConsoleView view)
    {
        float u = Unit(p);
        Title(p, "SHIP STATUS", view.Ship?.Name ?? "", u);
        if (view.Ship is not { } s)
            return;
        Row(p, 0, "Speed", $"{s.Speed:0.0} m/s", Bright, u);
        Row(p, 1, "Mass", s.Mass <= 0 ? "anchored" : s.Mass >= 100_000 ? $"{s.Mass / 1000:#,0} t" : $"{s.Mass:#,0} kg", Bright, u);
        Row(p, 2, "Blocks", $"{s.Blocks:#,0}", Bright, u);
        Row(p, 3, "Systems running", $"{s.Working} of {s.Machines}", s.Working < s.Machines ? Warn : Friendly, u);
        Row(p, 4, "Systems damaged", $"{s.Damaged}", s.Damaged > 0 ? Hostile : Friendly, u);
        var enemy = view.Contacts.Where(c => c.Side == Side.Hostile).MinBy(c => c.At.LengthSquared());
        Row(p, 5, "Nearest hostile", enemy == null ? "none" : Metres(enemy.At.Length()), enemy == null ? Friendly : Hostile, u);
    }

    private static void Projection(Pen p, ConsoleView view, HologramView? h)
    {
        float u = Unit(p);
        var s = view.Settings;
        Title(p, "PROJECTION", s.Blueprint.Length == 0 ? "none" : s.Title, u);
        if (h == null || h.Blocks == 0)
        {
            p.Text(h?.Status ?? "", p.Width / 2, p.Height * 0.5f, 30 * u, Dim, 0.5f);
            return;
        }
        Row(p, 0, "Real size", $"{h.Size.X:0.#} x {h.Size.Y:0.#} x {h.Size.Z:0.#} m", Bright, u);
        Row(p, 1, "Blocks", $"{h.Blocks:#,0}", Bright, u);
        Row(p, 3, "Scale", $"{h.Scale * 100:0.#}%", Bright, u);
        Row(p, 2, "Shown size", $"{h.Size.X * h.Scale:0.##} x {h.Size.Y * h.Scale:0.##} x {h.Size.Z * h.Scale:0.##} m", Bright, u);
        Row(p, 4, "State", h.Status.Length > 0 ? h.Status : "Showing", h.Status.Length > 0 ? Warn : Friendly, u, true);
    }

    private static void Title(Pen p, string what, string name, float u)
    {
        p.Text(what, 24, 16 * u, 30 * u, Bright);
        p.Text(p.Fit(name, 30 * u, p.Width * 0.6f), p.Width - 24, 16 * u, 30 * u, Dim, 1);
        p.Line(20, 66 * u, p.Width - 20, 66 * u, Frame);
    }

    /// <summary>The side screens are wide and low: two columns. On the table top there is room for one long one.</summary>
    private static bool Wide(Pen p) => p.Height < p.Width * 0.5f;

    private static float Unit(Pen p) => p.Height / (Wide(p) ? 312f : 416f);

    private static void Row(Pen p, int index, string what, string value, ColorSRGB colour, float u, bool across = false)
    {
        bool two = Wide(p);
        float y = ((two ? 86 : 82) + (two ? index / 2 * 70 : index * 53)) * u, middle = p.Width / 2;
        float left = two && index % 2 == 1 ? middle + 22 : 34, right = two && index % 2 == 0 && !across ? middle - 22 : p.Width - 34;
        p.Text(what, left, y, 30 * u, Dim);
        p.Text(p.Fit(value, 30 * u, right - left - p.Wide(what, 30 * u) - 14), right, y, 30 * u, colour, 1);
    }
}
