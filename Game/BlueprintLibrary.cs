using System.Collections.Concurrent;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Extensions;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.DCS.Serialization;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Threading;
using SE2Core;
using KTask = Keen.VRage.Library.Threading.Task;

namespace SE2ConsoleBlock.Game;

/// <summary>One block of a blueprint. The builder is only ever read.</summary>
/// <param name="Grid">Where its own grid is, seen from the blueprint's main one (sub-grids: past a rotor, piston or hinge).</param>
/// <param name="On">Where it is on that grid.</param>
internal sealed record BlueprintBlock(EntityObjectBuilder Builder, CubeBlockDefinition Definition, RelativeTransform Grid, RelativeTransform On);

/// <param name="Box">All its blocks, in metres in the main grid's space.</param>
internal sealed record LoadedBlueprint(string Id, string Title, BlueprintBlock[] Blocks, BoundingBox Box)
{
    public Vector3 Middle => (Box.Min + Box.Max) * 0.5f;
    public Vector3 Size => Box.Max - Box.Min;
}

/// <summary>The player's blueprints, read through the game's own library (which only the client has).</summary>
internal static class BlueprintLibrary
{
    private static readonly ConcurrentDictionary<string, LoadedBlueprint?> Loaded = new();
    private static readonly ConcurrentQueue<string> Wanted = new();
    private static readonly ConcurrentDictionary<string, byte> Asked = new();
    private static ConcurrentDictionary<string, Blueprint> _found = new();
    private static Session? _session;
    private static int _listing;
    private static volatile bool _listed;
    /// <summary>Workshop blueprints are listed too, so one not found by now isn't there.</summary>
    private static volatile bool _listedAll;

    /// <summary>Any thread. False while it is still loading; true with null if it can't be read.</summary>
    public static bool TryGet(string id, out LoadedBlueprint? blueprint)
    {
        if (Loaded.TryGetValue(id, out blueprint))
            return true;
        if (Asked.TryAdd(id, 0))
            Wanted.Enqueue(id);
        return false;
    }

    /// <summary>Client tick.</summary>
    public static void Tick(Session client)
    {
        if (!ReferenceEquals(client, _session))
        {
            _session = client;
            _listed = false;
            Forget();
        }
        if (ConsoleBoard.RefreshWanted && _listing == 0)
        {
            ConsoleBoard.RefreshWanted = false;
            _listed = false;
            Forget();
        }
        if (!_listed)
        {
            if (Interlocked.CompareExchange(ref _listing, 1, 0) == 0)
                ListAsync(client).SkipWait();
            return;
        }
        for (int n = Wanted.Count; n > 0 && Wanted.TryDequeue(out var id); n--)
        {
            if (_found.ContainsKey(id) || _listedAll)
                LoadAsync(client, id).SkipWait();
            else
                Wanted.Enqueue(id);   // may be a workshop one, still being listed
        }
    }

    private static void Forget()
    {
        Loaded.Clear();
        Asked.Clear();
        Wanted.Clear();
    }

    private static async KTask ListAsync(Session client)
    {
        try
        {
            await KTask.SetLifetime(client.Lifetime);
            var library = client.Get<IBlueprints>();
            var found = new ConcurrentDictionary<string, Blueprint>();
            ConsoleBoard.LibraryStatus = "Reading your blueprints...";
            await foreach (var b in library.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal))
                found[b.Id.ToString()] = b;
            Publish(found);
            _found = found;
            _listedAll = false;
            _listed = true;
            try
            {
                await foreach (var b in library.EnumerateAllAsync(UGCEnumerationFlags.IncludeExternal))
                    found.TryAdd(b.Id.ToString(), b);
                Publish(found);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Write($"Workshop blueprints not listed: {e.Message}");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write($"Blueprints not listed: {e}");
            ConsoleBoard.LibraryStatus = "Your blueprints could not be read. See the plugin's log.";
            _listed = true;
        }
        finally
        {
            _listedAll = true;
            Interlocked.Exchange(ref _listing, 0);
        }
    }

    private static void Publish(ConcurrentDictionary<string, Blueprint> found)
    {
        ConsoleBoard.Blueprints = found.Select(p => new BlueprintEntry(p.Key, Title(p.Value), p.Value.Meta.BlockCount))
            .OrderBy(b => b.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
        ConsoleBoard.LibraryStatus = found.IsEmpty ? "No blueprints yet. Make one of your ship first (Ctrl+B)." : "";
    }

    private static string Title(Blueprint b) => b.Meta.BaseMetadata?.Title.ToString() is { Length: > 0 } t ? t : b.Id.ToString();

    private static async KTask LoadAsync(Session client, string id)
    {
        try
        {
            await KTask.SetLifetime(client.Lifetime);
            if (!_found.TryGetValue(id, out var blueprint))
            {
                Loaded[id] = null;
                Log.Write($"Blueprint '{id}' not found.");
                return;
            }
            var grid = await blueprint.TryLoadGridAsync(client.Lifetime);
            Loaded[id] = grid == null ? null : Read(id, Title(blueprint), grid);
            Log.Write(Loaded[id] is { } l ? $"Blueprint '{l.Title}': {l.Blocks.Length} blocks, {l.Size.X:0.#} x {l.Size.Y:0.#} x {l.Size.Z:0.#} m." : $"Blueprint '{id}' could not be loaded.");
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Loaded[id] = null;
            Log.Write($"Blueprint '{id}' failed: {e}");
        }
    }

    private static LoadedBlueprint? Read(string id, string title, BlueprintEntityBundle grid)
    {
        var bundle = grid.Bundle;
        var blocks = new List<BlueprintBlock>();
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (int i = 0; i < bundle.Roots; i++)
        {
            var at = i == 0 ? RelativeTransform.Identity : bundle.GetRelativeTransform(i);
            foreach (var eob in bundle.Builders[i].GetChildren())
            {
                var def = eob.Has<CubeBlockComponent>() ? eob.Definition<CubeBlockComponent, CubeBlockDefinition>() : null;
                if (def == null)
                    continue;
                var on = eob.GetChildTransform();
                blocks.Add(new BlueprintBlock(eob, def, at, on));
                var (low, high) = Cells(def, on);
                for (int c = 0; c < 8; c++)
                {
                    var corner = RelativeTransform.Transform(new Vector3((c & 1) == 0 ? low.X : high.X, (c & 2) == 0 ? low.Y : high.Y, (c & 4) == 0 ? low.Z : high.Z), at);
                    (min, max) = (Vector3.Min(min, corner), Vector3.Max(max, corner));
                }
            }
        }
        return blocks.Count == 0 ? null : new LoadedBlueprint(id, title, blocks.ToArray(), new BoundingBox(min, max));
    }

    /// <summary>The space a block takes on its grid, in metres. Cell n reaches from n - 1/2 to n + 1/2 times 25 cm, and the bounds name the last cell, not the one after it.</summary>
    public static (Vector3 Min, Vector3 Max) Cells(CubeBlockDefinition def, RelativeTransform on)
    {
        var box = def.ComputeBlockBoundsAndRotation(on).Bounds;
        return (((Vector3)box.Min - new Vector3(0.5f)) * 0.25f, ((Vector3)box.Max + new Vector3(0.5f)) * 0.25f);
    }
}
