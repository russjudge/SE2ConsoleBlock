using System.Text;
using System.Text.Json;

namespace SE2ConsoleBlock;

/// <summary>What one of the block's screens shows. Game: whatever is set in the game's own LCD settings.</summary>
public enum ScreenMode { Map, Ship, Projection, Game }

/// <summary>
/// Everything the player sets on one Console Block, but for on/off, which is the block's own switch.
/// Kept with the block itself: see Game\SettingsStore. Moves are in metres and turns in degrees, relative to the block.
/// </summary>
public sealed record ConsoleSettings
{
    public const int Screens = 3;
    public const float SmallestScale = 0.002f, FarthestMove = 200;
    /// <summary>Map radius in metres.</summary>
    public static readonly int[] Ranges = { 250, 500, 1000, 2000, 5000, 10000 };

    /// <summary>The blueprint's folder name (or workshop id): stable, unlike its title.</summary>
    public string Blueprint { get; init; } = "";
    public string Title { get; init; } = "";
    public bool Show { get; init; } = true;
    /// <summary>From where it stands by itself: right, up and towards the front screen.</summary>
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    public int Yaw { get; init; }
    public int Pitch { get; init; }
    public int Roll { get; init; }
    /// <summary>1 is the blueprint's real size, the most there is. 0: as large as fits the table.</summary>
    public float Scale { get; init; }
    public ScreenMode Top { get; init; } = ScreenMode.Map;
    public ScreenMode Front { get; init; } = ScreenMode.Ship;
    public ScreenMode Rear { get; init; } = ScreenMode.Projection;
    public int Range { get; init; } = 1000;

    public ScreenMode Mode(int screen) => screen switch { 0 => Top, 1 => Front, _ => Rear };

    public ConsoleSettings WithMode(int screen, ScreenMode mode) => screen switch
    {
        0 => this with { Top = mode },
        1 => this with { Front = mode },
        _ => this with { Rear = mode },
    };

    /// <summary>The same with every value inside its limits. A projection is never larger than the blueprint.</summary>
    public ConsoleSettings Checked()
    {
        static float Move(float v) => float.IsFinite(v) ? Math.Clamp(v, -FarthestMove, FarthestMove) : 0;
        static int Turn(int v) => (v % 360 + 360) % 360;
        static ScreenMode Known(ScreenMode m, ScreenMode otherwise) => Enum.IsDefined(m) ? m : otherwise;
        return this with
        {
            Blueprint = Blueprint ?? "", Title = Title ?? "",
            X = Move(X), Y = Move(Y), Z = Move(Z), Yaw = Turn(Yaw), Pitch = Turn(Pitch), Roll = Turn(Roll),
            Scale = !float.IsFinite(Scale) || Scale <= 0 ? 0 : Math.Clamp(Scale, SmallestScale, 1),
            Top = Known(Top, ScreenMode.Map), Front = Known(Front, ScreenMode.Ship), Rear = Known(Rear, ScreenMode.Projection),
            Range = Ranges.Contains(Range) ? Range : 1000,
        };
    }

    /// <summary>Marks where a block's name ends and its settings begin. Never typed, never shown.</summary>
    private const string Mark = "\u2063\u2063K1:";

    public static string Append(string? name, ConsoleSettings s) =>
        Strip(name) + Mark + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(s));

    public static string Strip(string? name)
    {
        name ??= "";
        int at = name.IndexOf(Mark, StringComparison.Ordinal);
        return at < 0 ? name : name[..at];
    }

    /// <summary>Null when the name carries no settings, or ones that can't be read.</summary>
    public static ConsoleSettings? Read(string? name)
    {
        int at = name?.IndexOf(Mark, StringComparison.Ordinal) ?? -1;
        if (at < 0)
            return null;
        try
        {
            return JsonSerializer.Deserialize<ConsoleSettings>(Encoding.UTF8.GetString(Convert.FromBase64String(name![(at + Mark.Length)..])))?.Checked();
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return null;
        }
    }
}
