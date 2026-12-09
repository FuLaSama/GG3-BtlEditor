using LayerMap.Core;

namespace LayerMap.Desktop;

internal sealed partial class ImportForm
{
    sealed record Choice<T>(T Value, string Title);
    static readonly string[] CoverNames = ["林地", "灌丛", "草地", "耕地", "建设用地", "裸地", "冰雪", "水体", "湿地", "红树林", "苔藓地衣"];
    static readonly Choice<CoverFeature>[] FeatureChoices = [
        new(CoverFeature.None, "无"), new(CoverFeature.Forest, "普通森林"), new(CoverFeature.TropicalForest, "热带森林"),
        new(CoverFeature.BorealForest, "寒带森林"), new(CoverFeature.SnowPalm, "雪地棕榈"), new(CoverFeature.Marsh, "沼泽"),
        new(CoverFeature.Cactus, "仙人掌"), new(CoverFeature.Dune, "沙丘"), new(CoverFeature.Hill, "丘陵"),
        new(CoverFeature.LowMountain, "矮山"), new(CoverFeature.HighMountain, "高山"), new(CoverFeature.River, "河流")];
    static readonly FeatureOrder[] Orders = [new(), FeatureOrder.ForestFirst, FeatureOrder.ForestOnHills];
    readonly DataGridView coverGrid = new()
    {
        Dock = DockStyle.Top, Height = 205, RowHeadersVisible = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, AllowUserToResizeRows = false, MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
        EditMode = DataGridViewEditMode.EditOnEnter, AccessibleName = "土地覆盖映射"
    };
    readonly CheckBox forestEnabled = new() { Text = "按成林覆盖率", AutoSize = true };
    readonly NumericUpDown forestPercent = Percent(1);
    readonly CheckBox snowEnabled = new() { Text = "启用雪线", AutoSize = true };
    readonly NumericUpDown snowLine = ElevationNumber();
    readonly NumericUpDown dunes = Number(0, 100, 0), cacti = Number(0, 100, 0);
    readonly NumericUpDown desertSeed = Number(int.MinValue, int.MaxValue, 0);
    readonly ComboBox orderPreset = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 192, AccessibleName = "地物优先级预设" };
    readonly ListBox priorityList = new() { Width = 160, IntegralHeight = false, AccessibleName = "地物优先级，从上到下" };
    readonly Button orderUp = new() { Text = "上移", AutoSize = true }, orderDown = new() { Text = "下移", AutoSize = true };
    bool syncingOrder;

    void AddCoverControls(TableLayoutPanel panel)
    {
        var forest = Flow();
        forestPercent.AccessibleName = "成林覆盖率";
        hints.SetToolTip(forestEnabled, "勾选后按所有映射为森林的有效覆盖样本合计判定，未勾选时采用票数最多的覆盖类别。");
        forest.Controls.AddRange([forestEnabled, forestPercent, LabelFor("%")]);
        AddRow(panel, forest);
        var snow = Flow();
        snowLine.AccessibleName = "雪线高度";
        hints.SetToolTip(snowEnabled, "陆格平均海拔达到雪线时自动采用雪地。手绘地质优先。");
        snow.Controls.AddRange([snowEnabled, snowLine, LabelFor("米")]);
        AddRow(panel, snow);
        AddNumberRow(panel, "沙丘出现率", dunes, "%", "仅在没有选中其他地物的沙漠格中生成。两种出现率合计最多 100%。");
        AddNumberRow(panel, "仙人掌出现率", cacti, "%", "与沙丘共用一组沙漠候选格，已经手绘留空的格子会保留。");
        desertSeed.Width = 108;
        AddNumberRow(panel, "沙漠随机种子", desertSeed, "", "相同网格、种子和出现率生成相同分布。");
        foreach (var f in new[] { forestPercent, snowLine, dunes, cacti, desertSeed }) f.ValueChanged += UpdateNumbers;
        forestEnabled.CheckedChanged += UpdateNumbers;
        snowEnabled.CheckedChanged += UpdateNumbers;

        AddRow(panel, Heading("土地覆盖映射"));
        coverGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "覆盖类别", ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable, FillWeight = 107 });
        Choice<int>[] grounds = [new(0, "土地"), new(1, "草地"), new(2, "沙漠"), new(3, "雪地"), new(4, "第五类")];
        coverGrid.Columns.Add(Choices("地质", grounds, 79));
        coverGrid.Columns.Add(Choices("地物", FeatureChoices, 124));
        coverGrid.RowTemplate.Height = Font.Height + 8;
        for (int i = 0; i < Palette.CoverCodes.Count; i++)
        {
            int code = Palette.CoverCodes[i];
            int row = coverGrid.Rows.Add($"{code} {CoverNames[i]}");
            coverGrid.Rows[row].Tag = code;
        }
        coverGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (coverGrid.IsCurrentCellDirty) coverGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        coverGrid.CellValueChanged += ChangeCoverRule;
        AddRow(panel, coverGrid);

        AddRow(panel, Heading("地物优先级（上方优先）"));
        orderPreset.Items.AddRange(["山地优先", "植被优先", "丘陵让给植被", "自定义顺序"]);
        AddRow(panel, orderPreset);
        var orderRow = Flow();
        priorityList.Height = priorityList.ItemHeight * 5 + 8;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        buttons.Controls.AddRange([orderUp, orderDown]);
        orderRow.Controls.AddRange([priorityList, buttons]);
        AddRow(panel, orderRow);
        orderPreset.SelectedIndexChanged += (_, _) =>
        {
            if (loading || syncingOrder) return;
            int i = orderPreset.SelectedIndex;
            if (i >= 0 && i < Orders.Length) ApplyOrder(Orders[i], 0);
            else priorityList.Focus();
        };
        priorityList.SelectedIndexChanged += (_, _) =>
        {
            int i = priorityList.SelectedIndex;
            orderUp.Enabled = i > 0;
            orderDown.Enabled = i >= 0 && i < priorityList.Items.Count - 1;
        };
        orderUp.Click += (_, _) => MovePriority(-1);
        orderDown.Click += (_, _) => MovePriority(1);
    }

    static DataGridViewComboBoxColumn Choices<T>(string title, Choice<T>[] options, float weight) => new()
    {
        HeaderText = title, ToolTipText = "点击单元格选择" + title, DataSource = options,
        ValueMember = "Value", DisplayMember = "Title", ValueType = typeof(T),
        SortMode = DataGridViewColumnSortMode.NotSortable, FillWeight = weight, FlatStyle = FlatStyle.Flat,
        DropDownWidth = 150, DisplayStyleForCurrentCellOnly = true
    };

    void ChangeCoverRule(object? sender, DataGridViewCellEventArgs e)
    {
        if (loading || e.RowIndex < 0 || e.ColumnIndex < 1) return;
        var row = coverGrid.Rows[e.RowIndex];
        if (row.Cells[1].Value is not int ground || row.Cells[2].Value is not CoverFeature feature) return;
        var terrain = project.Terrain;
        int code = (int)row.Tag!;
        var rule = new CoverRule(ground, feature);
        if (terrain.Mapping.For(code) == rule) return;
        var mapping = terrain.Mapping.WithRule(code, rule);
        project = project with { Terrain = terrain with { Mapping = mapping } };
        RequestPreview();
    }

    void SyncCoverInputs(TerrainSettings terrain)
    {
        coverGrid.CancelEdit();
        forestEnabled.Checked = terrain.ForestPercent.HasValue;
        forestPercent.Value = terrain.ForestPercent ?? 50;
        snowEnabled.Checked = terrain.SnowLineMetres.HasValue;
        snowLine.Value = terrain.SnowLineMetres ?? 3000;
        dunes.Value = terrain.DunePercent;
        cacti.Value = terrain.CactusPercent;
        desertSeed.Value = terrain.DesertSeed;
        foreach (DataGridViewRow row in coverGrid.Rows)
        {
            var rule = terrain.Mapping.For((int)row.Tag!);
            row.Cells[1].Value = rule.Ground;
            row.Cells[2].Value = rule.Feature;
        }
        ShowPriority(terrain.Priority, 0);
    }

    void MovePriority(int delta)
    {
        var order = project.Terrain.Priority.InOrder();
        int i = priorityList.SelectedIndex, j = i + delta;
        if (i < 0 || j < 0 || j >= order.Length) return;
        (order[i], order[j]) = (order[j], order[i]);
        ApplyOrder(new(order[0], order[1], order[2], order[3], order[4]), j);
    }

    void ApplyOrder(FeatureOrder order, int selection)
    {
        ShowPriority(order, selection);
        if (order == project.Terrain.Priority) return;
        project = project with { Terrain = project.Terrain with { Priority = order } };
        RequestPreview();
    }

    void ShowPriority(FeatureOrder order, int selection)
    {
        syncingOrder = true;
        try
        {
            int preset = Array.IndexOf(Orders, order);
            orderPreset.SelectedIndex = preset >= 0 ? preset : Orders.Length;
            priorityList.Items.Clear();
            foreach (var source in order.InOrder())
                priorityList.Items.Add(source switch
                {
                    FeatureSource.River => "河流", FeatureSource.Painted => "手绘地物与留空",
                    FeatureSource.Mountains => "自动矮山、高山", FeatureSource.Hills => "自动丘陵",
                    FeatureSource.LandCover => "覆盖图地物", _ => throw new ArgumentOutOfRangeException()
                });
            priorityList.SelectedIndex = selection;
        }
        finally { syncingOrder = false; }
    }
}
