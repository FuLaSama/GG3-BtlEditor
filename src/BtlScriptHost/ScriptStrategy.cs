using MoonSharp.Interpreter;

namespace BtlCore.Scripting;

public sealed partial class ScriptHost
{
    void InstallStrategyApi(Table bridge)
    {
        void Write(string name, Action<StrategicMap, CallbackArguments> action)
        {
            bridge.Set(name, Api("editor.internal." + name, (_, args) =>
            {
                RequireWrite();
                action(new StrategicMap(Document), args);
                _vectorIndices.Clear();
                return DynValue.Nil;
            }));
        }
        Write("strategy_enable", (map, a) => map.Enable(a[0].Boolean));
        Write("strategy_add", (map, a) => map.Add(AsIndex(a[0])));
        Write("strategy_rename", (map, a) => map.ChangeAnchor(AsIndex(a[0]), AsIndex(a[1])));
        Write("strategy_remove", (map, a) => map.Remove(AsIndex(a[0])));
        Write("strategy_relink_unit", (map, a) => map.RelinkUnit(AsIndex(a[0]), AsIndex(a[1])));
        Write("strategy_assign", (map, a) => map.Assign(a[0].Type == DataType.Table
            ? ReadArray(a[0]).Select(v => AsIndex(ToDyn(v))) : new[] { AsIndex(a[0]) }, AsIndex(a[1])));
        Write("strategy_label", (map, a) => map.SetLabel(AsIndex(a[0]), a[1].Boolean));
        Write("strategy_garrison", (map, a) => map.SetGarrison(AsIndex(a[0]), ReadArray(a[1]).Select(v => AsIndex(ToDyn(v)))));
        Write("strategy_resize", (map, a) => map.Resize(AsIndex(a[0]), AsIndex(a[1]), AsIndex(a[2]), AsIndex(a[3]), AsIndex(a[4]), AsIndex(a[5])));
        bridge.Set("strategy_at", Api("editor.internal.strategy_at", (_, a) => ToDyn(new StrategicMap(Document).At(AsIndex(a[0])))));
        bridge.Set("strategy_has_label", Api("editor.internal.strategy_has_label", (_, a) => ToDyn(new StrategicMap(Document).HasLabel(AsIndex(a[0])))));
    }
}
