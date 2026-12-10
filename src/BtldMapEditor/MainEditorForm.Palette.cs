using System.Runtime.InteropServices;
using System.Text;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class MainEditorForm
{
    const string ClipboardFormat = "GG3.BTL.MapCell.v1";
    CellSample _sample, _strokeSample;
    CellParts _brushParts = CellParts.Terrain, _strokeParts;
    bool _maskChosen;
    PaletteTarget _offsetLayer = PaletteTarget.Climate;
    CellPaletteForm _paletteWindow;
    Form _settingsWindow;
    TabControl _settingsTabs;
    LayoutPageControl _rosterView;
    internal Action<string, string> WriteMapClipboard { get; set; } = (payload, readable) =>
        Clipboard.SetDataObject(CreateClipboardData(payload, readable), true, 3, 50);
    internal Func<string> ReadMapClipboard { get; set; } = () => ReadClipboardPayload(Clipboard.GetDataObject());

    static DataObject CreateClipboardData(string payload, string readable)
    {
        var data = new DataObject();
        data.SetData(ClipboardFormat, false, new MemoryStream(Encoding.UTF8.GetBytes(payload), writable: false));
        data.SetText(readable);
        return data;
    }

    static string ReadClipboardPayload(IDataObject data) => data?.GetData(ClipboardFormat, false) is MemoryStream bytes
        ? Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0') : null;

    static readonly Dictionary<string, (CellParts Parts, string Title)> CellCategories = new()
    {
        ["terrain"] = (CellParts.Terrain, "地形"), ["unit"] = (CellParts.Units, "部队"),
        ["site"] = (CellParts.Buildings, "建筑"), ["fort"] = (CellParts.Forts, "工事"),
        ["objectives"] = (CellParts.State, "地块状态"), ["deployment"] = (CellParts.Points, "增援与撤离"),
        ["territory"] = (CellParts.Province, "省份")
    };

    void AddMapTools(FlowLayoutPanel toolbar)
    {
        void Add(string title, Action run)
        {
            var button = new Button { Text = title, AutoSize = true, Margin = new Padding(2) };
            button.Click += (_, _) => run();
            toolbar.Controls.Add(button);
        }
        Add("取色", () => { if (PickCellSample()) ShowPalette(); });
        Add("调色板", ShowPalette);
        Add("全局配置", ShowSettings);
    }

    void MoveMapCursor(int cell)
    {
        mapCanvas.SelectedCellIndex = cell;
        foreach (var page in _editorPages.Values)
            page.LeaveCellDrafts(cell);
    }

    bool PickCellSample()
    {
        if (!HasDoc || CursorCell < 0) { statusLabel.Text = "先在地图上点击要取色的格子"; return false; }
        _sample = CellSample.Capture(Doc, CursorCell);
        if (!_maskChosen) _brushParts = CellParts.Terrain;
        DisplayBrushSample();
        statusLabel.Text = $"已从格 {CursorCell} 取得整格样本";
        return true;
    }

    void ClearTerrainBrush()
    {
        _sample = _strokeSample = null;
        _brushParts = CellParts.Terrain;
        _maskChosen = false;
        DisplayBrushSample();
    }

    void DisplayBrushSample()
    {
        if (_paletteWindow != null) _paletteWindow.DisplaySample(_sample, _brushParts);
        else RefreshTerrainBrush();
    }

    void SetTerrainLayer(PaletteTarget layer)
    {
        if (_offsetLayer == layer) return;
        _offsetLayer = layer;
        if (_editorPages.TryGetValue("terrain", out var terrain)) terrain.ActivePaletteTarget = layer;
        _paletteWindow?.SelectLayer(layer);
        RefreshTerrainBrush();
    }

    void RefreshTerrainBrush()
    {
        if (!_editorPages.TryGetValue("terrain", out var terrain)) return;
        PaletteItem material = null;
        bool showWater = _offsetLayer == PaletteTarget.Climate && (_brushParts & (CellParts.Sea | CellParts.Climate)) == CellParts.Sea;
        if (_sample != null)
        {
            var cell = FrontNav.RebuildCells(_sample.Data).FirstOrDefault();
            var items = _offsetLayer == PaletteTarget.Climate ? EditorPaletteCatalog.Climate : EditorPaletteCatalog.Terrain;
            var matches = LayoutPageControl.MaterialMatch(cell, _offsetLayer);
            material = items.FirstOrDefault(item => matches(item) && (_offsetLayer != PaletteTarget.Climate || (item.Sea == true) == showWater));
        }
        terrain.SelectMaterial(_offsetLayer, material);
        _paletteWindow?.SelectMaterial(_offsetLayer, material);
        if (_sample == null)
        {
            terrain.SetText("brush", "画笔：未选择。点选贴图后拖到地图，V 随机变种，O 随机偏移。");
            return;
        }
        var parts = new List<string>();
        if ((_brushParts & CellParts.Terrain) == CellParts.Terrain) parts.Add("全部地形");
        else parts.AddRange(CellPaletteForm.TerrainFilters.Where(f => (_brushParts & f.Part) != 0).Select(f => f.Title));
        parts.AddRange(CellCategories.Values.Where(c => c.Parts != CellParts.Terrain && (_brushParts & c.Parts) != 0).Select(c => c.Title));
        string source = (_brushParts & CellSample.PartForLayer(_offsetLayer)) != 0 ? material?.Label : null;
        if (showWater || _brushParts == CellParts.Sea) source = _sample.HasContent(CellParts.Sea) ? "添加水面" : "清除水面";
        source ??= _sample.SourceCell is int i ? $"格 {i} 的样本" : "调色板样本";
        string scope = parts.Count == 0 ? "未勾选类别" : string.Join("、", parts);
        terrain.SetText("brush", $"画笔：{source}。刷写范围：{scope}。{(chkBrushMode.Checked ? "已开启" : "按 B 开启")}。");
    }

    void ShowPalette()
    {
        if (!HasDoc || !_front.CanExport) { statusLabel.Text = "请先打开可编辑的地图"; return; }
        if (_paletteWindow == null)
        {
            _paletteWindow = new CellPaletteForm(_layoutBundle, CellCategories, () => PickCellSample(),
                mask => { _brushParts = mask; _maskChosen = true; RefreshTerrainBrush(); RefreshActiveEditorPage(); },
                ChooseMaterial, ClearSampleLayer);
            _paletteWindow.FormClosed += (_, _) => _paletteWindow = null;
            _paletteWindow.LayerChanged += SetTerrainLayer;
            _paletteWindow.SampleChanged += RefreshTerrainBrush;
            _paletteWindow.SelectLayer(_offsetLayer);
            _paletteWindow.DisplaySample(_sample, _brushParts);
        }
        if (_paletteWindow.Visible) _paletteWindow.Activate(); else _paletteWindow.Show(this);
    }

    void ChooseMaterial(PaletteItem item, PaletteTarget target)
    {
        if (!HasDoc) return;
        if (_paletteWindow?.CommitSampleInputs() == false) return;
        _sample ??= CellSample.Empty(Doc.Context);
        SetTerrainLayer(target);
        if (!_maskChosen && !_sample.SourceCell.HasValue) _brushParts = CellSample.PartForMaterial(target, item);
        _sample.SetMaterial(target, item);
        DisplayBrushSample();
    }

    void ClearSampleLayer(PaletteTarget layer) => ChooseMaterial(null, layer);

    void PerformCopyAction()
    {
        if (CursorCell < 0 || !CellCategories.TryGetValue(ActivePageId ?? "", out var category)) return;
        try
        {
            var sample = CellSample.Capture(Doc, CursorCell, category.Parts).WithRecordLocations(CursorCell);
            WriteMapClipboard(ActivePageId + "\n" + BtlFrontJson.Serialize(sample.Data), sample.Readable(category.Parts));
            statusLabel.Text = $"已复制格 {CursorCell} 的{category.Title}";
        }
        catch (ExternalException ex) { statusLabel.Text = "无法写入剪贴板：" + ex.Message; }
    }

    void PerformPasteAction()
    {
        if (CursorCell < 0 || !HasDoc || !_front.CanExport) return;
        try
        {
            string payload = ReadMapClipboard();
            int split = payload?.IndexOf('\n') ?? -1;
            string id = split < 0 ? "" : payload[..split];
            // 旧版本的剪贴板使用移动前的页签 ID。
            id = id switch { "events" => "objectives", "points" => "deployment", _ => id };
            if (!CellCategories.TryGetValue(id, out var category))
            { statusLabel.Text = "剪贴板中没有格子数据"; return; }
            var sample = new CellSample(BtlFrontJson.Parse(payload[(split + 1)..], Doc.Context)).WithRecordLocations(0);
            ApplySample(sample, CursorCell, category.Parts);
            statusLabel.Text = $"已将{category.Title}粘贴到格 {CursorCell}";
        }
        catch (Exception ex) { MapEditError(ex); }
    }

    void ApplySample(CellSample sample, int cell, CellParts parts)
    {
        sample.Apply(Doc, cell, parts);
        foreach (var (id, category) in CellCategories)
            if ((category.Parts & parts) != 0) _editorPages.GetValueOrDefault(id)?.DiscardCellInputs();
        if ((parts & CellParts.Points) != 0) _editorPages.GetValueOrDefault("objectives")?.DiscardCellInputs();
        RefreshAfterEdit();
    }

    void PaintCell(int cell)
    {
        if (!HasDoc || cell < 0 || cell >= mapCanvas.Cells.Count) return;
        if (mapCanvas.ProvinceBrushAnchor.HasValue)
        {
            if (_front.CanExport && _mapGesture != null) mapCanvas.PreviewProvinceCell(cell);
            return;
        }
        MoveMapCursor(cell);
        if (!_front.CanExport) { RefreshActiveEditorPage(); return; }
        try
        {
            if (_strokeSample == null)
            {
                if (_sample == null || _brushParts == CellParts.None || _paletteWindow?.CommitSampleInputs() == false)
                {
                    RefreshActiveEditorPage();
                    statusLabel.Text = _sample == null ? "先取色或从调色板选择素材" : "请确认样本并勾选要刷的类别";
                    return;
                }
                _strokeSample = new CellSample(BtlFrontJson.CloneDocument(_sample.Data));
                _strokeParts = _brushParts;
            }
            ApplySample(_strokeSample, cell, _strokeParts);
            statusLabel.Text = $"已刷到格 {cell}";
        }
        catch (Exception ex) { EndMapGesture(); MapEditError(ex); }
    }

    void MapEditError(Exception error)
    {
        RefreshAfterEdit();
        if (_strictLayout) throw new InvalidOperationException("格子操作失败", error);
        statusLabel.Text = error.GetBaseException().Message;
    }

    void InstallSettingsPages(List<TabPage> settings)
    {
        _settingsTabs = new TabControl { Dock = DockStyle.Fill, Multiline = true };
        _settingsTabs.TabPages.AddRange(settings.ToArray());
        _settingsTabs.SelectedIndexChanged += (_, _) => RefreshActiveEditorPage();
    }

    void ShowSettings()
    {
        if (!HasDoc || !_front.CanExport) { statusLabel.Text = "请先打开可编辑的地图"; return; }
        if (_settingsWindow == null)
        {
            _settingsWindow = new Form { Text = "关卡配置", Size = new Size(670, 760), ShowInTaskbar = false };
            _settingsWindow.Controls.Add(_settingsTabs);
            AddSelectionTools(_settingsWindow, () => new ScriptArgs
            {
                CellIndex = CursorCell >= 0 ? CursorCell : null,
                FactionIndex = _settingsTabs.SelectedTab is TabPage tab
                    ? _editorPages.GetValueOrDefault(tab.Name)?.SelectedRow("/4/0") : null
            }, "selected_faction");
            _settingsWindow.FormClosing += (_, e) =>
            {
                if (e.CloseReason != CloseReason.UserClosing) return;
                e.Cancel = true;
                _settingsWindow.Hide();
                RefreshActiveEditorPage();
            };
        }
        if (_settingsTabs.TabPages["stage"] is TabPage global) _settingsTabs.SelectedTab = global;
        if (_settingsWindow.Visible) _settingsWindow.Activate(); else _settingsWindow.Show(this);
        RefreshActiveEditorPage();
    }

    void CloseLayoutWindows()
    {
        _paletteWindow?.Close();
        _settingsWindow?.Dispose();
        _settingsWindow = null;
        _settingsTabs?.Dispose();
        _settingsTabs = null;
    }

    void SetAuxiliaryEditing(bool enabled)
    {
        if (_settingsWindow != null) _settingsWindow.Enabled = enabled;
        if (_paletteWindow != null) _paletteWindow.Enabled = enabled;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _paletteWindow?.Dispose();
            _settingsWindow?.Dispose();
            _settingsTabs?.Dispose();
        }
        base.Dispose(disposing);
    }

    void OpenRoster()
    {
        if (!HasDoc) return;
        var tab = _layoutBundle.Tabs.FirstOrDefault(t => t.Id == "roster");
        if (tab == null) return;
        using var dialog = new Form { Text = tab.Title, Size = new Size(620, 740),
            StartPosition = FormStartPosition.CenterParent, AutoScroll = true, ShowInTaskbar = false };
        var roster = new LayoutPageControl(tab.Page, _stageHost, () => { OnXmlCommitted(); _rosterView?.Reload(Doc); });
        _rosterView = roster;
        dialog.Controls.Add(roster);
        AddSelectionTools(dialog, () => new ScriptArgs { UnitIndex = roster.SelectedRow("/6/0") },
            "selected_unit", "selected_faction");
        dialog.FormClosing += (_, e) => { if (!roster.ResolvePendingChanges("关闭离图增援名册")) e.Cancel = true; };
        try { roster.Reload(Doc); dialog.ShowDialog(this); }
        finally { _rosterView = null; RefreshActiveEditorPage(); }
    }
}
