using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class MainEditorForm
{
    (int Uid, int Cell, Point Start)? _deploymentDrag;

    void StartDeploymentDrag(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || ModifierKeys != Keys.None || mapCanvas.BrushMode ||
            ActivePageId is not ("territory" or "unit") || !HasDoc || !_front.CanExport || !new StrategicMap(Doc).Enabled) return;
        int cell = mapCanvas.HitTestCell(e.Location);
        if (cell < 0 || cell != CursorCell) return;
        var unit = mapCanvas.Cells[cell].Unit;
        if (ActivePageId == "unit" && _editorPages["unit"].SelectedCellRecord is int index)
            unit = (BtlCore.Front.BtlTable)FrontNav.Agents(Doc).V[index];
        if (FrontNav.AgentU16N(unit, 2) is ushort uid) _deploymentDrag = (uid, cell, e.Location);
    }

    int DeploymentDropCell(Point point)
    {
        if (_deploymentDrag is not { } drag || !mapCanvas.ClientRectangle.Contains(point)) return -1;
        var size = SystemInformation.DragSize;
        if (Math.Abs(point.X - drag.Start.X) < size.Width / 2 && Math.Abs(point.Y - drag.Start.Y) < size.Height / 2) return -1;
        return mapCanvas.HitTestCell(point);
    }

    void DropDeploymentUnit(Point point)
    {
        if (_deploymentDrag is not { } drag) return;
        int to = DeploymentDropCell(point);
        _deploymentDrag = null; mapCanvas.DropPreviewIndex = -1;
        if (to < 0 || to == drag.Cell) return;
        if (!RunNativeEdit(() => new StrategicMap(Doc).MoveUnit(drag.Uid, drag.Cell, to))) return;
        var unit = FrontNav.TableItems(FrontNav.Agents(Doc)).First(u => FrontNav.AgentU16N(u, 2) == drag.Uid);
        if (FrontNav.DeployedCell(unit) is int cell) CellSelectedClick(cell);
    }

    void ToggleSelectedProvinceBrush(int? anchor)
    {
        if (mapCanvas.ProvinceBrushAnchor.HasValue) { StopProvinceBrush(); return; }
        if (ActivePageId != "territory" || anchor == null || !HasDoc || !_front.CanExport ||
            !ResolvePendingDrafts("开启省份笔刷")) return;
        if (!CanPaintProvince(anchor.Value)) { statusLabel.Text = "请先在地图上选中一个省份"; return; }
        EndMapGesture();
        mapCanvas.ProvinceBrushAnchor = anchor;
        chkBrushMode.Checked = true;
        RefreshActiveEditorPage();
        statusLabel.Text = $"省份笔刷 · {anchor}，按住左键绘制，按 B 结束";
    }

    void StopProvinceBrush()
    {
        if (mapCanvas.ProvinceBrushAnchor.HasValue) chkBrushMode.Checked = false;
    }

    bool CanPaintProvince(int anchor)
    {
        if (!HasDoc || !_front.CanExport || anchor < 0) return false;
        var map = new StrategicMap(Doc);
        try { return map.Enabled && map.At(CursorCell) == anchor && map.Province(anchor) != null; }
        catch (BtlCore.Front.FrontEditException) { return false; }
    }

    void ToggleMapBrush()
    {
        if (!chkBrushMode.Checked && ActivePageId == "territory")
        {
            if (HasDoc) ToggleSelectedProvinceBrush(new StrategicMap(Doc).At(CursorCell));
            return;
        }
        chkBrushMode.Checked = !chkBrushMode.Checked;
    }

    void OpenProvinceBuilding(ScriptArgs args)
    {
        if (args.CellIndex is not int cell || args.Index is not int row ||
            !_editorPages.TryGetValue("site", out var page) || !ResolvePendingDrafts("编辑所选建筑")) return;
        StopProvinceBrush();
        CellSelectedClick(cell);
        tabControlRight.SelectedTab = tabControlRight.TabPages["site"];
        page.SelectCellRecord(row);
    }

    void SelectProvinceBrush(int? row, bool erase = false)
    {
        if (!HasDoc || !new StrategicMap(Doc).Enabled) throw new InvalidOperationException("请先启用集团军战略区域。");
        if (!erase && row == null) throw new InvalidOperationException("请在省份列表中选择一行。");
        if (_paletteWindow?.CommitSampleInputs() == false) return;
        StopProvinceBrush();
        int anchor = erase ? -1 : Convert.ToInt32(_stageHost.ReadBind("/5/6", "/0", row, null, "number", null, null));
        _sample ??= CellSample.Empty(Doc.Context);
        _sample.SetProvince(anchor, false);
        _brushParts = CellParts.Province;
        _maskChosen = true;
        DisplayBrushSample();
        chkBrushMode.Checked = true;
        mapCanvas.ShowProvinces = true;
        string hint = erase ? "擦除领土" : $"绘制省份 {anchor}";
        statusLabel.Text = hint + "。按住左键绘制，按 B 切回选格。";
    }

}
