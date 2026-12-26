using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Armors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Extensions;
using Keen.VRage.Core.Model;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Core.Model.Serialization;
using Keen.VRage.Core.Render;
using Keen.VRage.Game.Armor.Data;
using Keen.VRage.Game.Armor.Systems;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>A block's triangles, in metres round its own origin (armor: round the middle of its shape).</summary>
internal sealed record BlockMesh(Vector3[] Points, Vector3[] Normals, Vector4[] Tangents, HalfVector2[] Uv, int[] Indices, (int Start, int Count, Guid Material)[] Parts)
{
    /// <summary>For armor: the shape's box in half cells. Null for a block with a model.</summary>
    public BoundingBoxI? Armor { get; init; }
}

/// <summary>
/// Reads what the blocks of a blueprint look like from the game's own files. Blocks with a model have it in one piece;
/// armor blocks are put together from sides, the way the game does it. Only on a scene tick: the game's readers use
/// memory ordinary .NET worker threads don't have.
/// </summary>
/// <param name="loaded">The armor shapes the game has in memory anyway. Reading them from file again takes up to 50 ms each.</param>
internal sealed class BlockMeshes(int enoughTriangles, IArmorBlockProvider? loaded)
{
    /// <summary>The paintable metal of ordinary blocks. Armor's own material only works on armor.</summary>
    private static readonly Guid Paint = new("be89c5c3-25ce-42e9-93f9-72ba32c3d8a7");
    private readonly Dictionary<Guid, BlockMesh?> _read = new();
    private readonly Dictionary<ResourceHandle, ArmorBlockSide> _sides = new();
    /// <summary>How far a part may stick out of its block. The stock control seat has something 64 m away in its model.</summary>
    private const float Stray = 3;

    /// <summary>Null if it has no shape that can be read.</summary>
    public BlockMesh? Get(BlueprintBlock block)
    {
        if (_read.TryGetValue(block.Definition.Guid, out var mesh))
            return mesh;
        try
        {
            if (block.Builder.Has<ArmorBlockComponent>())
                mesh = block.Builder.Definition<ArmorBlockComponent, ArmorBlockDefinition>() is { } armor ? ReadArmor(armor.Model) : null;
            else if (block.Builder.Has<BlockModelComponent>())
                mesh = block.Builder.Definition<BlockModelComponent, BlockModelComponentDefinition>() is { } model ? WithoutStrays(ReadModel(model.Model), block.Definition) : null;
        }
        catch (Exception e)
        {
            Log.Write($"No shape for {block.Definition}: {e.GetType().Name}: {e.Message}");
        }
        return _read[block.Definition.Guid] = mesh;
    }

    /// <summary>Where a block's mesh goes on its grid.</summary>
    public static RelativeTransform Place(BlueprintBlock block, BlockMesh mesh)
    {
        if (mesh.Armor is not { } shape)
            return block.On;
        var turn = new RelativeTransform(Vector3.Zero, block.On.Orientation);
        var (a, b) = (RelativeTransform.Transform((Vector3)shape.Min, turn), RelativeTransform.Transform((Vector3)shape.Max, turn));
        return new RelativeTransform(BlueprintLibrary.Cells(block.Definition, block.On).Min - Vector3.Min(a, b) * 0.125f, block.On.Orientation);
    }

    private BlockMesh? ReadModel(ResourceHandle<ModelAsset> file)
    {
        using var reader = ModelSerializationHelper.GetModelReader(file);
        var model = reader.ReadModelData();
        for (int i = 0; ; i++)
        {
            using var lod = reader.ReadLOD(i);
            var v = lod.ReadVertexData();
            if (v.TriangleIndices.Length / 3 > enoughTriangles && i < model.LODs.Length - 1)
                continue;
            var parts = new List<(int, int, Guid)>();
            int at = 0;
            foreach (var p in lod.ReadMeshData().Parts)
            {
                if (model.MaterialAssignments.TryGetValue(p.Material, out var material))
                    parts.Add((at, p.IndicesCount, material));
                at += p.IndicesCount;
            }
            if (parts.Count == 0)
                return null;
            var normals = new Vector3[v.Vertices.Length];
            var tangents = new Vector4[v.Vertices.Length];
            for (int n = 0; n < normals.Length; n++)
                (normals[n], tangents[n]) = (VertexFormatHelper.UnpackNormal(v.Normals[n]), VertexFormatHelper.UnpackTangentSign(v.Tangents[n]));
            return new BlockMesh(v.Vertices, normals, tangents, v.TexCoords, v.TriangleIndices, parts.ToArray());
        }
    }

    private static BlockMesh? WithoutStrays(BlockMesh? mesh, CubeBlockDefinition block)
    {
        if (mesh == null)
            return null;
        var (min, max) = BlueprintLibrary.Cells(block, RelativeTransform.Identity);
        (min, max) = (min - new Vector3(Stray), max + new Vector3(Stray));
        bool Near(Vector3 p) => p.X >= min.X && p.Y >= min.Y && p.Z >= min.Z && p.X <= max.X && p.Y <= max.Y && p.Z <= max.Z;
        if (mesh.Points.All(Near))
            return mesh;
        var indices = new List<int>();
        var parts = new List<(int, int, Guid)>();
        foreach (var (start, count, material) in mesh.Parts)
        {
            int first = indices.Count;
            for (int i = start; i + 2 < start + count; i += 3)
                if (Near(mesh.Points[mesh.Indices[i]]) && Near(mesh.Points[mesh.Indices[i + 1]]) && Near(mesh.Points[mesh.Indices[i + 2]]))
                    indices.AddRange([mesh.Indices[i], mesh.Indices[i + 1], mesh.Indices[i + 2]]);
            if (indices.Count > first)
                parts.Add((first, indices.Count - first, material));
        }
        // the points themselves count for the size of the whole, so those left over go to the middle
        var points = mesh.Points.Select(p => Near(p) ? p : (min + max) * 0.5f).ToArray();
        return parts.Count == 0 ? null : mesh with { Points = points, Indices = indices.ToArray(), Parts = parts.ToArray() };
    }

    private BlockMesh? ReadArmor(ResourceHandle file)
    {
        var model = loaded?.GetArmorBlockModel(file) ?? (Open(file) is { } handle ? ArmorBlockModel.Load(handle) : null);
        if (model == null)
            return null;
        List<Vector3> points = [], normals = [];
        List<Vector4> tangents = [];
        List<HalfVector2> uv = [];
        List<int> indices = [];
        foreach (var side in model.Root.Sides)
        {
            if (!_sides.TryGetValue(side.SrcSide, out var source))
            {
                source = loaded?.GetArmorBlockSide(side.SrcSide) ?? (Open(side.SrcSide) is { } sideFile ? ArmorBlockSide.Load(sideFile) : null);
                if (source == null)
                    continue;
                _sides[side.SrcSide] = source;
            }
            if (!source.Nodes.TryGetValue(side.SrcPlace, out var node) || node.LODs.IsDefaultOrEmpty)
                continue;
            int most = enoughTriangles / Math.Max(1, model.Root.Sides.Length), pick = 0;
            while (pick < node.LODs.Length - 1 && node.LODs[pick].Indices.Length / 3 > most)
                pick++;
            var mesh = node.LODs[pick];
            var place = new RelativeTransform((Vector3)side.Offset * 0.125f, side.Rotation.GetQuaternion());
            var turn = new RelativeTransform(Vector3.Zero, place.Orientation);
            int first = points.Count;
            foreach (var v in mesh.Vertices)
            {
                var n = RelativeTransform.Transform(VertexFormatHelper.UnpackNormal(v.Normal), turn);
                points.Add(RelativeTransform.Transform(VertexFormatHelper.UnpackPosition(v.Position), place));
                normals.Add(n);
                var along = Vector3.Normalize(Vector3.Cross(MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, n));
                tangents.Add(new Vector4(along.X, along.Y, along.Z, 1));
                uv.Add(v.TexCoord);
            }
            foreach (int i in mesh.Indices)
                indices.Add(first + i);
        }
        return indices.Count == 0 ? null
            : new BlockMesh(points.ToArray(), normals.ToArray(), tangents.ToArray(), uv.ToArray(), indices.ToArray(), [(0, indices.Count, Paint)]) { Armor = model.BoundingBox };
    }

    private static FileHandle? Open(ResourceHandle file) =>
        Singleton<FileSystem>.Instance.ContentCache.TryTranslateResourceHandle(file, out var handle) ? handle : null;
}
