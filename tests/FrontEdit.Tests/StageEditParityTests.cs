using BtlCore.Front;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class StageEditParityTests
{
    static BtlFrontDocument Blank() => new BtlFrontDocument { Root = BtlFrontJson.NewTable() };

    static BtlFrontDocument Clone(BtlFrontDocument doc) => BtlFrontJson.Parse(BtlFrontJson.Serialize(doc));

    static ScriptHost Host(BtlFrontDocument doc)
    {
        var host = new ScriptHost();
        host.Load(doc);
        EditorScripts.Load(host,
            "stage/回合.lua",
            "stage/关卡目标.lua",
            "stage/增兵部署点.lua",
            "stage/天气.lua");
        return host;
    }

    static Dictionary<string, object> Input(params (string key, object value)[] pairs)
    {
        var d = new Dictionary<string, object>();
        foreach (var (key, value) in pairs) d[key] = value;
        return d;
    }

    [Fact]
    public void Round_limit_nil_and_zero_match_bind_and_script()
    {
        var bind = Blank();
        var script = Clone(bind);

        var bindHost = new ScriptHost();
        bindHost.Load(bind);
        bindHost.BindSet("Root.stage_metadata.round_limit", null);
        var scriptHost = Host(script);
        scriptHost.Run("set_round_limit", new ScriptArgs { Value = null });
        Assert.Equal(BtlFrontJson.Serialize(bind), BtlFrontJson.Serialize(script));
        Assert.Null(scriptHost.CallGet("set_round_limit"));

        bindHost.BindSet("Root.stage_metadata.round_limit", 0);
        scriptHost.Run("set_round_limit", new ScriptArgs { Value = 0 });
        Assert.Equal(BtlFrontJson.Serialize(bind), BtlFrontJson.Serialize(script));
        Assert.Equal(0d, scriptHost.CallGet("set_round_limit"));
        Assert.True(scriptHost.UndoFrames >= 1);
    }

    [Fact]
    public void Target_weather_reinforce_lists_match()
    {
        var doc = Blank();
        var host = Host(doc);

        host.Run("add_target", new ScriptArgs
        {
            Input = Input(("type", 6), ("value", -3), ("param1", null), ("param2", 2), ("flag", null))
        });
        host.Run("add_target", new ScriptArgs
        {
            Input = Input(("type", null), ("value", null), ("param1", null), ("param2", null), ("flag", 1))
        });
        host.Run("update_target", new ScriptArgs
        {
            ObjectPath = "Root.stage_metadata.targets",
            ObjectIndex = 0,
            Input = Input(("type", 6), ("value", -3), ("param1", 1), ("param2", 2), ("flag", null))
        });
        host.Run("delete_target", new ScriptArgs { Index = 0 });

        host.Run("add_weather", new ScriptArgs
        {
            Input = Input(("type", null), ("start", null), ("duration", 4))
        });
        host.Run("update_weather", new ScriptArgs
        {
            ObjectPath = "Root.decal_info.decals",
            ObjectIndex = 0,
            Input = Input(("type", 2), ("start", 0), ("duration", 4))
        });

        host.Run("add_reinforce", new ScriptArgs
        {
            Input = Input(("cell", null), ("faction", 3), ("is_key", true), ("flag", null))
        });
        host.Run("update_reinforce", new ScriptArgs
        {
            ObjectPath = "Root.battle_info.reinforce_points",
            ObjectIndex = 0,
            Input = Input(("cell", 8), ("faction", 3), ("is_key", false), ("flag", 1))
        });
        host.Run("delete_reinforce", new ScriptArgs { Index = 0 });

        var targets = (BtlVector)((BtlTable)doc.Root.F[2]).F[0];
        Assert.Single(targets.V);
        Assert.Equal((byte)1, ((BtlScalar)((BtlTable)targets.V[0]).F[4]).V);
        var weather = (BtlTable)((BtlVector)((BtlTable)doc.Root.F[9]).F[0]).V[0];
        Assert.Equal((byte)2, ((BtlScalar)weather.F[0]).V);
        Assert.Equal((ushort)0, ((BtlScalar)weather.F[1]).V);
        Assert.Equal((ushort)4, ((BtlScalar)weather.F[2]).V);
        Assert.Empty(((BtlVector)((BtlTable)doc.Root.F[3]).F[1]).V);
    }

    [Fact]
    public void Failed_action_rolls_back_and_get_cannot_write()
    {
        var doc = Blank();
        var host = Host(doc);
        host.Execute(@"
editor.action(""boom"", function(ctx)
  editor.set(""Root.stage_metadata.round_limit"", 3)
  error(""stop"")
end)
editor.action(""bad_get"", {
  get = function(ctx)
    editor.set(""Root.stage_metadata.round_limit"", 1)
    return 1
  end
})
", "bad.lua");

        string before = BtlFrontJson.Serialize(doc);
        int frames = host.UndoFrames;
        Assert.ThrowsAny<Exception>(() => host.Run("boom", new ScriptArgs()));
        Assert.Equal(before, BtlFrontJson.Serialize(doc));
        Assert.Equal(frames, host.UndoFrames);

        Assert.ThrowsAny<Exception>(() => host.CallGet("bad_get"));
        Assert.Equal(before, BtlFrontJson.Serialize(doc));
        Assert.Equal(frames, host.UndoFrames);
    }

    [Fact]
    public void Campaign_exits_distinguish_hidden_cell_zero_and_resize_only_position_targets()
    {
        var doc = Blank();
        var map = FrontEdit.EnsureTable(doc.Root, 1);
        FrontEdit.SetField(map, 0, FrontEdit.StructFromFbs("Size", (ushort)2, (ushort)2, (ushort)0, (ushort)0, (ushort)2, (ushort)2));
        FrontEdit.EnsureVec(map, 2, "u16").V.AddRange(Enumerable.Repeat<object>((ushort)0, 4));
        var host = new ScriptHost();
        host.Load(doc);
        EditorScripts.Load(host, "ui/字段绑定.lua", "stage/关卡目标.lua", "map/地图尺寸.lua");
        void Exit(int cell, int mode) => host.Run("ui_evacuation", new() { CellIndex = cell, Value = mode });
        int[] Exits() => ((BtlVector)((BtlTable)doc.Root.F[5]).F[1]).V.Select(Convert.ToInt32).ToArray();
        string before = BtlFrontJson.Serialize(doc);
        Assert.Equal(0d, host.CallGet("ui_evacuation", new() { CellIndex = 0 }));
        Exit(0, 0);
        Assert.Equal(before, BtlFrontJson.Serialize(doc));
        Exit(1, 1);
        Exit(0, 2);
        Exit(3, 2);
        Assert.Equal(new[] { 1, -1, -4 }, Exits());
        Exit(0, 1);
        Assert.Equal(new[] { 1, 0, -4 }, Exits());
        Exit(0, 0);
        Assert.Equal(new[] { 1, -4 }, Exits());
        Assert.True(doc.Editing.Undo());
        Assert.Equal(new[] { 1, 0, -4 }, Exits());
        foreach (int type in new[] { 1, 2, 8, 9, 11 })
            host.Run("add_target", new() { Input = Input(("type", type), ("value", 3)) });
        host.Run("resize_map", new() { Input = Input(("left", 1)) });
        Assert.Equal(new[] { 2, 1, -6 }, Exits());
        var targets = (BtlVector)((BtlTable)doc.Root.F[2]).F[0];
        Assert.Equal(new[] { 5, 3, 3, 5, 5 }, targets.V.Cast<BtlTable>()
            .Select(t => Convert.ToInt32(((BtlScalar)t.F[1]).V)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reserve_creation_keeps_reserved_uids_and_evacuation_changes_only_one_bit(bool legacy)
    {
        var host = new ScriptHost();
        EditorScripts.Load(host, "unit/配置表单.lua", "unit/基础部队信息.lua");
        var doc = new BtlFrontDocument { Root = BtlFrontJson.NewTable(),
            Context = legacy ? EditorScripts.LegacyContext : host.CreateSchemaContext() };
        var ai = FrontEdit.EnsureTable(doc.Root, 6);
        FrontEdit.SetScalar(ai, 2, "u16", 20);
        host.Load(doc);
        host.Run("add_reserve_unit", new() { Input = Input(("unit", 101), ("agent", 1), ("reinforcement_turn", 6)) });
        var unit = (BtlTable)((BtlVector)ai.F[0]).V.Single();
        var info = (BtlStruct)unit.F[0];
        Assert.Equal(legacy ? 65535 : -1, Convert.ToInt32(info.V[0]));
        Assert.Equal(20, Convert.ToInt32(info.V[2]));
        Assert.Equal((ushort)21, ((BtlScalar)ai.F[2]).V);
        Assert.Equal((ushort)6, ((BtlScalar)unit.F[4]).V);
        Assert.False(unit.F.ContainsKey(7));
        FrontEdit.SetScalar(unit, 7, "u8", 0x49);
        host.Execute("editor.action('evac',function(ctx) game.units.get(0).can_evacuate=ctx.value end)", "evac.lua");
        host.Run("evac", new() { Value = true });
        Assert.Equal((byte)0xc9, ((BtlScalar)unit.F[7]).V);
        host.Run("evac", new() { Value = false });
        Assert.Equal((byte)0x49, ((BtlScalar)unit.F[7]).V);
    }

    [Fact]
    public void Last_record_controls_cell_zero_even_when_tile_index_is_omitted()
    {
        var doc = Blank();
        var map = FrontEdit.EnsureTable(doc.Root, 1);
        FrontEdit.SetField(map, 0, FrontEdit.StructFromFbs("Size", (ushort)2, (ushort)1, (ushort)0, (ushort)0, (ushort)2, (ushort)1));
        var trigger = FrontEdit.EnsureTable(doc.Root, 5);
        var events = FrontEdit.EnsureVec(trigger, 0, "table");
        var first = BtlFrontJson.NewTable();
        FrontEdit.SetScalar(first, 0, "u16", (ushort)0);
        FrontEdit.SetScalar(first, 2, "u8", (byte)3);
        var last = BtlFrontJson.NewTable();
        FrontEdit.SetScalar(last, 1, "u16", (ushort)521);
        events.V.AddRange(new[] { first, last });
        var exits = FrontEdit.EnsureVec(trigger, 1, "i16");
        exits.V.AddRange(new object[] { (short)0, (short)1, (short)-1 });
        var host = new ScriptHost();
        host.Load(doc);
        EditorScripts.Load(host, "ui/字段绑定.lua");
        var zero = new ScriptArgs { CellIndex = 0, Value = 5 };
        Assert.Null(host.CallGet("ui_target_marker", zero));
        Assert.Equal(2d, host.CallGet("ui_evacuation", zero));
        host.Run("ui_target_marker", zero);
        Assert.Equal(2, events.V.Count);
        Assert.False(last.F.ContainsKey(0));
        Assert.Equal((ushort)521, ((BtlScalar)last.F[1]).V);
        Assert.Equal((byte)5, ((BtlScalar)last.F[2]).V);
        Assert.Equal((byte)3, ((BtlScalar)first.F[2]).V);
    }
}
