using System.Reflection;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render.Lcd;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.ProceduralGeneration;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Voxels.Components;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// Puts our pictures on the block's three screens. They are ordinary screens of the game: it decides when one is on, near
/// enough and worth the memory. When it has drawn its own content on one of ours, we paint over that.
/// </summary>
internal static class Screens
{
    private static FieldInfo? _surfaces;
    private static Action<LcdPanelSurfaceRenderComponent, LcdPanelSurfaceContext>? _rebuild;
    /// <summary>Whose screen is being drawn on this thread: the drawing itself isn't told.</summary>
    [ThreadStatic] private static LcdPanelSurfaceRenderComponent? _drawing;
    private static volatile IReadOnlyList<Vector3D> _asteroids = Array.Empty<Vector3D>();

    public static void Declare(Feature f)
    {
        f.Prefix(typeof(LcdPanelSurfaceRenderComponent), "RebuildSurfaceContent", typeof(Screens), nameof(RebuildPrefix));
        f.Postfix(typeof(LcdContentRendererSessionComponent), "Render", typeof(Screens), nameof(RenderPostfix));
        _surfaces = f.NeedField(typeof(LcdPanelSurfaceRenderComponent), "_surfaces");
        _rebuild = (f.NeedMethod(typeof(LcdPanelSurfaceRenderComponent), "RebuildSurfaceContent") as MethodInfo)?.CreateDelegate<Action<LcdPanelSurfaceRenderComponent, LcdPanelSurfaceContext>>();
    }

    private static void RebuildPrefix(LcdPanelSurfaceRenderComponent __instance) => _drawing = __instance;

    private static void RenderPostfix(IDrawBatch batch, LcdPanelSurfaceContext surface)
    {
        var owner = _drawing;
        _drawing = null;
        if (owner == null || ConsoleClient.ViewOf(owner.Entity) is not { } view)
            return;
        var mode = view.Settings.Mode(surface.SurfaceIndex);
        if (mode == ScreenMode.Game)
            return;
        var size = surface.Definition.Resolution;
        bool onItsSide = surface.State.Orientation is LcdScreenOrientation.Deg90 or LcdScreenOrientation.Deg270;
        var font = RenderEngineComponent.Instance.RenderContracts.GetUISystem().GetFont(surface.State.Font);
        var pen = new Pen(batch, font, onItsSide ? size.Y : size.X, onItsSide ? size.X : size.Y);
        ConsoleBoard.Holograms.TryGetValue(view.Id, out var hologram);
        ScreenPictures.Draw(pen, mode, view, hologram, mode == ScreenMode.Map ? Rocks(owner.Entity.Data.GetWorldTransform(), view.Settings.Range) : []);
    }

    /// <summary>Client tick.</summary>
    public static void Redraw(LcdPanelSurfaceRenderComponent screens, int which) => Hooks.Screens.Run(() =>
    {
        if (_surfaces?.GetValue(screens) is LcdPanelSurfaceContext[] all && which < all.Length && all[which].CurrentMaterialState == LcdPanelRenderState.CustomRender)
            _rebuild!(screens, all[which]);
    });

    /// <summary>Client tick: only the client knows of asteroids further off.</summary>
    public static void Tick(Session client, long tick)
    {
        if (tick % 120 != 1)
            return;
        Hooks.Screens.Run(() =>
        {
            var found = new List<Vector3D>();
            foreach (var e in client.GetEntitiesOfType<ProceduralVoxelEntityComponent>())
            {
                try
                {
                    VoxelStorageComponentBase? rock = null;
                    bool planet = false;
                    foreach (var part in e.Components)
                    {
                        planet |= part is VoxelPlanetComponent;
                        rock ??= part as VoxelStorageComponentBase;
                    }
                    if (planet || rock?.Storage == null)
                        continue;
                    var cells = rock.Storage.Size;
                    // despite its name, this is where the storage's corner is
                    found.Add(WorldTransform.Transform(new Vector3D(cells.X, cells.Y, cells.Z) * (rock.VoxelSize * 0.5), rock.ComputeCenteredTransform()));
                }
                catch
                {
                    // one that is just streaming out
                }
            }
            _asteroids = found;
        });
    }

    private static List<Contact> Rocks(WorldTransform console, float range)
    {
        var near = new List<Contact>();
        foreach (var at in _asteroids)
            if (Vector3D.Distance(at, console.Position) < range * 1.5)
                near.Add(new Contact(ContactKind.Asteroid, Side.Unowned, "", Placement.Seen(at, console), Vector3.Zero, 0));
        return near;
    }
}
