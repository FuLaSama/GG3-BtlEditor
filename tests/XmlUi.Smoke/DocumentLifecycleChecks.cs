using System.Reflection;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static class DocumentLifecycleChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
    static void SetField(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    static void SetProperty(object obj, string name, object value) => obj.GetType().GetProperty(name, Private).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    static bool Dirty(MainEditorForm form) => (bool)typeof(MainEditorForm).GetProperty("HasUnexportedChanges", Private).GetValue(form);
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static IEnumerable<Control> All(Control root)
    {
        foreach (Control child in root.Controls)
        { yield return child; foreach (var nested in All(child)) yield return nested; }
    }

    public static void Run(string root)
    {
        using var form = new MainEditorForm(true) { ShowInTaskbar = false, Opacity = 0,
            StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
        form.Show();
        var host = Field<ScriptHost>(form, "_stageHost");
        var session = FrontSession.NewMap(3, 1, 0, 0, 3, 1, 20, 1, host.CreateSchemaContext());
        var doc = session.Document;
        SetField(form, "_front", session);
        Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        Check(!Dirty(form), "opened document starts clean");
        void Change(ushort version)
        {
            doc.Editing.Execute(() => FrontEdit.SetScalar(doc.Root, 0, "u16", version));
            Call(form, "OnXmlCommitted");
        }
        Change(2);
        Check(Dirty(form), "committed change is unexported");
        Call(form, "PerformUndoAction"); Check(!Dirty(form), "undo to opened content is clean despite changed revision");
        Call(form, "PerformRedoAction"); Check(Dirty(form), "redo restores dirty content");

        int prompts = 0;
        SetProperty(form, "UnsavedChangesPrompt", (Func<string, DialogResult>)(_ => { prompts++; return DialogResult.Cancel; }));
        var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        Call(form, "OnFormClosing", closing);
        Check(closing.Cancel && prompts == 1, "closing dirty document can be cancelled");
        ((Task)Call(form, "OpenPath", Path.Combine(root, "src/BtldMapEditor/samples/stage10101.json"))).GetAwaiter().GetResult();
        Check(ReferenceEquals(Field<FrontSession>(form, "_front"), session), "cancelled open retains current session");
        Check(!(bool)Call(form, "CreateNewMap", (ushort)2, (ushort)2, (ushort)0, (ushort)0,
            (ushort)2, (ushort)2, (ushort)20, (ushort)1, false), "cancelled new map does not replace document");
        Check(ReferenceEquals(Field<FrontSession>(form, "_front"), session), "cancelled new retains session");

        SetProperty(form, "UnsavedChangesPrompt", (Func<string, DialogResult>)(_ => DialogResult.Yes));
        SetProperty(form, "ExportBeforeLeaving", (Func<bool>)(() => false));
        Check(!(bool)Call(form, "CanLeaveDocument", "测试") && Dirty(form), "cancelled export prevents leaving");
        string output = Path.Combine(root, "artifacts", "document-lifecycle"); Directory.CreateDirectory(output);
        SetProperty(form, "ExportBeforeLeaving", (Func<bool>)(() =>
        {
            Call(form, "SaveBtlFile", Path.Combine(output, "saved.btl")); return true;
        }));
        Check((bool)Call(form, "CanLeaveDocument", "测试") && !Dirty(form), "successful export marks content clean and allows leaving");
        Change(3); Call(form, "PerformUndoAction"); Check(!Dirty(form), "undo to last export is clean");
        Call(form, "PerformRedoAction"); Check(Dirty(form), "redo after export is dirty");
        try
        {
            Call(form, "SaveBtlFile", output); // 目录不能作为输出文件，必须保留脏标记。
            throw new InvalidOperationException("expected write failure");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is IOException or UnauthorizedAccessException) { }
        Check(Dirty(form), "failed disk write does not mark document exported");
        SetProperty(form, "UnsavedChangesPrompt", (Func<string, DialogResult>)(_ => DialogResult.No));
        Check((bool)Call(form, "CanLeaveDocument", "测试") && Dirty(form), "discard decision is not a false save point");
        Call(form, "MarkExported"); Call(form, "TrackDocument", true);
        Check(Dirty(form), "new document requires first export even without edits");
        Call(form, "MarkExported");

        // 主窗口必须先处理控件草稿，再判断文档是否需要导出。
        var pages = Field<Dictionary<string, LayoutPageControl>>(form, "_editorPages");
        var stage = pages["stage"];
        Call(form, "ShowSettings");
        Field<TabControl>(form, "_settingsTabs").SelectedTab = (TabPage)stage.Parent;
        host.Run("add_target", new ScriptArgs()); Call(form, "OnXmlCommitted"); Call(form, "MarkExported");
        All(stage).OfType<ListView>().First().Items[0].Selected = true;
        var rounds = All(stage).OfType<NullableNumericUpDown>().Single(n => n.Name == "objective_value");
        string displayed = rounds.Text;
        rounds.Text = "45";
        stage.PendingChangesPrompt = _ => DialogResult.Cancel;
        Check(stage.HasPendingChanges && !Dirty(form), "unsubmitted input is distinct from document changes");
        closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        Call(form, "OnFormClosing", closing);
        Check(closing.Cancel && rounds.Text == "45", "close cancellation preserves form input");
        Check(!(bool)Call(form, "TryExportDocument"), "export cancellation at draft stage does not open file dialog");
        var leftTabs = Field<TabControl>(form, "tabControlLeft");
        var mapTab = leftTabs.SelectedTab;
        leftTabs.SelectedTab = leftTabs.TabPages.Cast<TabPage>().Single(t => t.Text == "注册表模式");
        Check(leftTabs.SelectedTab == mapTab && rounds.Text == "45", "mode switch cancellation retains form input");
        var layoutBefore = Field<ScriptHost>(form, "_stageHost");
        Call(form, "InstallEditorLayout");
        Check(ReferenceEquals(layoutBefore, Field<ScriptHost>(form, "_stageHost")) && rounds.Text == "45",
            "cancelled hot reload retains existing controls and host");
        stage.PendingChangesPrompt = _ => DialogResult.No;
        Check((bool)Call(form, "CanLeaveDocument", "测试") && rounds.Text == displayed && !Dirty(form),
            "discarding form input keeps the exported document clean");
        rounds.Text = "46";
        stage.PendingChangesPrompt = _ => DialogResult.Yes;
        SetProperty(form, "UnsavedChangesPrompt", (Func<string, DialogResult>)(_ => DialogResult.Cancel));
        Check(!(bool)Call(form, "CanLeaveDocument", "测试") && !stage.HasPendingChanges && Dirty(form),
            "applying draft still requires a separate export decision");
        Call(form, "SaveBtlFile", Path.Combine(output, "with-draft.btl"));
        Check(!Dirty(form), "export records the content after applying the draft");

        // 真实注册表绑定：工具失败后，后续修改必须写入回滚后的当前树。
        var tabs = Field<TabControl>(form, "tabControlLeft");
        tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(t => t.Text == "注册表模式");
        var registry = Field<FrontRegistryViewer>(form, "fbRegistryViewer");
        Field<CheckBox>(registry, "_editCurrent").Checked = true;
        registry.NavigateToPath("/");
        var oldRow = Field<ListView>(registry, "_list").Items[0];
        host.Execute("""
            editor.tool {id='rollback_view',title='rollback view',target='stage',run=function()
              editor.data.set('/0','u16',999)
              error('injected tool failure')
            end}
            editor.action('rollback_action',function()
              editor.data.set('/0','u16',998)
              error('injected action failure')
            end)
            """, "document-lifecycle-test.lua");
        string before = BtlFrontJson.Serialize(doc);
        try { Call(form, "ExecuteTool", "rollback_view", new ScriptArgs()); throw new Exception("expected tool failure"); }
        catch (TargetInvocationException ex) when (ex.InnerException is FrontEditException) { }
        Check(before == BtlFrontJson.Serialize(doc), "failed tool restores document");
        var current = Field<ListView>(registry, "_list").Items[0];
        Check(!ReferenceEquals(oldRow.Tag, current.Tag), "tool failure invalidates registry node tags");
        Call(registry, "ApplyScalarEdit", current.Tag, "7", current);
        Check(Convert.ToInt32(((BtlScalar)doc.Root.F[0]).V) == 7, "registry edit after tool failure affects current tree");
        try { Call(form, "RunEdit", "rollback_action", new ScriptArgs()); throw new Exception("expected action failure"); }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { }
        current = Field<ListView>(registry, "_list").Items[0];
        Call(registry, "ApplyScalarEdit", current.Tag, "8", current);
        Check(Convert.ToInt32(((BtlScalar)doc.Root.F[0]).V) == 8, "registry edit after map action failure affects current tree");
        Console.WriteLine("Document lifecycle PASS: dirty/save points, draft/leave/export cancellation, hot reload, tool/action rollback view bindings.");
    }
}
