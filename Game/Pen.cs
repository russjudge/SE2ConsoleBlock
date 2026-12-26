using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;

namespace SE2ConsoleBlock.Game;

/// <summary>The few shapes our screens are made of, in pixels from the top left.</summary>
internal sealed class Pen(IDrawBatch batch, Font font, float width, float height)
{
    public float Width => width;
    public float Height => height;

    public void Fill(float x, float y, float w, float h, ColorSRGB colour) => Shape(colour, new(x, y), new(x, y + h), new(x + w, y + h), new(x + w, y));

    /// <summary>Corners in order, going the same way round as Fill's.</summary>
    public void Shape(ColorSRGB colour, params Vector2[] corners)
    {
        Span<QuadraticBezier2> edges = stackalloc QuadraticBezier2[corners.Length];
        for (int i = 0; i < corners.Length; i++)
            edges[i] = new QuadraticBezier2(corners[i], corners[(i + 1) % corners.Length]);
        batch.DrawFill(edges, colour, null, ignoreBounds: true);
    }

    public void Line(float x0, float y0, float x1, float y1, ColorSRGB colour, float thick = 2) =>
        batch.DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), colour, thick, ignoreBounds: true);

    public void Outline(ColorSRGB colour, float thick, params Vector2[] corners)
    {
        for (int i = 0; i < corners.Length; i++)
            Line(corners[i].X, corners[i].Y, corners[(i + 1) % corners.Length].X, corners[(i + 1) % corners.Length].Y, colour, thick);
    }

    public void Circle(float x, float y, float radius, ColorSRGB colour, float thick = 2)
    {
        const int sides = 48;
        var corners = new Vector2[sides];
        for (int i = 0; i < sides; i++)
            corners[i] = new Vector2(x + radius * MathF.Cos(i * MathF.Tau / sides), y + radius * MathF.Sin(i * MathF.Tau / sides));
        Outline(colour, thick, corners);
    }

    public float Wide(string text, float size) => text.Length == 0 ? 0 : font.MeasureString(text).X * size / font.EmSizePx;

    /// <param name="align">0: x is its left edge, 0.5: its middle, 1: its right edge.</param>
    public void Text(string text, float x, float y, float size, ColorSRGB colour, float align = 0)
    {
        if (text.Length > 0)
            batch.DrawString(font, new Vector2(x - Wide(text, size) * align, y), colour, text, size / font.EmSizePx, true);
    }

    /// <summary>Cut short with dots if it is too long.</summary>
    public string Fit(string text, float size, float most)
    {
        if (Wide(text, size) <= most)
            return text;
        int n = text.Length;
        while (n > 1 && Wide(text[..n] + "...", size) > most)
            n--;
        return text[..n] + "...";
    }
}
