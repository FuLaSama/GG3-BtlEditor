using LayerMap.Core;

namespace LayerMap.Desktop;

internal sealed partial class ImportForm : Form
{
    MapProject project = new();
    RasterFrame? frame;
    bool loading;
    readonly Dictionary<Layer, TextBox> paths = new();
    readonly NumericUpDown columns = Number(1, int.MaxValue, 140), rows = Number(1, int.MaxValue, 1);
    readonly NumericUpDown scalePercent = Number(1, 50000, 100);
    readonly CheckBox lockAspect = new() { Text = "锁定底图长宽比", AutoSize = true };
    readonly Label automaticRows = LabelFor("自动");
    readonly NumericUpDown low = Number(-20000, 20000, 0), high = Number(-20000, 60000, 6000);
    readonly ToolTip hints = new();
    readonly CheckBox landOnly = new() { Text = "省份只分配给陆地格", AutoSize = true };
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly TabPage previewTab = new("BTL 预览");
    readonly CropCanvas canvas = new();
    readonly PictureBox result = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(242, 244, 241) };
    readonly Label previewHint = new()
    {
        Dock = DockStyle.Fill,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "导入图层或打开北美示例即可预览",
        BackColor = Color.FromArgb(242, 244, 241)
    };
    readonly Label dimensions = new() { AutoSize = true };
    readonly ToolStripStatusLabel status = new() { Text = "准备就绪", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly TabControl settingsTabs = new() { Dock = DockStyle.Fill };
    readonly TableLayoutPanel left = SettingsPanel(), terrainPanel = SettingsPanel();
    static TableLayoutPanel SettingsPanel() => new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 1,
        Padding = new Padding(12)
    };
    readonly FlowLayoutPanel commands = Flow();
    readonly Button export = new() { Text = "导出 BTL…", AutoSize = true, Enabled = false, Padding = new Padding(12, 3, 12, 3) };

    public ImportForm(string? projectPath)
    {
        Text = "BTL 图层制图";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 9);
        MinimumSize = new Size(790, 560);
        ClientSize = new Size(1100, 740);
        StartPosition = FormStartPosition.CenterScreen;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        commands.Padding = new Padding(7, 4, 7, 2);
        commands.Controls.Add(ActionButton("打开工程…", OpenProject));
        commands.Controls.Add(ActionButton("保存工程…", SaveProject));
        commands.Controls.Add(ActionButton("打开北美示例", OpenSample));
        commands.Controls.Add(ActionButton("图层图例", ShowLegend));
        export.Click += async (_, _) => await ExportMap();
        commands.Controls.Add(export);
        grid.Controls.Add(commands, 0, 0);
        grid.SetColumnSpan(commands, 2);
        AddSettingsTab("图层与尺寸", left);
        AddSettingsTab("地形生成", terrainPanel);
        grid.Controls.Add(settingsTabs, 0, 1);
        var fields = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var role in Enum.GetValues<Layer>())
        {
            int row = fields.RowCount++;
            fields.Controls.Add(LabelFor(Palette.Title(role)), 0, row);
            var input = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, Anchor = AnchorStyles.Left | AnchorStyles.Right };
            paths[role] = input;
            fields.Controls.Add(input, 1, row);
            fields.Controls.Add(ActionButton("选取", () => SelectLayer(role)), 2, row);
            fields.Controls.Add(ActionButton("×", () => { project = project.WithPath(role, null); LayersChanged(); }), 3, row);
        }
        AddLeft(Heading("输入图层"));
        AddLeft(fields);
        AddLeft(landOnly);
        AddLeft(Heading("地图大小"));
        AddLeft(lockAspect);
        var sizes = Flow();
        columns.AccessibleName = "基准列数";
        rows.AccessibleName = "基准行数";
        sizes.Controls.AddRange([LabelFor("基准列数"), columns, LabelFor("行数"), rows, automaticRows]);
        AddLeft(sizes);
        var scale = Flow();
        scalePercent.AccessibleName = "地图比例尺百分比";
        scalePercent.Increment = 5;
        scale.Controls.AddRange([LabelFor("比例尺"), ActionButton("缩小", () => AdjustScale(-5)),
            scalePercent, LabelFor("%"), ActionButton("放大", () => AdjustScale(5))]);
        AddLeft(scale);
        AddLeft(dimensions);
        AddTerrainControls();
        AddLeft(Heading("灰度高度 PNG"));
        var levels = Flow();
        levels.Controls.AddRange([LabelFor("黑色（米）"), low, LabelFor("白色（米）"), high]);
        AddLeft(levels);
        AddLeft(Heading("地图范围"));
        AddLeft(LabelFor("在“选择地图范围”页拖出矩形。"));
        AddLeft(ActionButton("恢复整幅地图", () => { SelectArea(new()); canvas.SetArea(project.Area); }));
        var sourceTab = new TabPage("选择地图范围");
        sourceTab.Controls.Add(canvas);
        previewTab.Controls.Add(result);
        previewTab.Controls.Add(terrainCounts);
        previewTab.Controls.Add(previewHint);
        previewHint.BringToFront();
        tabs.TabPages.AddRange([previewTab, sourceTab]);
        grid.Controls.Add(tabs, 1, 1);
        var bar = new StatusStrip();
        bar.Items.Add(status);
        grid.Controls.Add(bar, 0, 2);
        grid.SetColumnSpan(bar, 2);
        Controls.Add(grid);
        canvas.AreaChanged = SelectArea;
        lockAspect.CheckedChanged += (_, _) => ChangeAspectLock();
        landOnly.CheckedChanged += UpdateNumbers;
        columns.ValueChanged += UpdateNumbers;
        rows.ValueChanged += UpdateNumbers;
        scalePercent.ValueChanged += UpdateNumbers;
        low.ValueChanged += UpdateNumbers;
        high.ValueChanged += UpdateNumbers;
        SyncInputs();
        if (projectPath != null) Shown += (_, _) => LoadRecipe(projectPath);
    }

    void AddSettingsTab(string title, TableLayoutPanel content)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(content);
        var tab = new TabPage(title);
        tab.Controls.Add(scroll);
        settingsTabs.TabPages.Add(tab);
    }

    void AddLeft(Control control) => AddRow(left, control);
    static void AddRow(TableLayoutPanel panel, Control control)
    {
        int row = panel.RowCount++;
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(control, 0, row);
    }
    static NumericUpDown Number(int min, int max, int initial) => new() { Minimum = min, Maximum = max, Value = initial, Width = 67 };
    static Label LabelFor(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 5, 3, 5) };
    static Label Heading(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold),
        Margin = new Padding(3, 12, 3, 6)
    };
    static FlowLayoutPanel Flow() => new() { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
    static Button ActionButton(string text, Action action)
    {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        b.Click += (_, _) => action();
        return b;
    }
    void SelectArea(MapArea next)
    {
        if (next == project.Area) return;
        project = project with { Area = next };
        RequestPreview();
    }

    void AdjustScale(int delta) =>
        scalePercent.Value = Math.Clamp(scalePercent.Value + delta, scalePercent.Minimum, scalePercent.Maximum);

    void ChangeAspectLock()
    {
        if (loading) return;
        if (!lockAspect.Checked && frame != null)
        {
            loading = true;
            try { rows.Value = MapGenerator.SuggestedRows(project.Columns, frame.Crop(project.Area).Aspect); }
            finally { loading = false; }
        }
        UpdateNumbers(null, EventArgs.Empty);
    }

    void UpdateNumbers(object? sender, EventArgs e)
    {
        if (loading) return;
        project = project with
        {
            Columns = (int)columns.Value,
            Rows = lockAspect.Checked ? null : (int)rows.Value,
            ScalePercent = (int)scalePercent.Value,
            LandProvincesOnly = landOnly.Checked,
            Terrain = ReadTerrainInputs(),
            PngMinMetres = (double)low.Value,
            PngMaxMetres = (double)high.Value
        };
        UpdateTerrainLabels();
        bool elevationSourceChanged = (sender == low || sender == high) && project.Water == null && project.Elevation != null;
        RequestPreview(reloadSource: elevationSourceChanged);
    }
    void UpdateDimensions()
    {
        rows.Visible = !lockAspect.Checked;
        automaticRows.Visible = lockAspect.Checked;
        automaticRows.Text = frame == null ? "自动" : MapGenerator.SuggestedRows(project.Columns, frame.Crop(project.Area).Aspect).ToString();
        if (frame == null) { dimensions.Text = ""; return; }
        var size = MapGenerator.GridSize(project, frame.Crop(project.Area).Aspect);
        dimensions.Text = $"输出尺寸  {size.Columns} × {size.Rows} 格";
    }
    void SyncInputs()
    {
        loading = true;
        try
        {
            columns.Value = project.Columns;
            landOnly.Checked = project.LandProvincesOnly;
            lockAspect.Checked = !project.Rows.HasValue;
            rows.Value = project.Rows ?? 1;
            scalePercent.Value = project.ScalePercent;
            low.Value = (decimal)project.PngMinMetres;
            high.Value = (decimal)project.PngMaxMetres;
            SyncTerrainInputs(project.Terrain);
            foreach (var (role, field) in paths)
            {
                var path = project.PathFor(role);
                field.Text = path == null ? "" : Path.GetFileName(path);
                hints.SetToolTip(field, path);
            }
        }
        finally { loading = false; }
        UpdateDimensions();
    }
    void LayersChanged()
    {
        SyncInputs();
        tabs.SelectedTab = previewTab;
        RequestPreview(reloadSource: true, immediate: true);
    }
    void SelectLayer(Layer role)
    {
        using var dlg = new OpenFileDialog { Title = "选取" + Palette.Title(role), Filter = "地理栅格或 PNG|*.png;*.tif;*.tiff|所有文件|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        project = project.WithPath(role, dlg.FileName);
        LayersChanged();
    }
    void LoadRecipe(string path)
    {
        try
        {
            var next = MapProject.Load(path);
            next.Area.Validate();
            next.Terrain.Validate();
            if (next.Columns < 1 || next.Rows is < 1 || next.ScalePercent is < 1 or > 50000 || !double.IsFinite(next.PngMinMetres)
                || !double.IsFinite(next.PngMaxMetres) || next.PngMinMetres < (double)low.Minimum || next.PngMinMetres > (double)low.Maximum
                || next.PngMaxMetres < (double)high.Minimum || next.PngMaxMetres > (double)high.Maximum)
                throw new InvalidDataException("工程中的尺寸或灰度高程范围超出窗口可用范围。");
            project = next;
            LayersChanged();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法打开工程"); }
    }
    void OpenProject()
    {
        using var dlg = new OpenFileDialog { Filter = "图层工程 (*.json)|*.json" };
        if (dlg.ShowDialog(this) == DialogResult.OK) LoadRecipe(dlg.FileName);
    }
    void OpenSample()
    {
        string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "NorthAmerica", "north-america.json"));
        if (File.Exists(path)) LoadRecipe(path);
        else OpenProject();
    }
    void SaveProject()
    {
        using var dlg = new SaveFileDialog { Filter = "图层工程 (*.json)|*.json", FileName = "map-project.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { project.Save(dlg.FileName); status.Text = "已保存工程  " + dlg.FileName; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法保存工程"); }
    }
    void ShowLegend() => MessageBox.Show(this,
        "海陆 / 水文　灰度值 0 陆地、1 海、2 湖、3 河。彩色图可用白色陆地、#0077CC 海、#64C8FF 湖、#00FFFF 河。\n\n" +
        "陆地地质　灰度值 0 土地、1 草地、2 沙漠、3 雪地、4 第五类地质。\n\n" +
        "地物　灰度值可直接填游戏类型，例如 21 树林、25 仙人掌、31 丘陵、33 山峰、46 河流、52 沙丘。白色或灰度 0 表示留空。\n\n" +
        "集团军省份　每个 RGB 纯色代表一个省，黑色为无省份；同色的岛屿共用一个省份。\n\n" +
        "辅助高程　单波段 GeoTIFF 数值以米计。灰度 PNG 按窗口黑白两端的高程换算。\n\n" +
        "辅助土地覆盖　支持 ESA WorldCover 类别值或标准调色板，例如 10 林地、30 草地、60 裸地、70 冰雪、80 水体。分类图关闭抗锯齿。",
        "输入图例", MessageBoxButtons.OK, MessageBoxIcon.Information);
    protected override void Dispose(bool disposing)
    {
        if (disposing) { pendingPreview?.Cancel(); hints.Dispose(); result.Image?.Dispose(); }
        base.Dispose(disposing);
    }
}
