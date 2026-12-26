using System.Diagnostics;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Relations;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Extensions;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>Server tick: knows every Console Block, keeps its settings and gathers what its screens show.</summary>
internal static class ConsoleServer
{
    private const double LookEvery = 0.5, CountEvery = 3;

    private sealed class Console
    {
        public required int Id;
        public required PowerableBlockComponent Block;
        public ConsoleSettings Settings = new();
        public ShipStatus? Ship;
        public double NextCount;
    }

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly Dictionary<PowerableBlockComponent, Console> All = new();
    private static Session? _session;
    private static double _nextLook;
    private static int _nextId = 1;
    private static object? _asked;

    public static void Tick(Session server)
    {
        double now = Clock.Elapsed.TotalSeconds;
        if (!ReferenceEquals(server, _session))
        {
            Leave();
            _session = server;
            _nextLook = 0;
        }
        bool changed = false;
        while (ConsoleBoard.Commands.TryDequeue(out var c))
        {
            if (All.Values.FirstOrDefault(x => x.Id == c.Id) is not { } target)
                continue;
            target.Settings = c.Change(target.Settings).Checked();
            SettingsStore.Set(target.Block, target.Settings);
            changed = true;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _asked = null;
            Look(server, now);
        }
        else if (changed)
            ConsoleBoard.Consoles = ConsoleBoard.Consoles.Select(v => All.Values.FirstOrDefault(x => x.Id == v.Id) is { } x ? v with { Settings = x.Settings } : v).ToArray();
        FindSelected(server);
    }

    /// <summary>The world was left.</summary>
    public static void Leave()
    {
        if (_session == null)
            return;
        _session = null;
        All.Clear();
        ConsoleBoard.Commands.Clear();
        ConsoleBoard.Consoles = Array.Empty<ConsoleView>();
        ConsoleBoard.Found = null;
    }

    private static void Look(Session server, double now)
    {
        var seen = new HashSet<PowerableBlockComponent>();
        foreach (var e in server.GetEntitiesOfType<PowerableBlockComponent>())
        {
            var block = e.TryGet<PowerableBlockComponent>();
            if (block?.Definition?.Guid != ConsoleBlocks.Id || block.Grid == null)
                continue;
            seen.Add(block);
            if (All.ContainsKey(block))
                continue;
            var c = All[block] = new Console { Id = _nextId++, Block = block, Settings = SettingsStore.Of(block) };
            Log.Write($"Console {c.Id} on '{block.Grid.DisplayName}': {(c.Settings.Blueprint.Length == 0 ? "no blueprint" : $"'{c.Settings.Title}'")}, {(block.Working ? "working" : "not working")}.");
        }
        foreach (var gone in All.Keys.Where(b => !seen.Contains(b)).ToList())
            All.Remove(gone);

        var views = new List<ConsoleView>(All.Count);
        foreach (var c in All.Values)
        {
            try
            {
                SwitchScreens(c);
                views.Add(View(server, c, now));
            }
            catch (Exception e)
            {
                // one block being taken apart must not stop the others
                Log.Write($"Console {c.Id}: {e.GetType().Name}: {e.Message}");
            }
        }
        ConsoleBoard.Consoles = views;
    }

    /// <summary>The game only draws on a screen that has content, so give ours some; what is drawn is up to ScreenPainter.</summary>
    private static void SwitchScreens(Console c)
    {
        if (c.Block.Entity.TryGet<LcdMultiPanelComponent>() is not { } lcd)
            return;
        for (int i = 0; i < ConsoleSettings.Screens; i++)
            if (c.Settings.Mode(i) != ScreenMode.Game && lcd.GetSurfaceState(i).Content == LcdPanelContent.None)
                lcd.SetSurfaceContent(i, LcdPanelContent.TextAndImage);
    }

    private static ConsoleView View(Session server, Console c, double now)
    {
        var grid = c.Block.Grid;
        var at = c.Block.Entity.Data.GetWorldTransform();
        bool working = c.Block.Working;
        IReadOnlyList<Contact> contacts = Array.Empty<Contact>();
        if (working && Shows(c, ScreenMode.Map, ScreenMode.Ship))
            contacts = Contacts(server, grid, at, c.Settings.Range);
        if (working && Shows(c, ScreenMode.Ship))
            c.Ship = Status(c, grid, now);
        return new ConsoleView(c.Id, c.Settings, c.Block.DisplayName.ToString(), grid.DisplayName.RawText ?? "", c.Block.Entity.Data.GetRelativeTransform().Position,
            at.Position, working, contacts, c.Ship);
    }

    private static bool Shows(Console c, params ScreenMode[] any) => Enumerable.Range(0, ConsoleSettings.Screens).Any(i => any.Contains(c.Settings.Mode(i)));

    private static ShipStatus Status(Console c, CubeGridComponent grid, double now)
    {
        var data = grid.Entity.Data;
        double mass = data.TryGet<RigidBodyMassProperties>(out var m) && m.InvMass > 0 ? 1.0 / m.InvMass : 0;
        float speed = data.TryGet<RigidBodyData>(out var body) ? body.LinearVelocity.Length() : 0;
        if (c.Ship != null && now < c.NextCount)
            return c.Ship with { Mass = mass, Speed = speed };
        c.NextCount = now + CountEvery;
        int blocks = 0, machines = 0, working = 0, damaged = 0;
        grid.VisitAllBlocksWithComponent<CubeBlockComponent>(_ => blocks++);
        grid.VisitAllBlocksWithComponent<FunctionalBlockComponent>(f =>
        {
            machines++;
            if (f.Working)
                working++;
            if (!f.Functional)
                damaged++;
        });
        return new ShipStatus(grid.DisplayName.ToString(), mass, speed, blocks, machines, working, damaged);
    }

    private static List<Contact> Contacts(Session server, CubeGridComponent own, WorldTransform at, float range)
    {
        var found = new List<Contact>();
        var relations = server.SessionComponents.Components.OfType<IRelations>().FirstOrDefault();
        var owner = own.Entity.TryGet<OwnershipComponent>();
        Vector3 speed = own.Entity.Data.TryGet<RigidBodyData>(out var mine) ? mine.LinearVelocity : Vector3.Zero;

        void Add(Entity e, ContactKind kind, string name)
        {
            var place = e.Data.GetWorldTransform();
            float radius = 1;
            var position = place.Position;
            if (kind == ContactKind.Ship && e.Data.TryGet<BoundingBoxData>(out var box))
            {
                radius = (box.BoundingBox.Max - box.BoundingBox.Min).Length() * 0.5f;
                position = WorldTransform.Transform((Vector3D)((box.BoundingBox.Min + box.BoundingBox.Max) * 0.5f), place);
            }
            if (Vector3D.Distance(position, at.Position) - radius > range * 1.5)
                return;   // the table is square: its corners show a little more than the range
            Vector3 velocity = (e.Data.TryGet<RigidBodyData>(out var body) ? body.LinearVelocity : Vector3.Zero) - speed;
            var theirs = e.TryGet<OwnershipComponent>();
            var side = theirs == null || relations == null || owner == null || !theirs.Owner.IsValid() ? Side.Unowned
                : theirs.Owner.Equals(owner.Owner) ? Side.Own
                : relations.GetRelationFromOwners(owner.Owner, theirs.Owner) == RelationState.Hostile ? Side.Hostile : Side.Neutral;
            var turned = Vector3.Transform(velocity, Quaternion.Inverse(at.Orientation));
            found.Add(new Contact(kind, side, name, Placement.Seen(position, at), turned, radius));
        }

        foreach (var e in server.GetEntitiesOfType<CubeGridComponent>())
            if (e.TryGet<CubeGridComponent>() is { } grid && !ReferenceEquals(grid, own))
                Add(e, ContactKind.Ship, grid.DisplayName.ToString());
        foreach (var e in server.GetEntitiesOfType<CharacterComponent>())
            Add(e, ContactKind.Person, "");
        return found;
    }

    /// <summary>The terminal knows blocks by secure ids; find out which console the selected one is.</summary>
    private static void FindSelected(Session server)
    {
        if (ConsoleBoard.Selected is not EntityId key || key.Equals(_asked))
            return;
        _asked = key;
        var entity = server.SessionComponents.Components.OfType<ISecureEntityIds>().FirstOrDefault()?.TryGetEntity(key, null);
        if (entity?.TryGet<PowerableBlockComponent>() is { } block && All.TryGetValue(block, out var c))
            ConsoleBoard.Found = new FoundConsole(key, c.Id);
    }
}
