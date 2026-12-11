using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

internal sealed class CellPaletteForm : Form
{
    internal static readonly (CellParts Part, string Title)[] TerrainFilters =
    [
        (CellParts.Climate, "地质"), (CellParts.Sea, "水面"), (CellParts.Main, "主地形"),
        (CellParts.Secondary, "次地形"), (CellParts.Decor, "装饰"), (CellParts.Flags, "地形标记")
    ];
    readonly LayoutBundle _bundle;
    readonly ScriptHost _host = new();
    readonly ComboBox _category = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    readonly FrontRegistryViewer _raw = new() { Dock = DockStyle.Fill };
    readonly Label _summary = new() { AutoSize = true, Margin = new Padding(5) };
    readonly Dictionary<CellParts, CheckBox> _checks = new();
    readonly CheckBox _terrain = new() { Text = "全部地形", AutoSize = true, AutoCheck = false };
    readonly Dictionary<string, (CellParts Parts, string Title)> _categories;
    readonly Action<CellParts> _maskChanged;
    readonly List<LayoutSection> _sampleTerrainFields = new();
    LayoutPageControl _view, _gallery;
    CellSample _sample;
    CellParts _mask;
    bool _updating;
    string _viewId;
    public event Action<PaletteTarget> LayerChanged;
    public event Action SampleChanged;
    public void SelectLayer(PaletteTarget layer) { if (_gallery != null) _gallery.ActivePaletteTarget = layer; }
    public void SelectMaterial(PaletteTarget layer, PaletteItem item) => _gallery?.SelectMaterial(layer, item);

    public CellPaletteForm(LayoutBundle bundle, Dictionary<string, (CellParts Parts, string Title)> categories,
        Action pick, Action<CellParts> maskChanged, Action<PaletteItem, PaletteTarget> material, Action<PaletteTarget> clear)
    {
        Text = "调色板";
        Size = new Size(610, 720);
        MinimumSize = new Size(420, 480);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        _bundle = bundle;
        _categories = categories;
        _maskChanged = maskChanged;
        _host.ConfigureFields(bundle.Fields);
        foreach (var script in bundle.Scripts) _host.Execute(script.Text, script.Name);

        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        var pickButton = new Button { Text = "从光标格取色", AutoSize = true };
        pickButton.Click += (_, _) => pick();
        header.Controls.AddRange([pickButton, _summary]);
        var filters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        filters.Controls.Add(new Label { Text = "刷写（勾选空项会擦除）", AutoSize = true, Margin = new Padding(3, 5, 6, 0) });
        filters.Controls.Add(_terrain);
        void Filter(CellParts part, string title)
        {
            var check = new CheckBox { Text = title, Tag = title, AutoSize = true };
            _checks.Add(part, check);
            filters.Controls.Add(check);
            check.CheckedChanged += (_, _) =>
            {
                if (!_updating) ChangeMask(check.Checked ? _mask | part : _mask & ~part);
            };
        }
        _terrain.Click += (_, _) => ChangeMask((_mask & CellParts.Terrain) == CellParts.Terrain
            ? _mask & ~CellParts.Terrain : _mask | CellParts.Terrain);
        foreach (var (part, title) in TerrainFilters) Filter(part, title);
        foreach (var (part, title) in categories.Values.Where(c => c.Parts != CellParts.Terrain)) Filter(part, title);

        var chooser = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
        foreach (var category in categories.Values) _category.Items.Add(category.Title);
        _category.SelectedIndex = 0;
        var save = new Button { Text = "应用样本修改", AutoSize = true };
        save.Click += (_, _) => CommitSampleInputs();
        chooser.Controls.AddRange([_category, save]);
        var page = new TabPage("样本");
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        page.Controls.Add(scroll);
        page.Controls.Add(chooser);
        _fieldPanel = scroll;
        _tabs.TabPages.Add(page);
        var materials = bundle.Tabs.FirstOrDefault(t => t.Id == "materials");
        if (materials != null)
        {
            var galleryPage = new TabPage("地形素材") { AutoScroll = true };
            var gallery = new LayoutPage { Id = materials.Page.Id };
            foreach (var section in materials.Page.Sections)
            {
                if (section.Kind == "form") _sampleTerrainFields.Add(section);
                else gallery.Sections.Add(section);
            }
            _gallery = new LayoutPageControl(gallery, _host, () => { });
            _gallery.PaletteSelected += material;
            _gallery.PaletteClearRequested += clear;
            _gallery.PaletteTargetChanged += layer => LayerChanged?.Invoke(layer);
            galleryPage.Controls.Add(_gallery);
            _tabs.TabPages.Add(galleryPage);
        }
        var raw = new TabPage("全部字段");
        raw.Controls.Add(_raw);
        _tabs.TabPages.Add(raw);
        _raw.DataChanged += (_, _) => RefreshSample();
        _tabs.Selecting += (_, e) => { if (!CommitSampleInputs()) e.Cancel = true; };
        _tabs.SelectedIndexChanged += (_, _) => { if (_tabs.SelectedTab == raw && _sample != null) _raw.LoadSample(_sample.Data); };
        _category.SelectionChangeCommitted += (_, _) =>
        {
            if (!CommitSampleInputs())
            { _category.SelectedIndex = _categories.Keys.ToList().IndexOf(_viewId); return; }
            BindFields();
        };
        Controls.Add(_tabs); Controls.Add(filters); Controls.Add(header);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing && !CommitSampleInputs()) e.Cancel = true; };
    }

    readonly Panel _fieldPanel;

    void ChangeMask(CellParts mask)
    {
        _mask = mask;
        ShowChecks();
        _maskChanged(mask);
    }

    void ShowChecks()
    {
        _updating = true;
        try
        {
            foreach (var (part, check) in _checks) check.Checked = (_mask & part) != 0;
            _terrain.CheckState = (_mask & CellParts.Terrain) switch
            { CellParts.Terrain => CheckState.Checked, CellParts.None => CheckState.Unchecked, _ => CheckState.Indeterminate };
        }
        finally { _updating = false; }
    }

    public void DisplaySample(CellSample sample, CellParts mask)
    {
        bool changed = !ReferenceEquals(_sample, sample);
        _sample = sample;
        _mask = mask;
        ShowChecks();
        if (changed) ClearFields();
        _raw.NotifyExternalDataChanged();
        _raw.LoadSample(sample?.Data);
        RefreshSample();
    }

    void RefreshSample()
    {
        _fieldPanel.Enabled = _raw.Enabled = _sample != null;
        foreach (var (part, check) in _checks)
        {
            string status = "";
            if (_sample != null && part == CellParts.Sea) status = _sample.HasContent(part) ? "（有水）" : "（无水）";
            else if (_sample != null && !_sample.HasContent(part)) status = "（空）";
            check.Text = check.Tag + status;
        }
        if (_sample == null) { _summary.Text = "尚未取色，可直接选地形素材"; _gallery?.HighlightPalettes(null); SampleChanged?.Invoke(); return; }
        var data = _sample.Data;
        _host.Load(data);
        string origin = _sample.SourceCell is int i ? $"来自格 {i}" : "素材样本";
        _summary.Text = $"{origin} · {FrontNav.Agents(data)?.V.Count ?? 0} 支部队，{FrontNav.Events(data)?.V.Count ?? 0} 条地块记录";
        _gallery?.HighlightPalettes(FrontNav.RebuildCells(data).FirstOrDefault());
        BindFields();
        _raw.NotifyExternalDataChanged();
        if (_tabs.SelectedTab?.Text == "全部字段") _raw.LoadSample(data);
        SampleChanged?.Invoke();
    }

    void ClearFields()
    {
        foreach (Control child in _fieldPanel.Controls.Cast<Control>().ToArray()) child.Dispose();
        _view = null;
        _viewId = null;
    }

    void BindFields()
    {
        if (_sample == null || _category.SelectedIndex < 0) return;
        string id = _categories.Keys.ElementAt(_category.SelectedIndex);
        if (id != _viewId || id == "territory")
        {
            ClearFields();
            _viewId = id;
            if (id == "territory") { _view = null; BuildProvinceFields(); return; }
            string pageId = id == "deployment" ? "points" : id;
            var source = _bundle.Tabs.FirstOrDefault(t => t.Id == pageId)?.Page;
            if (source == null) { _view = null; return; }
            var layout = new LayoutPage { Id = source.Id };
            if (id == "terrain") layout.Sections.AddRange(_sampleTerrainFields);
            layout.Sections.AddRange(source.Sections.Where(s => (id != "terrain" || s.Kind is not ("palettes" or "label"))
                && (id != "objectives" || s.Id is "cell_marker" or "event_details")
                && !s.Commands.Any(c => !string.IsNullOrEmpty(c.Handler))));
            _view = new LayoutPageControl(layout, _host, RefreshSample);
            _fieldPanel.Controls.Add(_view);
        }
        if (_view != null) { _view.FollowMapCursor(0, refresh: false); _view.Reload(_sample.Data); }
    }

    void BuildProvinceFields()
    {
        var data = _sample.Data;
        var strategy = new StrategicMap(data);
        var strip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        int maximum = data.Context.WideProvinceIndices ? int.MaxValue :
            BtlCore.Fb.WideCellBtl.IsEnabled(data) ? BtlCore.Fb.WideCellBtl.MaxCellIndex : short.MaxValue;
        var anchor = new NumericUpDown { Minimum = -1, Maximum = maximum, Value = strategy.At(0) };
        var label = new CheckBox { Text = "显示集团军名牌", AutoSize = true, Checked = strategy.HasLabel(0) };
        strip.Controls.AddRange([new Label { Text = "所属省份锚点", AutoSize = true }, anchor, label]);
        void Set() => _sample.SetProvince((int)anchor.Value, label.Checked);
        anchor.ValueChanged += (_, _) => Set();
        label.CheckedChanged += (_, _) => Set();
        _fieldPanel.Controls.Add(strip);
    }

    public bool CommitSampleInputs() => _sample == null || (_raw.CommitInlineEdit() && (_view?.TryApplyPendingChanges() ?? true));
}
