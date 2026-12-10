using System.Text.RegularExpressions;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

internal sealed class SaveExportDialog : Form
{
    readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    readonly NumericUpDown _scenario = Number(1, 1);
    readonly NumericUpDown _country = Number(0, 0);
    readonly NumericUpDown _round = Number(1, 1);
    readonly NumericUpDown _code = Number(int.MinValue, 0);
    readonly Label _templateInfo = new() { AutoSize = true, MaximumSize = new Size(460, 0) };
    readonly Label _fileName = new() { AutoSize = true };
    readonly Button _clearTemplate = new() { Text = "清除模板", AutoSize = true, Enabled = false };
    BattleSave _template;

    public BattleSave Envelope { get; private set; }

    public SaveExportDialog(string sourcePath, BtlFrontDocument document)
    {
        Text = "战局存档设置";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _mode.Items.AddRange(["战役", "集团军", "征服"]);
        var match = Regex.Match(Path.GetFileNameWithoutExtension(sourcePath) ?? "",
            @"^(stage|conquest|corps)(\d+)(?:-\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        _mode.SelectedIndex = match.Groups[1].Value.ToLowerInvariant() switch
        {
            "stage" => 0,
            "conquest" => 1,
            "corps" => 2,
            _ => new StrategicMap(document).Enabled ? 1 : 0
        };
        if (int.TryParse(match.Groups[2].Value, out int id) && id > 0) _scenario.Value = id;
        var player = FrontNav.FactionList(document)?.V.OfType<BtlTable>()
            .Select(faction => FrontNav.ChildStruct(faction, 0))
            .FirstOrDefault(info => FrontNav.MemberExists(info, 5) && FrontNav.MemberU16(info, 5) == 0);
        _country.Value = FrontNav.MemberU16(player, 1);

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, Padding = new Padding(14), MinimumSize = new Size(500, 0)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var choose = new Button { Text = "选用存档模板…", AutoSize = true };
        choose.Click += (_, _) => ChooseTemplate();
        _clearTemplate.Click += (_, _) => SetTemplate(null, null);
        var templates = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        templates.Controls.Add(choose);
        templates.Controls.Add(_clearTemplate);
        AddWide(templates, 0);
        AddWide(_templateInfo, 1);

        AddField("模式", _mode, 2);
        AddField("关卡／剧本 ID", _scenario, 3);
        AddField("玩家国家 ID", _country, 4);
        AddField("回合", _round, 5);
        AddField("续玩存档码", _code, 6);
        AddWide(_fileName, 7);
        AddWide(new Label
        {
            Text = "在游戏中续玩需要与司令部进度匹配的存档码。选用目标槽的存档模板可沿用该码。",
            AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(3, 8, 3, 8)
        }, 8);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var export = new Button { Text = "导出", AutoSize = true };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        export.Click += (_, _) =>
        {
            Envelope = _template ?? BattleSave.Create(SelectedMode, (int)_scenario.Value, (int)_country.Value,
                (int)_round.Value, (int)_code.Value, DateTime.Now);
            DialogResult = DialogResult.OK;
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(export);
        AddWide(buttons, 9);
        AcceptButton = export;
        CancelButton = cancel;
        Controls.Add(table);

        _mode.SelectedIndexChanged += (_, _) => UpdateFileName();
        _scenario.ValueChanged += (_, _) => UpdateFileName();
        SetTemplate(null, null);

        void AddWide(Control control, int row)
        {
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
        }

        void AddField(string label, Control control, int row)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            table.Controls.Add(control, 1, row);
        }
    }

    BattleSaveMode SelectedMode => _mode.SelectedIndex switch
    {
        1 => BattleSaveMode.ArmyGroup,
        2 => BattleSaveMode.Conquest,
        _ => BattleSaveMode.Campaign
    };

    void ChooseTemplate()
    {
        using var picker = new OpenFileDialog { Title = "选择目标槽的存档模板", Filter = "战局存档 (*.sav)|*.sav" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var save = BattleSave.Read(File.ReadAllBytes(picker.FileName), out _);
            SetTemplate(save.AsTemplate(), picker.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(this, ex.Message, "无法读取存档模板", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void SetTemplate(BattleSave template, string path)
    {
        _template = template;
        _clearTemplate.Enabled = template != null;
        foreach (var input in new Control[] { _mode, _scenario, _country, _round, _code })
            input.Enabled = template == null;
        _templateInfo.Text = template == null
            ? "手动填写存档头，或直接选用已有存档的头。"
            : $"{Path.GetFileName(path)} · ID {template.ScenarioId} · 国家 {template.PlayerCountryId} · 第 {template.Round} 回合\n模板只提供存档头。";
        UpdateFileName();
    }

    void UpdateFileName()
    {
        int id = _template?.ScenarioId ?? (int)_scenario.Value;
        string name = (_template?.Mode ?? SelectedMode) switch
        {
            BattleSaveMode.ArmyGroup => $"conquest{id}.sav",
            BattleSaveMode.Conquest => "corps.sav",
            _ => "campaign.sav"
        };
        _fileName.Text = $"游戏读取的文件名  {name}";
    }

    static NumericUpDown Number(int minimum, int value) => new()
    {
        Minimum = minimum, Maximum = int.MaxValue, Value = value, Dock = DockStyle.Fill
    };
}
