using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using Keen.VRage.Core;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// The plugin's features and every game hook/member each one needs. SE2Core checks everything exists before
/// patching, then patches only complete features (one ON/OFF log line each).
///
///   Block     - the Console Block, added to the game's world definitions as they load.
///   Settings  - each console's settings, kept in its own saved data.
///   Consoles  - the server tick that finds the consoles and gathers what they show.
///   Holograms - the client tick that reads blueprints and draws them above the tables.
///   Screens   - what is on the table top and the two side screens.
///   Panel     - a console's settings on the terminal's Control page, while it is selected there.
/// </summary>
[FeatureDeclarations]
internal static class Hooks
{
    public static Feature Block = null!, Settings = null!, Consoles = null!, Holograms = null!, Screens = null!, Panel = null!;
    private static bool _watchingExit;

    public static void Declare()
    {
        Block = Feature.Define("Console Block", ConsoleBlocks.Declare);
        Settings = Feature.Define("Settings kept with saves", SettingsStore.Declare, Block);
        Consoles = Feature.Define("Consoles", f => f.Prefix(typeof(Scene), "Tick", typeof(Hooks), nameof(SceneTickPrefix)), Settings);
        Holograms = Feature.Define("Holograms", f => f.Postfix(typeof(Scene), "Tick", typeof(Hooks), nameof(SceneTickPostfix)), Consoles);
        Screens = Feature.Define("Screens", Game.Screens.Declare, Holograms);
        Panel = Feature.Define("Console settings on the Control page",
            f => f.Postfix(typeof(BlockControlsScreen), ".ctor", typeof(Hooks), nameof(BlockControlsPostfix)), Consoles);
    }

    /// <summary>Engine thread, 1 Hz (called by the plugin's pump).</summary>
    public static void Tick()
    {
        if (!_watchingExit)
        {
            _watchingExit = true;
            Singleton<VRageCore>.Instance.OnApplicationExiting += OnExit;
        }
        if (Sessions.Server == null || !Consoles.On)
            ConsoleServer.Leave();
        if (Sessions.Client == null || !Holograms.On)
            ConsoleClient.Leave();
    }

    /// <summary>The game's own announcement that it quits, before it takes anything apart. Must never stop it from quitting.</summary>
    private static void OnExit()
    {
        try { ConsoleClient.Exit(); }
        catch (Exception e) { Log.Write($"Cleaning up at exit failed: {e.Message}"); }
    }

    /// <summary>Every scene tick (client, server and others). Must stay cheap for scenes that aren't ours.</summary>
    private static void SceneTickPrefix(Scene __instance)
    {
        var server = Sessions.Server;
        if (server != null && ReferenceEquals(__instance, server.Scene))
            Consoles.Run(() => ConsoleServer.Tick(server));
    }

    /// <summary>After it: the ships are where they will be drawn.</summary>
    private static void SceneTickPostfix(Scene __instance)
    {
        var client = Sessions.Client;
        if (client != null && ReferenceEquals(__instance, client.Scene))
            Holograms.Run(() =>
            {
                BlueprintLibrary.Tick(client);
                ConsoleClient.Tick(client);
            });
    }

    private static void BlockControlsPostfix(BlockControlsScreen __instance) => Panel.Run(() => ConsolePanel.AddTo(__instance));
}
