using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;

internal static class DraftChangesChecks
{
    static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("draft protection: " + message); }
    static IEnumerable<Control> All(Control root)
    {
        foreach (Control control in root.Controls)
        { yield return control; foreach (var child in All(control)) yield return child; }
    }

    public static void Run(string root, LayoutBundle layout)
    {
        CheckFormAndList();
        CheckImmediateAction();
        CheckDetailSelectors();
        CheckResearchDetails(layout);
        CheckPendingDetailRetry(layout);
        CheckTrees(layout);
        Console.WriteLine("Draft protection PASS: cancel/apply/discard, failed application, read-only refresh, lists, research details and trees.");
    }

    static (ScriptHost Host, BtlFrontDocument Document) Sample()
    {
        var context = new SchemaContext(FbsSchema.LoadFromText("""
            table Root { rows:[Row] (id:0); }
            table Row { value:ushort (id:0); }
            root_type Root;
            """));
        var doc = new BtlFrontDocument { Context = context, Root = BtlFrontJson.NewTable() };
        var rows = FrontEdit.EnsureVec(doc.Root, 0, "table");
        for (int i = 0; i < 2; i++)
        {
            var row = BtlFrontJson.NewTable();
            FrontEdit.SetScalar(row, 0, "u16", (ushort)(10 + 10 * i)); rows.V.Add(row);
        }
        var host = new ScriptHost();
        host.Execute("""
            editor.resolve('row', function(ctx) return ctx.cell_index end)
            editor.action('save',function(ctx)
              editor.data.set('/0['..ctx.index..']/0','u16',ctx.input.value)
              if ctx.input.value==13 then error('deliberate validation failure') end
            end)
            """, "draft-test.lua");
        host.Load(doc);
        doc.Editing.ResetHistory();
        return (host, doc);
    }

    static LayoutPage Page(bool list)
    {
        var section = new LayoutSection { Kind = list ? "list" : "form", Bind = "/0", Resolve = list ? null : "row" };
        section.Fields.Add(new LayoutField { Id = "value", Bind = "/0", Type = "u16", Widget = "number" });
        section.Columns.Add(new LayoutColumn { Header = "值", Bind = "/0" });
        section.Commands.Add(new LayoutCommand { Id = "update", Label = "保存", Script = "save" });
        var page = new LayoutPage { Id = "draft" }; page.Sections.Add(section); return page;
    }
    static int Value(BtlFrontDocument doc, int index) => Convert.ToInt32(
        ((BtlScalar)((BtlTable)((BtlVector)doc.Root.F[0]).V[index]).F[0]).V);
    static Form Window() => new() { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000), Size = new Size(600, 900), AutoScroll = true };

    static void CheckFormAndList()
    {
        foreach (bool list in new[] { false, true })
        {
            var (host, doc) = Sample();
            using var form = Window();
            LayoutPageControl view = null;
            using var owned = view = new LayoutPageControl(Page(list), host, () => view.Reload(doc));
            var errors = new List<Exception>(); view.ErrorOccurred += errors.Add;
            form.Controls.Add(view); form.Show(); view.Reload(doc);
            var values = All(view).OfType<NullableNumericUpDown>().Single();
            var rows = All(view).OfType<ListView>().SingleOrDefault();
            void Select(int index)
            {
                if (list) { rows.SelectedIndices.Clear(); rows.Items[index].Selected = true; Application.DoEvents(); }
                else view.SetCell(index);
            }
            Select(0);
            values.Text = "11";
            int snapshots = host.SnapshotCount;
            Check(view.HasPendingChanges, "edited input is pending");
            view.Reload(doc);
            Check(values.Text == "11" && Value(doc, 0) == 10 && snapshots == host.SnapshotCount,
                "refresh preserves draft without writing or taking snapshot");
            view.PendingChangesPrompt = _ => DialogResult.Cancel;
            Select(1);
            Check(values.Text == "11" && Value(doc, 0) == 10, "cancel selection retains draft and original document");
            if (list) Check(rows.SelectedIndices.Count == 1 && rows.SelectedIndices[0] == 0, "cancel restores list selection");
            view.PendingChangesPrompt = _ => DialogResult.Yes;
            Select(1);
            Check(Value(doc, 0) == 11 && Value(doc, 1) == 20 && values.Text == "20" && !view.HasPendingChanges,
                "apply commits old object before switching selection");
            Check(doc.Editing.HistoryCount == 2, "applying draft makes one history frame");
            values.Text = "13";
            Check(!view.TryApplyPendingChanges() && Value(doc, 1) == 20 && values.Text == "13" && view.HasPendingChanges,
                "failed script rolls back data and retains draft for correction");
            Check(errors.Count == 1, "failed action reports one error");
            view.DiscardPendingChanges();
            Check(values.Text == "20" && !view.HasPendingChanges, "discard restores displayed input only");
            values.Text = "not-a-number";
            Check(!view.TryApplyPendingChanges() && values.Text == "not-a-number" && Value(doc, 1) == 20,
                "invalid input cannot be committed as null");
            view.PendingChangesPrompt = _ => DialogResult.No;
            Select(0);
            Check(values.Text == "11" && !view.HasPendingChanges && Value(doc, 1) == 20, "discard allows selection without modifying data");
            values.Text = "12";
            All(view).OfType<Button>().Single(b => b.Text == "保存").PerformClick();
            Check(Value(doc, 0) == 12 && !view.HasPendingChanges, "ordinary save clears only submitted draft");
        }
    }

    static ScriptHost GameHost(LayoutBundle layout)
    {
        var host = new ScriptHost(); host.ConfigureFields(layout.Fields);
        foreach (var script in layout.Scripts) host.Execute(script.Text, script.Name);
        var doc = new BtlFrontDocument { Context = host.CreateSchemaContext(), Root = BtlFrontJson.NewTable() };
        host.Load(doc); return host;
    }

    static void CheckImmediateAction()
    {
        var (host, doc) = Sample();
        host.Execute("""
            editor.action('direct', {
              set=function(ctx) editor.data.set('/0[0]/0','u16',ctx.value) end,
              get=function(ctx) return editor.data.get('/0[0]/0') end })
            """, "draft-action.lua");
        var section = new LayoutSection { Kind = "form" };
        // 总回合等即时动作字段可以没有 id，仍必须支持应用和放弃。
        section.Fields.Add(new LayoutField { Type = "u16", Widget = "number", Action = "direct" });
        var page = new LayoutPage(); page.Sections.Add(section);
        using var form = Window(); LayoutPageControl view = null;
        using var owned = view = new LayoutPageControl(page, host, () => view.Reload(doc));
        view.ErrorOccurred += e => throw new InvalidOperationException("immediate action", e);
        form.Controls.Add(view); form.Show(); view.Reload(doc);
        var value = All(view).OfType<NullableNumericUpDown>().Single();
        value.Text = "11";
        Check(view.HasPendingChanges, "action without id is detected before leaving input");
        view.DiscardPendingChanges();
        Check(!view.HasPendingChanges && value.Text == "10", "action without id can discard");
        value.Text = "12";
        Check(view.TryApplyPendingChanges() && Value(doc, 0) == 12 && !view.HasPendingChanges,
            "action without id applies once and clears draft");
        typeof(Control).GetMethod("OnLeave", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(value, new object[] { EventArgs.Empty });
        Check(!view.HasPendingChanges && doc.Editing.HistoryCount == 2, "leave after apply does not create another edit");
        value.Text = "14";
        typeof(Control).GetMethod("OnLeave", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(value, new object[] { EventArgs.Empty });
        Check(Value(doc, 0) == 14 && !view.HasPendingChanges, "immediate action clears draft before callback refresh");
    }

    static void CheckPendingDetailRetry(LayoutBundle layout)
    {
        var host = GameHost(layout); var doc = host.Document;
        var map = FrontEdit.EnsureTable(doc.Root, 1);
        map.F[0] = FrontEdit.StructFromFbs(doc.Context, "Size", (ushort)2, (ushort)1, (ushort)0, (ushort)0, (ushort)2, (ushort)1);
        doc.Editing.ResetHistory();
        using var form = Window(); LayoutPageControl view = null;
        using var owned = view = new LayoutPageControl(layout.Tabs.Single(t => t.Id == "objectives").Page, host, () => view.Reload(doc));
        var errors = new List<Exception>(); view.ErrorOccurred += errors.Add;
        form.Controls.Add(view); form.Show(); view.Reload(doc); view.SetCell(0);
        All(view).OfType<CollapsibleGroup>().Single(c => c.Name == "objectives/event_details").SetCollapsed(false);
        var input = All(view).OfType<TextBox>().Single(t => t.Name == "detail.value/5/0[0]/1");
        input.Text = "65536";
        Check(!view.TryApplyPendingChanges() && !doc.Root.F.ContainsKey(5) && view.HasPendingChanges && errors.Count == 1,
            "failed first detail application rolls back provisional record and keeps input");
        input.Text = "77";
        Check(view.TryApplyPendingChanges() && !view.HasPendingChanges, "first detail application can be corrected and retried");
        var rows = (BtlVector)((BtlTable)doc.Root.F[5]).F[0];
        Check(rows.V.Count == 1 && Convert.ToInt32(((BtlScalar)((BtlTable)rows.V[0]).F[1]).V) == 77
            && doc.Editing.HistoryCount == 2, "retry creates just one minimal record and one undo frame");
    }

    static void CheckDetailSelectors()
    {
        foreach (bool browse in new[] { false, true })
        {
            var (host, doc) = Sample();
            var page = new LayoutPage { Id = "details" };
            page.Sections.Add(new LayoutSection { Id = "root", Title = "详情", Kind = "details", Labels = new ResearchLabels(),
                Bind = browse ? "/0" : "/", Model = browse ? "Row" : "Root", Browse = browse });
            using var form = Window(); LayoutPageControl view = null;
            using var owned = view = new LayoutPageControl(page, host, () => view.Reload(doc));
            view.ErrorOccurred += e => throw new InvalidOperationException("detail selector", e);
            form.Controls.Add(view); form.Show(); view.Reload(doc);
            foreach (var fold in All(view).OfType<CollapsibleGroup>().Where(c => c.Collapsed).ToArray()) fold.SetCollapsed(false);
            var input = All(view).OfType<TextBox>().Single(c => c.Name == "detail.value/0[0]/0");
            var picker = All(view).OfType<ComboBox>().SingleOrDefault();
            var list = All(view).OfType<ListView>().SingleOrDefault();
            void Select(int index)
            {
                if (browse) picker.SelectedIndex = index;
                else { list.SelectedIndices.Clear(); list.Items[index].Selected = true; }
                Application.DoEvents();
            }
            int Selection() => browse ? picker.SelectedIndex : list.SelectedIndices[0];
            input.Text = "15"; view.PendingChangesPrompt = _ => DialogResult.Cancel; Select(1);
            Check(Selection() == 0 && input.Text == "15", "detail selector cancellation retains input and selection");
            view.PendingChangesPrompt = _ => DialogResult.Yes; Select(1);
            Check(Value(doc, 0) == 15 && Value(doc, 1) == 20 && Selection() == 1 && input.Text == "20"
                && !view.HasPendingChanges, "detail selector applies old row and restores requested selection after refresh");
            input.Text = "99"; view.PendingChangesPrompt = _ => DialogResult.No; Select(0);
            Check(Selection() == 0 && input.Text == "15" && Value(doc, 1) == 20, "detail selector can discard before switching");
        }
    }

    static void CheckResearchDetails(LayoutBundle layout)
    {
        var host = GameHost(layout); var doc = host.Document;
        var map = FrontEdit.EnsureTable(doc.Root, 1);
        map.F[0] = FrontEdit.StructFromFbs(doc.Context, "Size", (ushort)2, (ushort)1, (ushort)0, (ushort)0, (ushort)2, (ushort)1);
        var units = FrontEdit.EnsureVec(FrontEdit.EnsureTable(doc.Root, 6), 0, "table");
        for (ushort i = 0; i < 2; i++)
        {
            var unit = UnitEdits.Create(i, 0, i, 101, 0, 0, 10, 20, doc.Context);
            FrontEdit.SetScalar(unit, 1, "u16", (ushort)(30 + i)); units.V.Add(unit);
        }
        using var form = Window(); LayoutPageControl view = null;
        using var owned = view = new LayoutPageControl(layout.Tabs.Single(t => t.Id == "unit").Page, host, () => view.Reload(doc));
        view.ErrorOccurred += e => throw new InvalidOperationException("detail draft", e);
        form.Controls.Add(view); form.Show(); view.Reload(doc); view.SetCell(0);
        All(view).OfType<CollapsibleGroup>().Single(c => c.Name == "unit/unit_details").SetCollapsed(false);
        var input = All(view).OfType<TextBox>().Single(t => t.Name == "detail.value/6/0[0]/1"); input.Text = "77";
        Check(view.HasPendingChanges, "research detail included in draft detection");
        view.Reload(doc); Check(input.Text == "77", "research detail refresh retains input");
        view.PendingChangesPrompt = _ => DialogResult.Yes; view.SetCell(1);
        var live = (BtlTable)((BtlVector)((BtlTable)doc.Root.F[6]).F[0]).V[0];
        Check(Convert.ToInt32(((BtlScalar)live.F[1]).V) == 77 && input.Text == "31", "research draft applies to old object");
    }

    static void CheckTrees(LayoutBundle layout)
    {
        var host = GameHost(layout); var doc = host.Document;
        host.Run("add_tree", new()); host.Run("add_tree", new());
        using var form = Window(); LayoutPageControl view = null;
        using var owned = view = new LayoutPageControl(layout.Tabs.Single(t => t.Id == "country").Page, host, () => view.Reload(doc));
        view.ErrorOccurred += e => throw new InvalidOperationException("tree draft", e);
        form.Controls.Add(view); form.Show(); view.Reload(doc);
        var list = All(view).OfType<ListView>().Single(); list.Items[0].Selected = true; Application.DoEvents();
        var name = All(view).OfType<TextBox>().Single(t => t.Name == "name"); name.Text = "draft tree";
        view.PendingChangesPrompt = _ => DialogResult.Cancel;
        list.SelectedIndices.Clear(); list.Items[1].Selected = true; Application.DoEvents();
        Check(list.SelectedIndices[0] == 0 && name.Text == "draft tree", "cancel tree switch retains draft");
        view.PendingChangesPrompt = _ => DialogResult.Yes;
        list.SelectedIndices.Clear(); list.Items[1].Selected = true; Application.DoEvents();
        Check(((System.Text.Json.Nodes.JsonObject)((BtlVector)doc.Root.F[10]).V[0])["name"]?.ToString() == "draft tree",
            "tree draft applies to original tree");
        Check(!view.HasPendingChanges && list.SelectedIndices[0] == 1, "tree selection continues after apply");
    }
}
