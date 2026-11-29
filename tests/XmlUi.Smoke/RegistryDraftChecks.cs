using System.Reflection;
using BtlCore.Front;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static class RegistryDraftChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Members).GetValue(target);
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    public static void Run(string root)
    {
        string directory = Path.Combine(root, "artifacts", "registry-drafts");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "source.btl");
        FrontSession.NewMap(3, 1, 0, 0, 3, 1, 20, 1).SaveBtl(path);

        using var form = new MainEditorForm(true) { ShowInTaskbar = false, Opacity = 0,
            StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
        form.Show();
        Call(form, "ApplyBtlFile", path); Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        var tabs = Field<TabControl>(form, "tabControlLeft");
        var mapTab = tabs.SelectedTab;
        var registryTab = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "注册表模式");
        tabs.SelectedTab = registryTab;
        var registry = Field<FrontRegistryViewer>(form, "fbRegistryViewer");
        var warnings = new List<string>();
        typeof(FrontRegistryViewer).GetProperty("InlineErrorReporter", Members)
            .SetValue(registry, (Action<string>)(message => warnings.Add(message)));
        void ExpectWarning(Action action, bool expected = true)
        {
            int before = warnings.Count;
            action();
            Check(expected ? warnings.Count > before : warnings.Count == before,
                expected ? "expected registry validation warning" : "unexpected repeated validation warning");
        }
        var source = Field<ComboBox>(registry, "_sourceChoice");
        source.SelectedIndex = 1;
        var allowEdit = Field<CheckBox>(registry, "_editCurrent");
        allowEdit.Checked = true;
        Check(registry.NavigateToPath("/"), "registry opens current root");
        var doc = registry.Document;
        var inline = Field<TextBox>(registry, "_inlineEdit");
        var row = Field<ListView>(registry, "_list").Items[0];
        Call(registry, "StartInlineEdit", row, row.SubItems[3].Bounds);
        inline.Text = "not-a-number";
        int history = doc.Editing.HistoryCount;

        Console.WriteLine("Registry drafts: parse and leave guards...");
        ExpectWarning(() => Check(!registry.CommitInlineEdit(), "parse failure reports unsuccessful commit"));
        Check(inline.Visible && inline.Text == "not-a-number", "parse failure retains input");
        Check(doc.Editing.HistoryCount == history && Convert.ToInt32(((BtlScalar)doc.Root.F[0]).V) == 1,
            "parse failure leaves data and history unchanged");
        ExpectWarning(() => Call(inline, "OnLostFocus", EventArgs.Empty), expected: false);
        Check(inline.Visible && inline.Text == "not-a-number", "unchanged rejected input does not reopen a warning on focus loss");
        ExpectWarning(() => Check(!(bool)Call(form, "CanLeaveDocument", "测试关闭"), "invalid registry draft blocks leaving"));
        ExpectWarning(() => tabs.SelectedTab = mapTab);
        Check(tabs.SelectedTab == registryTab && inline.Visible, "invalid registry draft cancels editor mode switch");
        ExpectWarning(() => Check(!registry.NavigateToPath("/1"), "invalid registry draft blocks path navigation"));
        var tree = Field<TreeView>(registry, "_tree");
        var selected = tree.SelectedNode;
        ExpectWarning(() => tree.SelectedNode = tree.Nodes[0].Nodes[0]);
        Check(tree.SelectedNode == selected, "invalid registry draft cancels tree selection");
        ExpectWarning(() => source.SelectedIndex = 0);
        Check(source.SelectedIndex == 1 && !registry.IsOriginalView && inline.Visible,
            "invalid registry draft cancels original/current source switch");
        ExpectWarning(() => allowEdit.Checked = false);
        Check(allowEdit.Checked && inline.Visible, "disabling editing cannot discard an invalid draft");
        Console.WriteLine("Registry drafts: corrected input and transaction rollback...");
        inline.Text = "2";
        Check(registry.CommitInlineEdit() && !inline.Visible, "corrected scalar commits and clears draft");
        Check(Convert.ToInt32(((BtlScalar)doc.Root.F[0]).V) == 2 && doc.Editing.HistoryCount == history + 1,
            "corrected scalar changes current document with one history frame");

        // 使用真实 FrontEdit 限制触发事务失败；回滚会换掉 Root 和向量节点。
        var vector = BtlFrontJson.NewVector("u16"); vector.V.Add((ushort)7);
        doc.Root.F[30] = vector;
        registry.NotifyExternalDataChanged(); registry.LoadDocument(doc, collapseAll: false);
        Check(registry.NavigateToPath("/30"), "registry opens test vector");
        row = Field<ListView>(registry, "_list").Items[0];
        Call(registry, "StartInlineEdit", row, row.SubItems[3].Bounds);
        inline.Text = "8";
        vector.Enc = "country_ai_bt";
        var before = BtlFrontJson.CloneDocument(doc);
        var oldRoot = doc.Root;
        history = doc.Editing.HistoryCount;
        ExpectWarning(() => Check(!registry.CommitInlineEdit(), "transaction failure reports unsuccessful commit"));
        Check(!ReferenceEquals(doc.Root, oldRoot) && BtlFrontJson.ContentEquals(before, doc), "failed edit really rolls back the document tree");
        Check(inline.Visible && inline.Text == "8" && doc.Editing.HistoryCount == history,
            "transaction failure retains draft without adding history");
        var currentRow = Field<ListView>(registry, "_list").Items[0];
        Check(ReferenceEquals(Field<ListViewItem>(registry, "_editingItem"), currentRow)
            && !ReferenceEquals(row.Tag, currentRow.Tag), "failed draft rebinds to the restored tree");
        var restored = (BtlVector)doc.Root.F[30]; restored.Enc = null;
        inline.Text = "9";
        Check(registry.CommitInlineEdit() && !inline.Visible, "corrected transaction can retry successfully");
        Check(Convert.ToInt32(restored.V[0]) == 9 && Convert.ToInt32(vector.V[0]) == 7
            && doc.Editing.HistoryCount == history + 1, "retry modifies the restored vector, not the detached one");
        Console.WriteLine("Registry drafts PASS: parse/transaction failure, leave/navigation/source guards, retry after rollback.");
    }

}
