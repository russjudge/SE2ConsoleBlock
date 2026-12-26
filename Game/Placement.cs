using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2ConsoleBlock.Game;

/// <summary>Where the hologram stands, and how large it is.</summary>
internal static class Placement
{
    /// <summary>The table, in the block's own space: its middle, its top, the gap left above it, and what fits on it.</summary>
    private const float Middle = 0.125f, TableTop = 0.565f, Gap = 0.12f, FitWide = 2.2f, FitHigh = 2.5f;

    /// <summary>A place in the world, in metres along the block's own axes.</summary>
    public static Vector3 Seen(Vector3D at, WorldTransform from) => (Vector3)Vector3D.Transform(at - from.Position, Quaternion.Inverse(from.Orientation));

    /// <summary>As set, or as large as fits the table. Never more than 1.</summary>
    public static float ScaleOf(ConsoleSettings s, Vector3 size)
    {
        if (s.Scale > 0)
            return Math.Min(s.Scale, 1);
        float wide = Math.Max(size.X, size.Z), high = size.Y;
        return Math.Clamp(Math.Min(FitWide / Math.Max(wide, 0.01f), FitHigh / Math.Max(high, 0.01f)), ConsoleSettings.SmallestScale, 1);
    }

    /// <summary>
    /// Of the blueprint's middle, seen from the block. Turned or not, its lowest point is just above the table until the
    /// player moves it.
    /// </summary>
    public static RelativeTransform Pose(ConsoleSettings s, Vector3 size, float scale)
    {
        static RelativeTransform Turn(Vector3 axis, int degrees) => new(Vector3.Zero, Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180));
        var turn = Turn(Vector3.UnitY, s.Yaw) * Turn(Vector3.UnitX, s.Pitch) * Turn(Vector3.UnitZ, s.Roll);
        float High(Vector3 half) => MathF.Abs(RelativeTransform.Transform(half, turn).Y);
        float up = High(new Vector3(size.X / 2, 0, 0)) + High(new Vector3(0, size.Y / 2, 0)) + High(new Vector3(0, 0, size.Z / 2));
        return new RelativeTransform(new Vector3(Middle + s.X, TableTop + Gap + up * scale + s.Y, Middle + s.Z), turn.Orientation);
    }
}
