using LayerMap.Core;

namespace LayerMap.Desktop;

internal sealed partial class ImportForm
{
    readonly NumericUpDown riverStrength = Number(0, 100, 0);
    readonly NumericUpDown waterPercent = Percent(1), riverPercent = Percent(2);
    readonly NumericUpDown seaLevel = ElevationNumber();
    readonly Label riverCoverage = LabelFor("");
    readonly ComboBox reliefMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    readonly TableLayoutPanel thresholds = new() { AutoSize = true, ColumnCount = 3, RowCount = 2 };
    readonly NumericUpDown hill = Number(1, TerrainSettings.MaxThresholdMetres, 1);
    readonly NumericUpDown lowMountain = Number(1, TerrainSettings.MaxThresholdMetres, 1);
    readonly NumericUpDown highMountain = Number(1, TerrainSettings.MaxThresholdMetres, 1);
    readonly FlowLayoutPanel contrastRow = Flow();
    readonly NumericUpDown contrast = Number(0, 5, 0);
    readonly TableLayoutPanel elevationBands = new() { AutoSize = true, ColumnCount = 3, RowCount = 4 };
    readonly NumericUpDown[] bandElevations = [ElevationNumber(), ElevationNumber(), ElevationNumber()];
    readonly NumericUpDown[] bandRanges = [RangeNumber(), RangeNumber(), RangeNumber()];
    readonly Label terrainCounts = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4), Visible = false };

    void AddTerrainControls()
    {
        AddRow(terrainPanel, ActionButton("恢复地形默认值", ResetTerrain));
        var water = TerrainSection("水系", true);
        AddPercentSlider(water, "海湖成格", waterPercent, "海和湖合计超过有效水文像素的这个比例时生成水面。100% 只保留全水格。");
        AddPercentSlider(water, "河流入格", riverPercent, "任一河道来源达到这个占格比例时识别为河流。1.67% 沿用精确的 1/60，0% 至少需要一个河道像素。");
        AddNumberRow(water, "高程判水海平面", seaLevel, "米", "仅在该格缺少有效水文与土地覆盖分类时，平均海拔低于此值会成为水面。");
        var waterRow = Flow();
        riverStrength.AccessibleName = "宽河转水面强度";
        hints.SetToolTip(riverStrength, "数值越大，河道占格越少也能转成水面。0 保留所有河流贴图。");
        waterRow.Controls.AddRange([LabelFor("宽河转水面"), riverStrength, riverCoverage]);
        AddRow(water, waterRow);
        var mountains = TerrainSection("山地", true);
        var modeRow = Flow();
        reliefMode.AccessibleName = "山地判定";
        reliefMode.Items.AddRange(["局部起伏与山脊谷地", "旧版海拔与最大高差"]);
        modeRow.Controls.AddRange([LabelFor("山地判定"), reliefMode]);
        AddRow(mountains, modeRow);
        var levels = new[] { ("丘陵", hill), ("矮山", lowMountain), ("高山", highMountain) };
        for (int i = 0; i < levels.Length; i++)
        {
            var (name, field) = levels[i];
            field.AccessibleName = name + "起伏门槛（米）";
            field.Increment = 10;
            hints.SetToolTip(field, "调低门槛会增加达到这一级的地块。起伏取格内陆地高程中间 80% 的高低差，再按邻格修正。");
            thresholds.Controls.Add(LabelFor(name + "（米）"), i, 0);
            thresholds.Controls.Add(field, i, 1);
        }
        AddRow(mountains, thresholds);
        elevationBands.Controls.Add(LabelFor("档位"), 0, 0);
        elevationBands.Controls.Add(LabelFor("海拔（米）"), 1, 0);
        elevationBands.Controls.Add(LabelFor("高差（米）"), 2, 0);
        for (int i = 0; i < levels.Length; i++)
        {
            string name = levels[i].Item1;
            elevationBands.Controls.Add(LabelFor(name), 0, i + 1);
            elevationBands.Controls.Add(bandElevations[i], 1, i + 1);
            elevationBands.Controls.Add(bandRanges[i], 2, i + 1);
            bandElevations[i].AccessibleName = name + "平均海拔门槛";
            bandRanges[i].AccessibleName = name + "最大高差门槛";
            bandElevations[i].ValueChanged += UpdateNumbers;
            bandRanges[i].ValueChanged += UpdateNumbers;
        }
        AddRow(mountains, elevationBands);
        contrast.AccessibleName = "山脊与谷地对比";
        contrast.DecimalPlaces = 1;
        contrast.Increment = .1m;
        hints.SetToolTip(contrast, "0 只看本格起伏。倍数越大，高于周围的山脊越突出，低于周围的谷地越容易留平。");
        contrastRow.Controls.AddRange([LabelFor("山脊与谷地对比"), contrast, LabelFor("倍")]);
        AddRow(mountains, contrastRow);
        AddCoverControls(TerrainSection("地质与植被", false));
        reliefMode.SelectedIndexChanged += UpdateNumbers;
        foreach (var field in new[] { riverStrength, waterPercent, riverPercent, seaLevel, hill, lowMountain, highMountain, contrast })
            field.ValueChanged += UpdateNumbers;
    }

    static NumericUpDown ElevationNumber() => Number(TerrainSettings.MinElevation, TerrainSettings.MaxElevation, 0);
    static NumericUpDown RangeNumber() => Number(0, TerrainSettings.MaxThresholdMetres, 0);
    static NumericUpDown Percent(int decimals)
    {
        var field = Number(0, 100, 0);
        field.DecimalPlaces = decimals;
        field.Increment = decimals == 2 ? .1m : 1m;
        field.Width = 76;
        return field;
    }

    TableLayoutPanel TerrainSection(string title, bool expanded)
    {
        var panel = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ColumnCount = 1, Visible = expanded };
        var header = new Button { AutoSize = true, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font(Font, FontStyle.Bold), AccessibleName = title };
        void Display() => header.Text = (expanded ? "▾  " : "▸  ") + title;
        header.Click += (_, _) => { expanded = !expanded; panel.Visible = expanded; Display(); };
        Display();
        AddRow(terrainPanel, header);
        AddRow(terrainPanel, panel);
        return panel;
    }

    void AddNumberRow(TableLayoutPanel panel, string title, NumericUpDown field, string unit, string hint)
    {
        var row = Flow();
        field.AccessibleName = title;
        hints.SetToolTip(field, hint);
        row.Controls.AddRange([LabelFor(title), field, LabelFor(unit)]);
        AddRow(panel, row);
    }

    void AddPercentSlider(TableLayoutPanel panel, string title, NumericUpDown field, string hint)
    {
        var row = Flow();
        field.AccessibleName = title + "占比";
        int scale = field.DecimalPlaces == 2 ? 100 : 10;
        var slider = new TrackBar { Width = 95, AutoSize = false, Height = 25, Maximum = 100 * scale,
            LargeChange = 5 * scale, TickStyle = TickStyle.None, AccessibleName = title + "滑块" };
        slider.Scroll += (_, _) => field.Value = (decimal)slider.Value / scale;
        field.ValueChanged += (_, _) => slider.Value = (int)Math.Round(field.Value * scale);
        hints.SetToolTip(field, hint);
        hints.SetToolTip(slider, hint);
        row.Controls.AddRange([LabelFor(title), field, LabelFor("%"), slider]);
        AddRow(panel, row);
    }

    void ResetTerrain()
    {
        project = project with { Terrain = new TerrainSettings() };
        loading = true;
        try { SyncTerrainInputs(project.Terrain); }
        finally { loading = false; }
        RequestPreview();
    }

    ElevationBand ReadBand(int i) => new((int)bandElevations[i].Value, (int)bandRanges[i].Value);

    TerrainSettings ReadTerrainInputs() => project.Terrain with
    {
        RiverWaterStrength = (int)riverStrength.Value,
        WaterPercent = waterPercent.Value, RiverPercent = riverPercent.Value, SeaLevelMetres = (int)seaLevel.Value,
        UseLocalRelief = reliefMode.SelectedIndex == 0,
        HillMetres = (int)hill.Value,
        LowMountainMetres = (int)lowMountain.Value,
        HighMountainMetres = (int)highMountain.Value,
        RidgeValleyContrast = contrast.Value,
        ElevationHill = ReadBand(0), ElevationLowMountain = ReadBand(1), ElevationHighMountain = ReadBand(2),
        ForestPercent = forestEnabled.Checked ? forestPercent.Value : null,
        SnowLineMetres = snowEnabled.Checked ? (int)snowLine.Value : null,
        DunePercent = (int)dunes.Value, CactusPercent = (int)cacti.Value, DesertSeed = (int)desertSeed.Value
    };

    void SyncTerrainInputs(TerrainSettings terrain)
    {
        riverStrength.Value = terrain.RiverWaterStrength;
        waterPercent.Value = terrain.WaterPercent;
        riverPercent.Value = terrain.RiverPercent;
        seaLevel.Value = terrain.SeaLevelMetres;
        reliefMode.SelectedIndex = terrain.UseLocalRelief ? 0 : 1;
        hill.Value = terrain.HillMetres;
        lowMountain.Value = terrain.LowMountainMetres;
        highMountain.Value = terrain.HighMountainMetres;
        contrast.Value = terrain.RidgeValleyContrast;
        var bands = new[] { terrain.ElevationHill, terrain.ElevationLowMountain, terrain.ElevationHighMountain };
        for (int i = 0; i < bands.Length; i++)
        {
            bandElevations[i].Value = bands[i].Elevation;
            bandRanges[i].Value = bands[i].Relief;
        }
        SyncCoverInputs(terrain);
        UpdateTerrainLabels();
    }

    void UpdateTerrainLabels()
    {
        bool local = reliefMode.SelectedIndex == 0;
        thresholds.Visible = thresholds.Enabled = contrastRow.Visible = contrastRow.Enabled = local;
        elevationBands.Visible = !local;
        forestPercent.Enabled = forestEnabled.Checked;
        snowLine.Enabled = snowEnabled.Checked;
        riverCoverage.Text = riverStrength.Value switch
        {
            0 => "关闭",
            100 => "全部河流格转水面",
            _ => $"河道占格 ≥ {100 - riverStrength.Value}%"
        };
    }
}
