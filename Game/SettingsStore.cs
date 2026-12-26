using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Library.Localization;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// Keeps each console's settings in the block's own saved data, behind its name. When the game writes a
/// console (a save, autosave, copy or blueprint) the settings go on the end of the name; when it makes one from
/// saved data they are taken off again, so nobody ever sees them. That way they always belong to the right save and
/// the right block. Without the plugin the block's definition is missing and the game drops the block, name and all.
/// </summary>
internal static class SettingsStore
{
    private static readonly ConditionalWeakTable<FunctionalBlockComponent, ConsoleSettings> Table = new();
    private static FieldInfo? _name;

    public static void Declare(Feature f)
    {
        var ob = new[] { typeof(FunctionalBlockObjectBuilder) };
        f.Postfix(typeof(FunctionalBlockComponent), "Init", typeof(SettingsStore), nameof(InitPostfix), args: ob);
        f.Postfix(typeof(FunctionalBlockComponent), "Serialize", typeof(SettingsStore), nameof(SerializePostfix), args: ob);
        _name = f.NeedField(typeof(FunctionalBlockComponent), "_displayName");
    }

    public static ConsoleSettings Of(FunctionalBlockComponent block) => Table.TryGetValue(block, out var s) ? s : new ConsoleSettings();

    public static void Set(FunctionalBlockComponent block, ConsoleSettings s) => Table.AddOrUpdate(block, s);

    private static bool IsOurs(FunctionalBlockComponent block) => block.Definition?.Guid == ConsoleBlocks.Id;

    private static void InitPostfix(FunctionalBlockComponent __instance)
    {
        if (!IsOurs(__instance))
            return;
        string raw = ((LocalizableText)_name!.GetValue(__instance)!).RawText;
        string plain = ConsoleSettings.Strip(raw);
        if (ConsoleSettings.Read(raw) is { } s)
            Set(__instance, s);
        if (plain != raw)
            _name.SetValue(__instance, string.IsNullOrWhiteSpace(plain) ? __instance.Definition.LocalizableBlockTypeDisplayName : new LocalizableText(plain));
    }

    private static void SerializePostfix(FunctionalBlockComponent __instance, FunctionalBlockObjectBuilder objectBuilder)
    {
        if (IsOurs(__instance) && Table.TryGetValue(__instance, out var s))
            objectBuilder.DisplayName = new LocalizableText(ConsoleSettings.Append(objectBuilder.DisplayName.RawText, s));
    }
}
