using BtlCore.Fb;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class RiverToolTests
{
    const int Width = 7, Height = 7;
    const string Tool = "connect_rivers";

    static int Neighbor(int index, int direction) => BattleHexGrid.NeighborIndex(Width, Height, index, direction);

    static BtlFrontDocument Map(Action<TerrainEdits.Cell[]> draw)
    {
        var doc = new BtlFrontDocument { Root = BtlFrontJson.NewTable(), Context = SoftSchema.DefaultContext };
        var map = FrontEdit.EnsureTable(doc.Root, 1);
        FrontEdit.SetField(map, 0, FrontEdit.StructFromFbs("Size", (ushort)Width, (ushort)Height,
            (ushort)0, (ushort)0, (ushort)Width, (ushort)Height));
        var cells = Enumerable.Range(0, Width * Height).Select(_ => new TerrainEdits.Cell { Terrain = 0x202b }).ToArray();
        draw(cells);
        TerrainEdits.Store(doc, cells);
        return doc;
    }

    static BtlStruct Layer(byte id, byte variant, sbyte dx = 0, sbyte dy = 0) =>
        FrontEdit.StructFromFbs("TerrainLayer", id, variant, dx, dy);
    static void SetMain(TerrainEdits.Cell cell, byte id, byte variant, sbyte dx = 0, sbyte dy = 0)
    {
        cell.Terrain |= 2048;
        cell.Main = Layer(id, variant, dx, dy);
    }
    static void Decor(TerrainEdits.Cell cell, byte id, byte variant, sbyte dx = 0, sbyte dy = 0)
    {
        cell.Terrain |= 1024;
        cell.Decor = Layer(id, variant, dx, dy);
    }
    static void Check(BtlStruct layer, params int[] values)
    {
        Assert.NotNull(layer);
        Assert.Equal(values, layer.V.Select(Convert.ToInt32).ToArray());
    }
    static ScriptHost Host()
    {
        var host = new ScriptHost();
        EditorScripts.Load(host, "tools/一键连接河流.lua");
        return host;
    }

    [Fact]
    public void Adjacent_strokes_join_on_all_six_edges_of_even_and_odd_columns()
    {
        var host = Host();
        foreach (int start in new[] { 23, 24 })
        for (int d = 0; d < 6; d++)
        {
            int end = Neighbor(start, d), back = (d + 3) % 6;
            var doc = Map(cells => { SetMain(cells[start], 46, 1); SetMain(cells[end], 46, 1); });
            host.Load(doc);
            host.RunTool(Tool);
            var cells = TerrainEdits.Project(doc);
            Check(cells[start].Main, 46, d == 0 ? 1 : d * 2, 0, 0);
            Check(cells[end].Main, 46, back == 0 ? 1 : back * 2, 0, 0);
        }
    }

    [Fact]
    public void Repairs_a_fork_and_round_trips_while_preserving_other_layers_offsets_and_history()
    {
        const int junction = 23;
        int[] tips = { Neighbor(junction, 0), Neighbor(junction, 2), Neighbor(junction, 4) };
        var doc = Map(cells =>
        {
            SetMain(cells[junction], 46, 2, -2, 3);
            Decor(cells[junction], 17, 4, 11, -8);
            cells[junction].Terrain |= 4096;
            cells[junction].Secondary = Layer(46, 1, -7, 9);
            foreach (int tip in tips) SetMain(cells[tip], 46, 0);
            SetMain(cells[Neighbor(junction, 1)], 46, 255);
        });
        var host = Host();
        host.Load(doc);
        var before = BtlFrontJson.CloneDocument(doc);
        var expected = BtlFrontJson.CloneDocument(doc);
        var expectedCells = TerrainEdits.Project(expected);
        SetMain(expectedCells[junction], 48, 0, -2, 3);
        SetMain(expectedCells[tips[0]], 46, 6);
        SetMain(expectedCells[tips[1]], 46, 10);
        SetMain(expectedCells[tips[2]], 46, 2);
        TerrainEdits.Store(expected, expectedCells);

        host.RunTool(Tool);
        Assert.True(BtlFrontJson.ContentEquals(expected, doc));
        host.RunTool(Tool);
        Assert.Equal(1, host.UndoFrames);
        Assert.True(doc.Editing.Undo());
        Assert.True(BtlFrontJson.ContentEquals(before, doc));
        Assert.True(doc.Editing.Redo());
        Assert.True(BtlFrontJson.ContentEquals(expected, doc));
        var built = FrontToBtl.Build(doc);
        Assert.True(built.Ok);
        Check(TerrainEdits.Project(BtlToFront.FromBytes(built.Bytes, doc.Context).Document)[junction].Main, 48, 0, -2, 3);
    }

    [Fact]
    public void Matches_all_67_hand_picked_variants_to_exactly_their_water_edges()
    {
        int[][] masks = [
            [1,1,2,2,4,4,8,8,16,16,32,32],
            [9,9,9,18,18,18,36,36,36,10,10,10,20,20,20,40,40,40,17,17,17,34,34,34,5,5,5,3,3,6,6,12,12,24,24,48,48,33,33],
            [21,21,42,42,19,11,38,22,13,44,26,25,52,50,41,37]
        ];
        const int bank = 24;
        var host = Host();
        for (int group = 0; group < masks.Length; group++)
        for (int variant = 0; variant < masks[group].Length; variant++)
        {
            var doc = Map(cells =>
            {
                SetMain(cells[bank], (byte)(46 + group), (byte)variant);
                for (int d = 0; d < 6; d++) cells[Neighbor(bank, d)].Terrain |= 512;
            });
            host.Load(doc);
            host.RunTool(Tool);
            var cells = TerrainEdits.Project(doc);
            Check(cells[bank].Main, 46 + group, variant, 0, 0);
            for (int d = 0; d < 6; d++)
            {
                var mouth = cells[Neighbor(bank, d)].Decor;
                if ((masks[group][variant] & (1 << d)) != 0) Check(mouth, 49, (d + 3) % 6, 0, 0);
                else Assert.Null(mouth);
            }
        }
    }

    [Fact]
    public void Repairs_a_coastal_line_without_opening_its_flank_or_wrapping_the_map()
    {
        var doc = Map(cells =>
        {
            foreach (int i in new[] { 9, 16, 23 }) SetMain(cells[i], 46, 0);
            cells[30].Terrain |= 512;
            cells[17].Terrain |= 512;
            Decor(cells[17], 49, 5);
            SetMain(cells[34], 46, 5); // 右边界
            SetMain(cells[35], 46, 11); // 下一行左边界
        });
        var host = Host();
        host.Load(doc);
        host.RunTool(Tool);
        var cells = TerrainEdits.Project(doc);
        Check(cells[9].Main, 46, 6, 0, 0);
        Check(cells[16].Main, 47, 0, 0, 0);
        Check(cells[23].Main, 47, 0, 0, 0);
        Check(cells[30].Decor, 49, 0, 0, 0);
        Assert.Null(cells[17].Decor);
        Check(cells[34].Main, 46, 5, 0, 0);
        Check(cells[35].Main, 46, 11, 0, 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_outlets_share_water_and_keep_an_existing_hand_adjusted_offset(bool existing)
    {
        const int water = 24;
        int north = Neighbor(water, 0), sw = Neighbor(water, 4);
        var doc = Map(cells =>
        {
            cells[water].Terrain |= 512;
            SetMain(cells[north], 46, 7);
            SetMain(cells[sw], 46, 3);
            if (existing) Decor(cells[sw], 49, 4, 66, -38);
        });
        var host = Host();
        host.Load(doc);
        host.RunTool(Tool);
        var cells = TerrainEdits.Project(doc);
        Check(cells[water].Decor, 49, 0, 0, 0);
        Check(cells[sw].Decor, 49, 4, existing ? 66 : 69, existing ? -38 : -40);
        Check(cells[sw].Main, 46, 3, 0, 0);
        Assert.Equal(2, cells.Count(c => c.Decor != null));
        host.RunTool(Tool);
        Assert.Equal(1, host.UndoFrames);
    }

    [Fact]
    public void Reassigns_a_shared_host_without_overwriting_scenery_and_reports_a_full_shore()
    {
        // 两处水格唯一共用的空位是 17。把 16 的借位河口迁回自己的水格，才有位置给 18。
        const int a = 16, b = 18, shared = 17;
        BtlFrontDocument Draw(bool allFull) => Map(cells =>
        {
            cells[a].Terrain |= 512;
            cells[b].Terrain |= 512;
            SetMain(cells[Neighbor(a, 0)], 46, 6);
            SetMain(cells[Neighbor(b, 0)], 46, 6);
            Decor(cells[b], 18, 3, -2, 4);
            for (int d = 0; d < 6; d++) Decor(cells[Neighbor(b, d)], 18, 3, -2, 4);
            if (!allFull) Decor(cells[shared], 49, 0, -66, -38);
        });
        var host = Host();
        var doc = Draw(false);
        host.Load(doc);
        host.RunTool(Tool);
        var cells = TerrainEdits.Project(doc);
        Check(cells[a].Decor, 49, 0, 0, 0);
        Check(cells[shared].Decor, 49, 0, 69, -40);
        Check(cells[b].Decor, 18, 3, -2, 4);

        doc = Draw(true);
        host.Load(doc);
        var before = BtlFrontJson.CloneDocument(doc);
        var error = Assert.Throws<FrontEditException>(() => host.RunTool(Tool));
        Assert.Contains("格 18", error.Message);
        Assert.True(BtlFrontJson.ContentEquals(before, doc));
        Assert.Equal(0, host.UndoFrames);
    }
}
