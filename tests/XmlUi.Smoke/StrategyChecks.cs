using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

internal static class StrategyChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    public static void Run(LayoutBundle layout, string path = null)
    {
        var host = new ScriptHost();
        host.ConfigureFields(layout.Fields);
        foreach (var script in layout.Scripts) host.Execute(script.Text, script.Name);
        var context = host.CreateSchemaContext();
        var session = path == null
            ? FrontSession.NewMap(4, 3, 0, 0, 4, 3, 20, 1, context, true)
            : FrontSession.FromBtl(path, context);
        Check(session.CanExport, string.Join("\n", session.Issues.Where(i => i.Severity != IssueSeverity.Info)));
        host.Load(session.Document);
        var map = new StrategicMap(session.Document);
        int width = FrontNav.MapWidth(session.Document), height = FrontNav.MapHeight(session.Document);
        Check(map.Enabled && map.Territory.V.Count == width * height, "strategic territory loaded");
        int Key(string list, int row, string field) => Convert.ToInt32(host.ReadBind(list, field, row, null, "number", null, null));
        int count = host.Count("/5/6"), groups = host.Count("/6/3");
        var known = Enumerable.Range(0, count).Select(i => Key("/5/6", i, "/0")).ToHashSet();
        var free = Enumerable.Range(0, Math.Min(width * height, 32768)).Where(i => !known.Contains(i)).Take(3).ToArray();
        int first = free[0], second = free[1], other = free[2];
        var before = session.ToJson();
        host.Run("strategy_add_here", new() { CellIndex = first });
        Check(host.Count("/5/6") == count+1 && host.Count("/6/3") == groups+1 && map.At(first) == first, "new province");
        Check(session.Editing.Undo() && before == session.ToJson() && session.Editing.Redo(), "province undo and redo");
        void Run(string action, int? index, params (string Key, object Value)[] input) =>
            host.Run(action, new() { Index = index, Input = input.ToDictionary(pair => pair.Key, pair => pair.Value) });
        Run("strategy_stroke", null, ("anchor", first), ("cells", new object[] { first, other }));
        host.Run("strategy_cell_label", new() { CellIndex = other, Value = true });
        Run("strategy_update", count, ("anchor", second), ("owner", 0), ("active", false), ("spy", 2), ("misdirection", 1));
        Check(map.At(other) == second && map.HasLabel(other) && Key("/6/3", groups, "/0") == second, "renaming updates references");
        int unitCount = host.Count("/6/0");
        Run("add_reserve_unit", null, ("unit", 101));
        int uid = Key("/6/0", unitCount, "/0.2");
        Run("strategy_members", groups, ("members", new object[] { uid }));
        if (host.Count("/4/0") == 0) host.Run("add_faction", new());
        Run("strategy_faction", 0, ("industry", 47), ("research", 3), ("policy", 1), ("ai", 2), ("diplo", 2), ("entry", 4), ("played", 1), ("progress", 9));
        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".btl");
        try
        {
            session.SaveBtl(output);
            var reopened = FrontSession.FromBtl(output, context);
            reopened.EnsureCanExport();
            string originalData = StageJson.ToFieldIds(session.Document), loadedData = StageJson.ToFieldIds(reopened.Document);
            Check(originalData == loadedData, "every exported field matches after reopening");
            host.Load(reopened.Document);
            Check(Key("/5/6", count, "/3") == 2 && Key("/5/6", count, "/4") == 1 && Key("/5/6", count, "/2") == 0, "province states");
            Check(Key("/6/3", groups, "/1[0]") == uid && Key("/4/0", 0, "/4/20") == 9 && Key("/4/0", 0, "/0.7") == 47, "garrison and research");
            host.Run("strategy_delete", new() { Index = count });
            var reduced = new StrategicMap(reopened.Document);
            Check(reduced.At(other) < 0 && !reduced.HasLabel(other) && host.Count("/6/3") == groups && host.Count("/6/0") == unitCount+1, "deleting province releases its garrison");
        }
        finally { if (File.Exists(output)) File.Delete(output); }
        Console.WriteLine($"Strategic map PASS: {Path.GetFileName(path) ?? "new map"}, {width}x{height}, {count} provinces, {groups} garrisons.");
    }
}
