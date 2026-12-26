using System.Collections.Concurrent;
using Keen.VRage.Library.Mathematics;

namespace SE2ConsoleBlock;

public enum ContactKind { Ship, Person, Asteroid }

public enum Side { Own, Neutral, Hostile, Unowned }

/// <param name="At">From the console, in metres, along the block's own axes: right, up, towards the front screen.</param>
public sealed record Contact(ContactKind Kind, Side Side, string Name, Vector3 At, Vector3 Velocity, float Radius);

/// <param name="Mass">In kg; 0 for something that can't move.</param>
/// <param name="Working">Of its machines (Machines), how many are running.</param>
public sealed record ShipStatus(string Name, double Mass, float Speed, int Blocks, int Machines, int Working, int Damaged);

/// <summary>One Console Block as the server last saw it. Never changed, only replaced.</summary>
/// <param name="Local">Where the block is on its grid; with the grid's name, what finds the player's copy of it.</param>
public sealed record ConsoleView(int Id, ConsoleSettings Settings, string Name, string GridName, Vector3 Local, Vector3D At, bool Working,
    IReadOnlyList<Contact> Contacts, ShipStatus? Ship);

/// <summary>What the client is showing above a console.</summary>
/// <param name="Size">The blueprint's real size in metres.</param>
public sealed record HologramView(string Status, float Scale, Vector3 Size, int Blocks, int LeftOut, bool Ready);

public sealed record BlueprintEntry(string Id, string Title, int Blocks);

/// <summary>Which console a selected block is.</summary>
public sealed record FoundConsole(object Key, int Id);

public sealed record ConsoleCommand(int Id, Func<ConsoleSettings, ConsoleSettings> Change);

/// <summary>Where the threads meet: immutable snapshots one way, a queue of commands the other.</summary>
public static class ConsoleBoard
{
    public static volatile IReadOnlyList<ConsoleView> Consoles = Array.Empty<ConsoleView>();
    /// <summary>Set by the UI: the id the terminal gave the selected Console Block, if one is.</summary>
    public static volatile object? Selected;
    /// <summary>The server's answer to that.</summary>
    public static volatile FoundConsole? Found;
    public static volatile IReadOnlyList<BlueprintEntry> Blueprints = Array.Empty<BlueprintEntry>();
    public static volatile string LibraryStatus = "";
    /// <summary>Set by the UI: read the list of blueprints again, and any blueprint in use.</summary>
    public static volatile bool RefreshWanted;
    public static readonly ConcurrentQueue<ConsoleCommand> Commands = new();
    /// <summary>By console id. Written by the client's tick.</summary>
    public static readonly ConcurrentDictionary<int, HologramView> Holograms = new();
}
