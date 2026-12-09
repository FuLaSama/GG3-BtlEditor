using BtlCore.Front;
using BtlCore.Scripting;

namespace BtldMapEditor;

public partial class LayoutPageControl
{
    readonly Dictionary<Control, Func<Action>> _detailDrafts = new();
    BtlFrontDocument _displayDocument;
    bool _resolvingDrafts;

    /// <summary>Yes 应用、No 放弃、Cancel 留在当前对象。可由宿主提供统一交互。</summary>
    public Func<string, DialogResult> PendingChangesPrompt { get; set; }

    IEnumerable<BoundSection> DraftSections => _bound.Concat<BoundSection>(_lists).Concat(_trees);
    static bool IsDraft(Control editor) => !editor.IsDisposed && _displayed.TryGetValue(editor, out _)
        && EditorChanged(editor);
    static bool IsEditableData(FormRow row) => row.Field.Enabled && !row.Field.ReadOnly
        && (!string.IsNullOrEmpty(row.Field.Action) || !string.IsNullOrEmpty(row.Field.Bind)
            || !string.IsNullOrEmpty(row.Holder.Section.Bind));
    public bool HasPendingChanges => DraftSections.Any(section => section.EditorRows.Any(row =>
            IsEditableData(row) && IsDraft(row.Editor)))
        || _detailDrafts.Keys.Any(IsDraft);

    public bool ResolvePendingChanges(string reason)
    {
        _provinceInspector?.FinishNumberInput();
        if (_resolvingDrafts || !HasPendingChanges) return true;
        string message = "此页面有尚未提交的修改。" + reason
            + "\n\n选择“是”应用修改，“否”放弃修改，“取消”继续编辑。";
        var choice = PendingChangesPrompt?.Invoke(message) ?? MessageBox.Show(this, message,
            "尚未提交的修改", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button3);
        if (choice == DialogResult.Yes) return TryApplyPendingChanges();
        if (choice != DialogResult.No) return false;
        DiscardPendingChanges();
        return true;
    }

    public bool TryApplyPendingChanges()
    {
        if (_resolvingDrafts || !HasPendingChanges) return true;
        if (_displayDocument == null || !ReferenceEquals(_displayDocument, _host.Document))
        {
            ShowError(new FrontEditException("草稿属于之前的文档，不能写入当前文档。请先返回原文档或放弃草稿。"));
            return false;
        }
        _resolvingDrafts = true;
        var detailBindings = _details.Where(item => item.Binding != null)
            .Select(item => (Binding: item.Binding, item.Binding.Path, item.Binding.Pending)).ToArray();
        try
        {
            // 先读取并验证全部输入，再写入；跨栏目应用仍只有一个事务。
            var changes = new List<Action>();
            foreach (var section in DraftSections)
            {
                var rows = section.EditorRows.Where(row => IsEditableData(row) && IsDraft(row.Editor)).ToArray();
                if (rows.Length == 0) continue;
                foreach (var row in rows.Where(row => !string.IsNullOrEmpty(row.Field.Action)))
                {
                    var action = row.Field.Action;
                    var args = new ScriptArgs { Value = ReadInput(row.Editor), Index = section.ShownIndex, CellIndex = _cell };
                    changes.Add(() => _host.Run(action, args));
                }
                if (rows.All(row => !string.IsNullOrEmpty(row.Field.Action))) continue;
                var command = section.Section.Commands.FirstOrDefault(c => c.Id == "update" && c.Enabled);
                if (command == null || !string.IsNullOrEmpty(command.Handler))
                    throw new FrontEditException("当前栏目没有可用于应用草稿的保存动作，请使用该栏目的操作按钮或放弃修改。");
                if (section.ShownIndex == null)
                    throw new FrontEditException("请先选中对象，再应用修改。");
                var input = ReadInputs(section.Editors);
                if (section is TreeSection tree && tree.ShownNodePath != null)
                    input["path"] = tree.ShownNodePath.Select(i => (object)i).ToArray();
                var update = new ScriptArgs { Index = section.ShownIndex, CellIndex = _cell, Input = input };
                if (!string.IsNullOrEmpty(section.Section.Bind) && section.Section.Bind[0] != '/')
                { update.ObjectPath = section.Section.Bind; update.ObjectIndex = section.ShownIndex; }
                changes.Add(() => _host.Run(command.Script, update));
            }
            foreach (var pair in _detailDrafts.Where(pair => IsDraft(pair.Key)).ToArray())
                changes.Add(pair.Value());
            _host.Document.Editing.Execute(() => { foreach (var change in changes) change(); });
            AcceptAllDrafts();
            Reload(_host.Document);
            _committed?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            // 文档事务已经回滚，原输入保留，用户可以修正后再应用。
            foreach (var before in detailBindings)
            { before.Binding.Path = before.Path; before.Binding.Pending = before.Pending; }
            // 其他视图可能仍引用被回滚事务替换的节点；本页草稿则继续保留。
            _resolvingDrafts = false;
            _committed?.Invoke();
            ShowError(ex);
            return false;
        }
        finally { _resolvingDrafts = false; }
    }

    public void DiscardPendingChanges()
        => DiscardInputs(DraftSections.SelectMany(s => s.EditorRows.Select(r => r.Editor)).Concat(_detailDrafts.Keys));

    static bool CellSection(LayoutSection section) => !string.IsNullOrEmpty(section.Resolve)
        || section.Filter == "cell" || (section.Bind?.Contains("{cell}") ?? false);

    public void DiscardCellInputs()
    {
        var forms = DraftSections.Where(s => CellSection(s.Section)).SelectMany(s => s.EditorRows.Select(r => r.Editor));
        var panels = _details.Where(d => CellSection(d.Section)
            || _lists.Any(l => l.Section.Filter == "cell" && l.Section.Bind == d.Section.Selection)).ToArray();
        DiscardInputs(forms.Concat(_detailDrafts.Keys.Where(e => panels.Any(d => d.Panel.Contains(e)))));
    }

    internal void LeaveCellDrafts(int next)
    {
        if (_cell != next) _provinceInspector?.FinishNumberInput();
        if (_cell != next && HasPendingChanges) DiscardCellInputs();
    }

    void DiscardInputs(IEnumerable<Control> controls)
    {
        bool loading = _loading;
        _loading = true;
        try
        {
            foreach (var editor in controls.Distinct())
            {
                if (editor.IsDisposed || !_displayed.TryGetValue(editor, out var shown)) continue;
                if (editor is ComboBox combo && shown.SelectedIndex is int selected) combo.SelectedIndex = selected;
                else if (editor is CheckBox check && shown.CheckState is CheckState state) check.CheckState = state;
                else editor.Text = shown.Text;
                _inputErrors.SetError(editor, "");
            }
            foreach (var section in DraftSections) ApplyGates(section);
        }
        finally { _loading = loading; }
    }

    static void AcceptDraft(Control editor)
    {
        var shown = _displayed.GetValue(editor, _ => new EditorSnapshot());
        shown.Text = editor.Text;
        shown.CheckState = editor is CheckBox check ? check.CheckState : null;
        shown.SelectedIndex = editor is ComboBox combo ? combo.SelectedIndex : null;
    }
    void AcceptSectionDrafts(BoundSection section)
    {
        foreach (var row in section.EditorRows) AcceptDraft(row.Editor);
    }
    void AcceptAllDrafts()
    {
        foreach (var section in DraftSections) AcceptSectionDrafts(section);
        foreach (var editor in _detailDrafts.Keys) if (!editor.IsDisposed) AcceptDraft(editor);
    }
    void RegisterDetailDraft(Control editor, Func<Action> capture)
    {
        _detailDrafts.Add(editor, capture);
        editor.Disposed += (_, _) => _detailDrafts.Remove(editor);
    }

    void ChangeListSelection(ListSection holder)
    {
        if (_loading) return;
        int? next = SelectedListRow(holder);
        if (next == holder.ShownIndex) return;
        if (!ResolvePendingChanges("是否切换到另一个列表对象？"))
        {
            bool loading = _loading; _loading = true;
            try
            {
                holder.View.SelectedIndices.Clear();
                int previous = holder.ShownIndex is int shown ? holder.Rows.IndexOf(shown) : -1;
                if (previous >= 0) holder.View.Items[previous].Selected = true;
            }
            finally { _loading = loading; }
            return;
        }
        bool wasLoading = _loading; _loading = true;
        try
        {
            holder.View.SelectedIndices.Clear();
            int row = next is int selected ? holder.Rows.IndexOf(selected) : -1;
            if (row >= 0) holder.View.Items[row].Selected = true;
        }
        finally { _loading = wasLoading; }
        using var update = BeginUiUpdate();
        ShowSelection(holder);
        RefreshDetails(selectionBind: holder.Section.Bind);
    }

    void ChangeTreeSelection(TreeSection tree, bool nodeOnly)
    {
        if (_loading) return;
        if (nodeOnly && !HasPendingChanges) { ShowTreeSelection(tree); return; }
        int? next = tree.List.SelectedIndices.Count == 0 ? null : tree.List.SelectedIndices[0];
        int[] path = nodeOnly ? NodePath(tree.Nodes.SelectedNode) : null;
        int? oldIndex = tree.ShownIndex;
        int[] oldPath = tree.ShownNodePath;
        bool proceed = ResolvePendingChanges("是否切换行为树或节点？");
        if (!proceed) { next = oldIndex; path = oldPath; }
        bool loading = _loading; _loading = true;
        try
        {
            tree.List.SelectedIndices.Clear();
            if (next is int selected && selected < tree.List.Items.Count) tree.List.Items[selected].Selected = true;
            if (proceed) FillNodes(tree);
            var nodes = tree.Nodes.Nodes;
            TreeNode target = null;
            if (path != null) foreach (int part in path)
            {
                if (part < 0 || part >= nodes.Count) { target = null; break; }
                target = nodes[part]; nodes = target.Nodes;
            }
            tree.Nodes.SelectedNode = target;
            if (proceed) ShowTreeSelection(tree);
        }
        finally { _loading = loading; }
    }
}
