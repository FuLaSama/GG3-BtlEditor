using BtlCore.Fb;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class WideMapTests
{
    static BtlFrontDocument Draft(int width, int height)
    {
        var doc = new BtlFrontDocument { Context = SoftSchema.DefaultContext.WithWideProvinceIndices(), Root = BtlFrontJson.NewTable() };
        var terrain = FrontEdit.EnsureTable(doc.Root, 1);
        terrain.F[0] = FrontEdit.StructFromFbs(doc.Context, "MapBounds", width, height, 0, 0, width, height);
        var tiles = FrontEdit.EnsureVec(terrain, 2, "u16");
        tiles.V.AddRange(Enumerable.Repeat<object>((ushort)0, width * height));
        return doc;
    }

    [Theory]
    [InlineData(32767, false)]
    [InlineData(32768, true)]
    public void File_format_uses_actual_dimensions_even_without_provinces(int width, bool wide)
    {
        var doc = Draft(width, 1);
        var output = FrontToBtl.Build(doc);
        Assert.True(output.Ok);
        Assert.Equal(wide, output.Bytes.AsSpan(4, 4).SequenceEqual("LM32"u8));
        var read = BtlToFront.FromBytes(output.Bytes, doc.Context);
        Assert.True(read.Ok);
        Assert.Equal(wide, read.Document.Context.WideProvinceIndices);
    }

    [Fact]
    public void High_anchor_and_label_survive_binary_and_working_json()
    {
        var doc = Draft(256, 257);
        const int anchor = 65790;
        var strategy = new StrategicMap(doc);
        strategy.Enable(true);
        strategy.Add(anchor);
        strategy.SetLabel(anchor, true);
        var built = FrontToBtl.Build(doc);
        Assert.True(built.Ok);
        foreach (var loaded in new[] {
            BtlToFront.FromBytes(built.Bytes).Document,
            BtlFrontJson.Parse(BtlFrontJson.Serialize(doc)),
            StageJson.LoadJson(StageJson.ToNamed(doc)),
            StageJson.LoadJson(StageJson.ToFieldIds(doc)) })
        {
            var map = new StrategicMap(loaded);
            Assert.True(loaded.Context.WideProvinceIndices);
            Assert.Equal(anchor, map.At(anchor));
            Assert.NotNull(map.Province(anchor));
            Assert.True(map.HasLabel(anchor));
            Assert.Equal(built.Bytes, FrontToBtl.Build(loaded).Bytes);
        }
    }

    [Fact]
    public void Odd_column_crop_keeps_neighbours_and_reanchors_the_surviving_province()
    {
        var doc = Draft(256, 257);
        var map = new StrategicMap(doc);
        map.Enable(true);
        const int anchor = 65790, cutProvince = 65791;
        int kept = 254 * 256 + 251;
        int neighbour = BattleHexGrid.NeighborIndex(256, 257, kept, 2);
        map.Add(anchor);
        map.Add(cutProvince);
        map.Assign([kept, neighbour], anchor);
        map.SetLabel(neighbour, true);
        map.EditProvince(anchor, spy: 4);
        var terrain = (BtlTable)doc.Root.F[1];
        ((BtlVector)terrain.F[2]).V[kept] = (ushort)7;
        ((BtlVector)terrain.F[2]).V[neighbour] = (ushort)9;

        map.Resize(256, 257, -251, -254, 3, 2);
        TerrainEdits.Resize(doc, -251, -254, 3, 2);
        var small = BtlToFront.FromBytes(FrontToBtl.Build(doc).Bytes).Document;
        var result = new StrategicMap(small);
        int newNeighbour = BattleHexGrid.NeighborIndex(3, 2, 0, 2);
        int key = result.At(0);
        Assert.False(small.Context.WideProvinceIndices);
        Assert.True(doc.Context.WideProvinceIndices);
        Assert.Equal("i16", result.Territory.Elem);
        Assert.Equal(key, result.At(newNeighbour));
        Assert.Equal(key, result.At(key));
        Assert.Equal(4, Convert.ToInt32(((BtlScalar)result.Province(key).F[3]).V));
        Assert.True(result.HasLabel(newNeighbour));
        Assert.Single(((BtlVector)((BtlTable)small.Root.F[5]).F[6]).V);
        var garrison = (BtlTable)Assert.Single(((BtlVector)((BtlTable)small.Root.F[6]).F[3]).V);
        Assert.Equal(key, Convert.ToInt32(((BtlScalar)garrison.F[0]).V));
        var tiles = TerrainEdits.Project(small);
        Assert.Equal((ushort)7, tiles[0].Terrain);
        Assert.Equal((ushort)9, tiles[newNeighbour].Terrain);
    }
}
