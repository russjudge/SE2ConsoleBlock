using System.Diagnostics;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Render;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Core.Render.Data;
using Keen.VRage.Core.Render.Materials;
using Keen.VRage.Game.Armor.Systems;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.Data.VertexFormat;
using Keen.VRage.Render.EngineComponents;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// A whole blueprint melted together into a few large meshes, one or more per paint colour, a few milliseconds a tick.
/// They are kept at real size round the blueprint's middle; the renderer can't scale, so each scale gets its own copy.
/// </summary>
internal sealed class HologramModel(LoadedBlueprint blueprint, IArmorBlockProvider? armor)
{
    /// <summary>More than this in all isn't drawn; a big ship gets coarser blocks long before.</summary>
    private const int MostTriangles = 1_500_000, AimFor = 700_000;
    private const int PieceVertices = 40_000;

    private sealed class Pile(ColorHSV? colour)
    {
        public readonly ColorHSV? Colour = colour;
        public readonly List<Vector3> Points = new();
        public readonly List<VertexFormatNormalTangentPacked> Normals = new();
        public readonly List<HalfVector2> Uv = new();
        public readonly Dictionary<Guid, List<int>> Indices = new();
    }

    public sealed record Piece(RuntimeModel Model, ColorHSV? Colour);

    private readonly BlockMeshes _meshes = new(Math.Clamp(AimFor / Math.Max(1, blueprint.Blocks.Length), 150, 8000), armor);
    private readonly Dictionary<ColorHSV, Pile> _painted = new();
    private Pile? _plain;
    private readonly List<Pile> _done = new();
    private int _next, _triangles;

    public LoadedBlueprint Blueprint => blueprint;
    public int LeftOut { get; private set; }
    public bool Ready { get; private set; }
    public int Pieces => _done.Count;
    public int Percent => blueprint.Blocks.Length == 0 ? 100 : _next * 100 / blueprint.Blocks.Length;

    /// <summary>Works until the time is up. True once all of it is ready.</summary>
    public bool Work(long until)
    {
        while (!Ready && Stopwatch.GetTimestamp() < until)
        {
            if (_next < blueprint.Blocks.Length && _triangles < MostTriangles)
            {
                if (!Add(blueprint.Blocks[_next]))
                    LeftOut++;
                _next++;
                continue;
            }
            LeftOut += blueprint.Blocks.Length - _next;
            _next = blueprint.Blocks.Length;
            _done.AddRange(_painted.Values);
            if (_plain != null)
                _done.Add(_plain);
            _painted.Clear();
            _plain = null;
            Ready = true;
        }
        return Ready;
    }

    private bool Add(BlueprintBlock block)
    {
        if (_meshes.Get(block) is not { } mesh)
            return false;
        var pile = PileFor(block.Builder.OB<CubeBlockComponent, CubeBlockObjectBuilder>()?.Color);
        var at = block.Grid * BlockMeshes.Place(block, mesh);
        var turn = new RelativeTransform(Vector3.Zero, at.Orientation);
        int first = pile.Points.Count;
        for (int i = 0; i < mesh.Points.Length; i++)
        {
            var t = mesh.Tangents[i];
            var along = RelativeTransform.Transform(new Vector3(t.X, t.Y, t.Z), turn);
            pile.Points.Add(RelativeTransform.Transform(mesh.Points[i], at) - blueprint.Middle);
            pile.Normals.Add(new VertexFormatNormalTangentPacked(VertexFormatHelper.PackNormalB4(RelativeTransform.Transform(mesh.Normals[i], turn)),
                VertexFormatHelper.PackTangentSignB4(new Vector4(along.X, along.Y, along.Z, t.W))));
            pile.Uv.Add(i < mesh.Uv.Length ? mesh.Uv[i] : default);
        }
        foreach (var (start, count, material) in mesh.Parts)
        {
            if (!pile.Indices.TryGetValue(material, out var list))
                pile.Indices[material] = list = new List<int>();
            for (int i = start; i < start + count; i++)
                list.Add(first + mesh.Indices[i]);
            _triangles += count / 3;
        }
        if (pile.Points.Count >= PieceVertices)
        {
            _done.Add(pile);
            if (pile.Colour is { } c)
                _painted.Remove(c);
            else
                _plain = null;
        }
        return true;
    }

    private Pile PileFor(ColorHSV? colour)
    {
        if (colour is not { } c)
            return _plain ??= new Pile(null);
        if (!_painted.TryGetValue(c, out var pile))
            _painted[c] = pile = new Pile(c);
        return pile;
    }

    /// <summary>Hands one piece to the renderer. Null if nothing of it can be drawn. The caller has to dispose it.</summary>
    public Piece? Make(int index, float scale)
    {
        var pile = _done[index];
        int total = pile.Indices.Values.Sum(l => l.Count);
        var data = new RuntimeMeshData<VertexFormatPositionUV0Packed, VertexFormatNormalTangentPacked, VertexFormatNull>($"Console hologram {blueprint.Id} {index}", pile.Points.Count, total, pile.Points.Count);
        var points = data.VertexStream0;
        var normals = data.VertexStream1;
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (int i = 0; i < pile.Points.Count; i++)
        {
            var p = pile.Points[i] * scale;
            (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
            points.Add(new VertexFormatPositionUV0Packed(p, pile.Uv[i]));
            normals.Add(pile.Normals[i]);
        }
        var indices = data.Indices;
        var parts = data.SubParts;
        int start = 0;
        foreach (var (material, list) in pile.Indices)
        {
            foreach (int i in list)
                indices.Add(i);
            if (Singleton<DefinitionManager>.Instance.TryGetDefinition<MaterialDefinition>(material, out var found))
                parts.Add(new IRuntimeMeshData.SubPart { Name = StringId.Get("Part" + parts.Count), IndexStart = start, IndicesCount = list.Count, Material = found, CullingCone = BackfaceCullingCone.CullNone });
            start += list.Count;
        }
        if (parts.Count == 0)
        {
            data.Dispose();
            return null;
        }
        data.AABB = new BoundingBox(min, max);
        var model = RenderEngineComponent.Instance.RenderContracts.CreateRuntimeModel(data, RenderRuntimeDataType.Unknown);
        return model.IsValid ? new Piece(model, pile.Colour) : null;
    }
}
