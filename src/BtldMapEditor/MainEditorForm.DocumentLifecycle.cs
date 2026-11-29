using BtlCore.Front;

namespace BtldMapEditor;

public partial class MainEditorForm
{
    BtlFrontDocument _trackedDocument;
    BtlFrontDocument _exportedSnapshot;
    bool _resolvingDrafts;

    // 可注入交互决策，使真实窗口流程也能在自动化测试中验证取消与失败。
    internal Func<string, DialogResult> UnsavedChangesPrompt { get; set; }
    internal Func<bool> ExportBeforeLeaving { get; set; }

    bool HasUnexportedChanges => HasDoc && (_front?.CanExport ?? false)
        && (_exportedSnapshot == null || !ReferenceEquals(_trackedDocument, Doc)
            || !BtlFrontJson.ContentEquals(_exportedSnapshot, Doc));

    void TrackDocument(bool newlyCreated = false)
    {
        _trackedDocument = Doc;
        _exportedSnapshot = !newlyCreated && HasDoc && (_front?.CanExport ?? false)
            ? BtlFrontJson.CloneDocument(Doc) : null;
        UpdateDocumentCaption();
    }

    void MarkExported()
    {
        _trackedDocument = Doc;
        _exportedSnapshot = BtlFrontJson.CloneDocument(Doc);
        UpdateDocumentCaption();
    }

    void UpdateDocumentCaption()
    {
        string name = string.IsNullOrEmpty(_loadedFilePath) ? "新建关卡" : Path.GetFileName(_loadedFilePath);
        Text = "BTLD 关卡与地图逻辑编辑器 - GG3 Mod Tools"
            + (HasDoc ? " · " + name + (HasUnexportedChanges ? " *" : "") : "");
    }

    bool ResolvePendingDrafts(string reason)
    {
        if (_resolvingDrafts) return true;
        _resolvingDrafts = true;
        try
        {
            if (fbRegistryViewer != null && !fbRegistryViewer.CommitInlineEdit()) return false;
            foreach (var page in _editorPages.Values.ToArray())
                if (!page.ResolvePendingChanges(reason)) return false;
            return true;
        }
        finally { _resolvingDrafts = false; }
    }

    bool CanLeaveDocument(string reason)
    {
        EndMapGesture();
        if (!ResolvePendingDrafts(reason)) return false;
        if (!HasUnexportedChanges) return true;
        var decision = UnsavedChangesPrompt?.Invoke(reason) ?? MessageBox.Show(this,
            "当前关卡有尚未导出的修改。\n\n是：先导出，再" + reason
            + "\n否：放弃修改并继续\n取消：返回编辑器",
            "尚未导出的修改", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button3);
        if (decision == DialogResult.No) return true;
        if (decision != DialogResult.Yes) return false;
        try
        {
            bool exported = ExportBeforeLeaving?.Invoke() ?? TryExportDocument();
            // 对话框取消、写入失败或保存后又产生修改，均不能离开。
            return exported && !HasUnexportedChanges;
        }
        catch (Exception ex)
        {
            if (_strictLayout) throw;
            MessageBox.Show(this, "导出失败：\n" + ex.Message, "导出失败",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && !CanLeaveDocument("关闭编辑器")) e.Cancel = true;
    }

    /// <summary>成功或回滚后统一重投影。注册表先失效，防止后续页面读取失败留下旧节点。</summary>
    void RefreshAfterEdit(bool refreshPages = true)
    {
        if (!HasDoc) return;
        RefreshRegistryViewIfVisible();
        mapCanvas.ReloadCells(Doc);
        if (_selectedCellIdx >= mapCanvas.Cells.Count) _selectedCellIdx = -1;
        if (refreshPages) RefreshEditorPages();
        else foreach (var id in _editorPages.Keys) _staleEditorPages.Add(id);
        RefreshSelectedTerrainUi();
        UpdateDocumentCaption();
    }
}
