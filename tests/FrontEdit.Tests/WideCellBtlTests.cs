using BtlCore.Fb;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class WideCellBtlTests
{
    static BtlFrontDocument Map(int width, int height, bool wide)
    {
        var context = SoftSchema.DefaultContext;
        if (wide) context = context.WithWideCellIndices();
        var doc = new BtlFrontDocument { Context = context, Root = BtlFrontJson.NewTable() };
        FrontEdit.SetScalar(doc.Root, 0, "u16", wide ? 2 : 1);
        var terrain = FrontEdit.EnsureTable(doc.Root, 1);
        terrain.F[0] = FrontEdit.StructFromFbs(context, "MapBounds", width, height, 0, 0, width, height);
        FrontEdit.EnsureVec(terrain, 2, "u16").V.AddRange(Enumerable.Repeat<object>((ushort)0, width * height));
        return doc;
    }

    static BtlTable Add(BtlTable parent, int slot)
    {
        var row = BtlFrontJson.NewTable();
        FrontEdit.EnsureVec(parent, slot, "table").V.Add(row);
        return row;
    }

    static BtlTable Row(BtlTable parent, int slot, int index = 0) => (BtlTable)((BtlVector)parent.F[slot]).V[index];
    static int Number(BtlTable row, int slot) => Convert.ToInt32(((BtlScalar)row.F[slot]).V);

    [Fact]
    public void High_indices_and_sentinels_round_trip_including_named_json_and_saves()
    {
        var doc = Map(257, 255, true);
        var strategy = new StrategicMap(doc);
        strategy.Enable(true);
        strategy.Add(65534);
        strategy.Assign([32767, 32768, 65534], 65534);
        strategy.SetLabel(32768, true);
        var map = (BtlTable)doc.Root.F[5];
        FrontEdit.EnsureVec(map, 1, "i32").V.AddRange([0, ~0, 32767, ~32767, 32768, ~32768, 65534, ~65534]);
        var unitRoster = (BtlTable)doc.Root.F[6];
        var high = UnitEdits.Create(65534, 1, 1, 101, 0, 0, 40, 40, doc.Context);
        var reserve = UnitEdits.Create(65535, 1, 2, 101, 0, 0, 40, 40, doc.Context);
        FrontEdit.EnsureVec(unitRoster, 0, "table").V.AddRange([high, reserve]);
        var ai = FrontEdit.EnsureTable(high, 3);
        FrontEdit.SetScalar(ai, 2, "i32", 32768);
        FrontEdit.SetScalar(ai, 6, "i32", -1);
        FrontEdit.SetScalar(FrontEdit.EnsureTable(high, 8), 7, "i32", 65534);
        var mission = FrontEdit.EnsureTable(doc.Root, 2);
        var capture = Add(mission, 0);
        FrontEdit.SetScalar(capture, 0, "u16", 9);
        FrontEdit.SetScalar(capture, 1, "i32", 65534);
        var count = Add(mission, 0);
        FrontEdit.SetScalar(count, 0, "u16", 6);
        FrontEdit.SetScalar(count, 1, "i32", 3);
        var deployment = Add(FrontEdit.EnsureTable(doc.Root, 3), 1);
        FrontEdit.SetScalar(deployment, 0, "i32", 32768);
        var faction = Add(FrontEdit.EnsureTable(doc.Root, 4), 0);
        faction.F[0] = FrontEdit.StructFromFbs(doc.Context, "FactionProfile",
            1, 1, 0, 0, 0, 0, 0, 0, 1f, 1f, 1f, 0, 0, 65535);
        var reinforcement = FrontEdit.EnsureTable(doc.Root, 8);
        var queue = Add(reinforcement, 5);
        FrontEdit.SetScalar(queue, 0, "i32", 65534);
        FrontEdit.SetScalar(Add(queue, 1), 1, "i32", 32768);
        FrontEdit.SetScalar(Add(Add(reinforcement, 6), 1), 1, "i32", -1);

        byte[] bytes = FrontToBtl.BuildBytes(doc);
        var decode = BtlToFront.FromBytes(bytes, doc.Context);
        Assert.True(decode.Ok, string.Join("\n", decode.Issues));
        foreach (var loaded in new[]
        {
            decode.Document,
            StageJson.LoadJson(StageJson.ToNamed(doc)),
            StageJson.LoadJson(StageJson.ToFieldIds(doc)),
            BtlFrontJson.Parse(BtlFrontJson.Serialize(doc))
        })
        {
            var regions = new StrategicMap(loaded);
            Assert.Equal(65534, regions.At(32768));
            Assert.True(regions.HasLabel(32768));
            Assert.Equal(-1, regions.At(1));
            var loadedMap = (BtlTable)loaded.Root.F[5];
            Assert.Equal(new[] { 0, ~0, 32767, ~32767, 32768, ~32768, 65534, ~65534 },
                ((BtlVector)loadedMap.F[1]).V.Select(Convert.ToInt32));
            var loadedRoster = (BtlTable)loaded.Root.F[6];
            Assert.Equal(65534, Convert.ToInt32(((BtlStruct)Row(loadedRoster, 0).F[0]).V[0]));
            Assert.Equal(65535, Convert.ToInt32(((BtlStruct)Row(loadedRoster, 0, 1).F[0]).V[0]));
            Assert.Equal(32768, Number((BtlTable)Row(loadedRoster, 0).F[3], 2));
            Assert.Equal(-1, Number((BtlTable)Row(loadedRoster, 0).F[3], 6));
            Assert.Equal(65535, Convert.ToInt32(((BtlStruct)Row((BtlTable)loaded.Root.F[4], 0).F[0]).V[13]));
            Assert.Equal(32768, Number(Row((BtlTable)loaded.Root.F[3], 1), 0));
            Assert.Equal(65534, Number(Row((BtlTable)loaded.Root.F[2], 0), 1));
            Assert.Equal(3, Number(Row((BtlTable)loaded.Root.F[2], 0, 1), 1));
            var rebuilt = BtlToFront.FromBytes(FrontToBtl.BuildBytes(loaded));
            Assert.True(rebuilt.Ok, string.Join("\n", rebuilt.Issues));
            Assert.Equal(65534, new StrategicMap(rebuilt.Document).At(32768));
        }

        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sav");
        try
        {
            BattleSave.Create(BattleSaveMode.Campaign, 10101, 1, 2, 0, DateTime.UnixEpoch).Write(path, bytes);
            byte[] save = File.ReadAllBytes(path);
            BattleSave.Read(save, out var body);
            Assert.Equal(bytes, save[body]);
            Assert.True(BtlToFront.FromBytes(save[body]).Ok);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Exporting_version_one_as_version_two_leaves_the_open_document_unchanged()
    {
        var doc = Map(257, 128, false);
        byte[] old = FrontToBtl.BuildBytes(doc);
        var updated = FrontToBtl.Build(doc, wideCells: true);
        Assert.True(updated.Ok);
        Assert.Equal(1, Number(doc.Root, 0));
        Assert.False(WideCellBtl.IsEnabled(BtlToFront.FromBytes(old).Document));
        Assert.True(WideCellBtl.IsEnabled(BtlToFront.FromBytes(updated.Bytes).Document));
    }

    [Fact]
    public void Rejects_overflow_and_off_map_references()
    {
        Assert.False(FrontToBtl.Build(Map(256, 256, true)).Ok);
        var doc = Map(257, 128, true);
        var point = Add(FrontEdit.EnsureTable(doc.Root, 3), 1);
        FrontEdit.SetScalar(point, 0, "i32", 32896);
        Assert.False(FrontToBtl.Build(doc).Ok);
        FrontEdit.SetScalar(point, 0, "i32", 65536);
        Assert.False(FrontToBtl.Build(doc).Ok);
    }
}
