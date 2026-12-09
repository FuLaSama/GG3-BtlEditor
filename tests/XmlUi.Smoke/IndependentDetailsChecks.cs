using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static class IndependentDetailsChecks
{
    static T Named<T>(Control root, string name) where T : Control =>
        root.Controls.Find(name, true).OfType<T>().Single();
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Run(string root, LayoutBundle layout, bool render, string previewBtl = null)
    {
        CellDetailsChecks.Run(root, layout);
        var host = new ScriptHost();
        foreach (var script in layout.Scripts) host.Execute(script.Text, script.Name);
        var session = FrontSession.NewMap(4, 1, 0, 0, 4, 1, 20, 1, host.CreateSchemaContext());
        var doc = session.Document;
        host.Load(doc);
        const string factions = "/4/0", target = "/4/0[1]";
        for (int i = 0; i < 2; i++) host.Run("add_faction", new());
        var runtime = FrontEdit.EnsureTable((BtlTable)host.ReadNode(target), 4);
        FrontEdit.SetScalar(runtime, 20, "u16", (ushort)37);
        doc.Editing.ResetHistory();
        int initialHistory = doc.Editing.HistoryCount;
        string before = BtlFrontJson.Serialize(doc);
        using var form = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), ClientSize = new Size(475, 630) };
        LayoutPageControl view = null;
        view = new LayoutPageControl(layout.Tabs.Single(t => t.Id == "faction").Page, host, () => view.Reload(doc));
        view.ErrorOccurred += e => throw new InvalidOperationException("faction editor", e);
        view.PendingChangesPrompt = _ => DialogResult.Cancel;
        form.Controls.Add(view);
        form.Show();
        view.Reload(doc);
        var list = Named<ListView>(view, "list" + factions);
        var tabs = Named<TabControl>(view, "listTabs" + factions);
        var commands = Named<FlowLayoutPanel>(view, "listCommands" + factions);
        Button Command(string text) => commands.Controls.OfType<Button>().Single(b => b.Text == text);
        void Tab(string id) { tabs.SelectedTab = tabs.TabPages[id]; Application.DoEvents(); }
        void Select(int row) { list.Items[row].Selected = true; Application.DoEvents(); }
        void Input(string id, string value) => Named<TextBox>(view, id).Text = value;
        int Value(string suffix) => Convert.ToInt32(((BtlScalar)host.ReadNode(target + suffix)).V);
        Check(list.Columns.Cast<ColumnHeader>().Select(c => c.Text).SequenceEqual(new[] { "编号", "国家", "阵营" })
            && view.SelectedRow(factions) == 0, "first faction selected in the three-column list");
        var keys = new[] { "info", "branch_tech_levels", "special_units", "card_cooldowns", "hostility_weights", "behavior_tree",
            "legion_research_level", "strategy_group_id", "strategic_ai_style" };
        Check(!tabs.Multiline && tabs.TabPages.Cast<TabPage>().Select(t => t.Name).SequenceEqual(keys), "nine horizontal setup tabs");
        Check(commands.Controls.OfType<Button>().All(b => b.Right <= commands.ClientSize.Width && b.Bottom <= commands.ClientSize.Height
            && b.Width >= b.PreferredSize.Width), "commands and full captions fit the narrow panel");
        foreach (string id in keys) Tab(id);
        Select(1); view.FollowMapCursor(3);
        Check(tabs.SelectedTab.Name == keys[^1] && view.SelectedRow(factions) == 1 && list.Bottom <= tabs.Top,
            "switching faction and map cell keeps the active tab and table");
        Check(before == BtlFrontJson.Serialize(doc) && doc.Editing.HistoryCount == initialHistory, "browsing leaves missing fields untouched");

        Tab("info"); Input("country_id", "23"); Input("is_ai", "7");
        Tab("branch_tech_levels"); Input("artillery_level", "4");
        Tab("legion_research_level"); Input("legion_research_level", "2");
        Tab("strategy_group_id"); Input("strategy_group_id", "17");
        Tab("strategic_ai_style"); Input("strategic_ai_style", "3");
        Select(0);
        Check(view.SelectedRow(factions) == 1 && view.HasPendingChanges, "canceling a row switch retains the drafts and original faction");
        Command("保存选中修改").PerformClick();
        Check(list.Items[1].SubItems[1].Text == "23" && Value("/7") == 2 && Value("/8") == 17 && Value("/9") == 3
            && Convert.ToInt32(((BtlStruct)host.ReadNode(target + "/0")).V[3]) == 7
            && Convert.ToInt32(((BtlVector)host.ReadNode(target + "/1")).V[2]) == 4, "cross-tab save updates selected faction and summary");
        Check(doc.Editing.HistoryCount == initialHistory + 1 && doc.Editing.Undo() && host.ReadNode(target + "/9") == null, "one undo for all tab drafts");
        view.Reload(doc);
        Check(Named<TextBox>(view, "strategic_ai_style").Text == "" && doc.Editing.Redo(), "undo refreshes absent scalar");
        view.Reload(doc);

        foreach (var (tab, slot, values) in new[] { ("special_units", 2, new[] { 101, 2, 3 }),
            ("card_cooldowns", 3, new[] { 19, 5 }), ("hostility_weights", 5, new[] { 0, -27 }) })
        {
            Tab(tab);
            string path = target + "/" + slot;
            Named<Button>(view, "detail.add" + path).PerformClick();
            for (int i = 0; i < values.Length; i++)
                Input("detail.value" + path + "[0]/" + i, values[i].ToString());
            Command("保存选中修改").PerformClick();
            var items = Named<ListView>(view, "detail.list" + path);
            Check(items.Columns.Count == values.Length && items.Items[0].SubItems.Cast<ListViewItem.ListViewSubItem>()
                .Select(cell => cell.Text).SequenceEqual(values.Select(n => n.ToString())), "named " + tab + " columns reflect the edit");
            Named<Button>(view, "detail.remove" + path).PerformClick();
            Check(host.Count(path) == 0 && host.ReadNode(path) is BtlVector, "removing final entry retains an empty list");
            Named<Button>(view, "detail.clear" + path).PerformClick();
            Check(host.ReadNode(path) == null && doc.Editing.Undo() && doc.Editing.Undo(), "clearing list and undo restore exact entries");
            view.Reload(doc);
        }
        Tab("behavior_tree");
        Named<Button>(view, "detail.create" + target + "/6").PerformClick();
        Input("detail.value" + target + "/6/0", "12");
        var tasks = Named<CollapsibleGroup>(view, "faction/factions/detail/4/0[]/6/1");
        tasks.SetCollapsed(false);
        Input("detail.array" + target + "/6/1", "[]");
        Command("保存选中修改").PerformClick();
        Check(Value("/6/0") == 12 && host.ReadNode(target + "/6/1") is BtlVector { V.Count: 0 }, "behavior tree ID and optional task data");
        Check(Value("/4/20") == 37 && host.ReadNode("/4/0[0]/4") == null, "existing and absent runtime states preserved");
        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".btl");
        try
        {
            session.SaveBtl(output);
            var reopened = FrontSession.FromBtl(output, doc.Context);
            reopened.EnsureCanExport();
            Check(StageJson.ToFieldIds(doc) == StageJson.ToFieldIds(reopened.Document), "complete faction BTL roundtrip");
        }
        finally { if (File.Exists(output)) File.Delete(output); }

        Command("上移").PerformClick();
        Check(view.SelectedRow(factions) == 0 && list.Items[0].SubItems[1].Text == "23" && tabs.SelectedTab.Name == "behavior_tree",
            "moved faction stays selected on the same tab");
        while (host.Count(factions) > 0) host.Run("delete_faction", new() { Index = 0 });
        view.Reload(doc);
        Check(list.Items.Count == 0 && !tabs.Enabled && !Command("保存选中修改").Enabled, "empty list cannot edit a phantom faction");
        Command("添加势力").PerformClick();
        Check(tabs.Enabled && view.SelectedRow(factions) == 0 && host.Count(factions) == 1, "adding the first faction enables its tabs");
        if (render)
        {
            var sample = previewBtl == null
                ? StageJson.LoadFile(Path.Combine(root, "src/BtldMapEditor/samples/stage10101.json"), context: doc.Context)
                : FrontSession.FromBtl(previewBtl, doc.Context).Document;
            view.Reload(sample);
            string dir = Path.Combine(root, "artifacts/xml-ui");
            Directory.CreateDirectory(dir);
            foreach (var name in new[] { "info", "special_units" })
            {
                Tab(name);
                if (name == "special_units")
                {
                    int row = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => host.Count($"{factions}[{i}]/2") > 0, -1);
                    if (row >= 0) Select(row);
                }
                using var bitmap = new Bitmap(view.Width, view.Height);
                view.DrawToBitmap(bitmap, view.ClientRectangle);
                bitmap.Save(Path.Combine(dir, "faction-" + name + ".png"));
            }
        }
        Console.WriteLine("Faction tabs PASS: selection, drafts, lists, optional data, undo/redo and BTL roundtrip.");
    }
}
