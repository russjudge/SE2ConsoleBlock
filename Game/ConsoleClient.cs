using System.Diagnostics;
using Keen.Game2.Client.GameSystems.Render;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render.Lcd;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Extensions;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Game.Armor.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Render.Materials.Templates;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// Client tick: draws the holograms and keeps the screens fresh. A hologram is only a picture: no grid, no blocks and none
/// of the game's own projections, so there is nothing a welder could act on and nothing to bump into.
/// </summary>
internal static class ConsoleClient
{
    private const int FindEvery = 20, DrawEvery = 10;
    private const double WorkMs = 4;

    private sealed class Console
    {
        public required int Id;
        public required ConsoleView View;
        /// <summary>The player's copy of the block.</summary>
        public Entity? Block;
        public HologramModel? Model;
        public RootEntity Root;
        public readonly List<(HologramModel.Piece Piece, ModelEntity Entity)> Shown = new();
        public float ShownScale;
        /// <summary>The next size, made piece by piece while the last one is still shown.</summary>
        public readonly List<HologramModel.Piece> Making = new();
        public float MakingScale;
        public int MadeOf;
        public bool Failed;
    }

    private static readonly Dictionary<int, Console> All = new();
    private static readonly Dictionary<Entity, Console> ByBlock = new();
    private static Session? _client;
    private static long _tick;
    private static bool _said, _exiting;

    public static void Tick(Session client)
    {
        if (_exiting)
            return;
        if (!ReferenceEquals(client, _client))
            Leave();
        _client = client;
        var views = ConsoleBoard.Consoles;
        if (views.Count == 0 && All.Count == 0)
            return;
        _tick++;

        foreach (var gone in All.Values.Where(c => views.All(v => v.Id != c.Id)).ToList())
            Drop(gone);
        foreach (var v in views)
        {
            if (All.TryGetValue(v.Id, out var c))
                c.View = v;
            else
                All[v.Id] = new Console { Id = v.Id, View = v };
        }
        if (_tick % FindEvery == 1)
            FindBlocks(client);

        long until = Stopwatch.GetTimestamp() + (long)(WorkMs / 1000 * Stopwatch.Frequency);
        foreach (var c in All.Values)
        {
            if (c.Block?.CompositionData == null)
            {
                Unshow(c);
                continue;
            }
            Update(c, until);
        }
        Screens.Tick(client, _tick);
        if (_tick % DrawEvery == 0)
            foreach (var c in All.Values)
                if (c.Block?.CompositionData != null && c.View.Working && c.Block.TryGet<LcdPanelSurfaceRenderComponent>() is { } screens)
                    Screens.Redraw(screens, (int)(_tick / DrawEvery % ConsoleSettings.Screens));
    }

    /// <summary>What the console drawing on this block's screens knows, if it is one of ours.</summary>
    public static ConsoleView? ViewOf(Entity block)
    {
        lock (ByBlock)
            return ByBlock.TryGetValue(block, out var c) ? c.View : null;
    }

    /// <summary>Client and server blocks share no id: the same ship's name and the same spot on it, and of those the nearest.</summary>
    private static void FindBlocks(Session client)
    {
        var free = new List<(Entity Entity, string Grid, Vector3 Local, Vector3D At)>();
        foreach (var e in client.GetEntitiesOfType<PowerableBlockComponent>())
        {
            var block = e.TryGet<PowerableBlockComponent>();
            if (e.CompositionData != null && block?.Definition?.Guid == ConsoleBlocks.Id && block.Grid != null)
                free.Add((e, block.Grid.DisplayName.RawText ?? "", e.Data.GetRelativeTransform().Position, e.Data.GetWorldTransform().Position));
        }
        lock (ByBlock)
        {
            ByBlock.Clear();
            foreach (var c in All.Values)
            {
                Entity? best = null;
                double nearest = 60 * 60;   // a fast ship is some metres ahead on the server
                foreach (var f in free)
                {
                    if (f.Grid != c.View.GridName || (f.Local - c.View.Local).LengthSquared() > 0.01f)
                        continue;
                    if (ReferenceEquals(f.Entity, c.Block))
                    {
                        best = f.Entity;   // found before and still right, however far ahead the server is
                        break;
                    }
                    if ((f.At - c.View.At).LengthSquared() is var d && d < nearest)
                        (best, nearest) = (f.Entity, d);
                }
                c.Block = best;
                if (best != null)
                    ByBlock[best] = c;
            }
        }
    }

    private static void Update(Console c, long until)
    {
        var s = c.View.Settings;
        if (s.Blueprint.Length == 0 || !s.Show || !c.View.Working)
        {
            Unshow(c);
            if (s.Blueprint.Length == 0)
                c.Model = null;
            Say(c, s.Blueprint.Length == 0 ? "No blueprint chosen." : !s.Show ? "Hidden." : "The console is switched off, damaged or without power.");
            return;
        }
        if (!BlueprintLibrary.TryGet(s.Blueprint, out var blueprint))
        {
            Unshow(c);
            Say(c, "Reading the blueprint...");
            return;
        }
        if (blueprint == null)
        {
            Unshow(c);
            c.Model = null;
            Say(c, "This blueprint can't be read. It may have been deleted.");
            return;
        }
        if (!ReferenceEquals(c.Model?.Blueprint, blueprint))
        {
            Unshow(c);
            c.Model = new HologramModel(blueprint, Armor());
            c.Failed = false;
        }
        if (c.Failed)
        {
            Say(c, "This blueprint can't be shown. See the plugin's log.");
            return;
        }
        var model = c.Model!;
        float scale = Placement.ScaleOf(s, blueprint.Size);
        try
        {
            if (!model.Work(until))
                Say(c, $"Preparing... {model.Percent}%");
            else
            {
                if (c.ShownScale != scale)
                    Resize(c, model, scale, until);
                Say(c, c.Shown.Count > 0 ? "" : c.ShownScale == scale ? "Nothing in this blueprint can be shown." : "Preparing...");
            }
            if (c.Shown.Count > 0)
                Move(c, Placement.Pose(s, blueprint.Size, c.ShownScale));
        }
        catch (Exception e)
        {
            // an odd blueprint must not take the screens and the other consoles down with it
            Log.Write($"Blueprint '{blueprint.Title}' can't be shown: {e}");
            c.Failed = true;
            Unshow(c);
        }
    }

    private static IArmorBlockProvider? Armor()
    {
        try { return _client!.Get<IArmorBlockProvider>(); }
        catch (Exception e)
        {
            Log.Write($"The game's armor shapes aren't at hand ({e.GetType().Name}); reading them from file.");
            return null;
        }
    }

    private static void Resize(Console c, HologramModel model, float scale, long until)
    {
        if (c.MakingScale != scale)
        {
            Discard(c);
            c.MakingScale = scale;
        }
        while (c.MadeOf < model.Pieces)
        {
            if (Stopwatch.GetTimestamp() >= until)
                return;
            if (model.Make(c.MadeOf++, scale) is { } piece)
                c.Making.Add(piece);
        }
        var old = c.Shown.ToList();
        c.Shown.Clear();
        var render = RenderEngineComponent.Instance.RenderContracts;
        if (!c.Root.Id.IsValid)
            c.Root = render.CreateRootEntity("Console hologram", c.Block!.Data.GetWorldTransform());
        var pose = Placement.Pose(c.View.Settings, model.Blueprint.Size, scale);
        while (c.Making.Count > 0)
        {
            var piece = c.Making[^1];
            c.Making.RemoveAt(c.Making.Count - 1);
            var entity = render.CreateModelEntity("Console hologram", piece.Model, pose, c.Root, RenderFlags.Visible);
            c.Shown.Add((piece, entity));
            if (piece.Colour is { } colour)
                entity.SetEntityCustomData<ColoringCustomData>(new ColoringCustomData { PrimaryColoringHSV = colour });
            ProjectionDefinition.Any().Apply(entity);   // the game's own hologram look
        }
        foreach (var (piece, entity) in old)
        {
            entity.Dispose();
            piece.Model.Dispose();
        }
        c.ShownScale = scale;
        c.MakingScale = 0;
        c.MadeOf = 0;
        if (!_said)
        {
            _said = true;
            Log.Write($"First hologram: '{model.Blueprint.Title}' at {scale:0.###}, {c.Shown.Count} pieces, {model.LeftOut} blocks left out.");
        }
    }

    private static void Move(Console c, RelativeTransform pose)
    {
        c.Root.UpdateTransform(c.Block!.Data.GetWorldTransform());
        foreach (var (_, entity) in c.Shown)
            entity.UpdateTransform(pose);
    }

    private static void Say(Console c, string status)
    {
        var b = c.Model?.Blueprint;
        var view = new HologramView(status, b == null ? 0 : Placement.ScaleOf(c.View.Settings, b.Size), b?.Size ?? Vector3.Zero, b?.Blocks.Length ?? 0, c.Model?.LeftOut ?? 0, c.Shown.Count > 0);
        if (!ConsoleBoard.Holograms.TryGetValue(c.Id, out var old) || old != view)
            ConsoleBoard.Holograms[c.Id] = view;
    }

    private static void Discard(Console c)
    {
        foreach (var p in c.Making)
            p.Model.Dispose();
        c.Making.Clear();
        c.MadeOf = 0;
        c.MakingScale = 0;
    }

    /// <summary>Takes the picture away; what was worked out for it is kept.</summary>
    private static void Unshow(Console c)
    {
        Discard(c);
        foreach (var (piece, entity) in c.Shown)
        {
            entity.Dispose();
            piece.Model.Dispose();
        }
        c.Shown.Clear();
        c.ShownScale = 0;
        if (c.Root.Id.IsValid)
            c.Root.Dispose();
        c.Root = default;
    }

    private static void Drop(Console c)
    {
        Unshow(c);
        All.Remove(c.Id);
        ConsoleBoard.Holograms.TryRemove(c.Id, out _);
        lock (ByBlock)
            foreach (var key in ByBlock.Where(p => ReferenceEquals(p.Value, c)).Select(p => p.Key).ToList())
                ByBlock.Remove(key);
    }

    /// <summary>The game is about to quit. The renderer still listens now; soon it is closed, and then giving the models
    /// back crashes the game, and so does not having given them back.</summary>
    public static void Exit()
    {
        if (_exiting)
            return;
        _exiting = true;
        Leave();
    }

    /// <summary>The world was left, or drawing is switched off.</summary>
    public static void Leave()
    {
        if (_client == null)
            return;
        _client = null;
        if (RenderEngineComponent.Instance is { CommandBuffer.IsCommitted: false })
            foreach (var c in All.Values)
                Unshow(c);
        else
            Log.Write("The renderer was closed before the holograms were cleaned up.");
        All.Clear();
        ConsoleBoard.Holograms.Clear();
        lock (ByBlock)
            ByBlock.Clear();
    }
}
