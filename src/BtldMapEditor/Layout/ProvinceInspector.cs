using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

internal sealed partial class ProvinceInspector : UserControl
{
    sealed record Choice(int Id, string Label) { public override string ToString() => Label; }
    sealed record DragMember(ProvinceInspector Panel, BtlFrontDocument Document, int Anchor, int Uid);
    readonly ScriptHost _host;
    readonly Action _committed;
    readonly Action<Exception> _error;
    readonly Action<string, ScriptArgs> _nativeCommand;
    readonly Label _summary = new() { AutoSize = true, Name = "province_summary", Text = "请在地图上选择省份" };
    readonly TableLayoutPanel _fields = Stack();
    readonly GroupBox _garrison = new() { Text = "开局驻军", AutoSize = true, Dock = DockStyle.Top };
    readonly ComboBox _owner = Picker("province_owner");
    readonly CheckBox _active = new() { Name = "province_active", AutoSize = true, Text = "参与战略邻接" };
    readonly NumericUpDown _spy = Number("province_spy", byte.MaxValue);
    readonly NumericUpDown _misdirection = Number("province_misdirection", byte.MaxValue);
    readonly ListBox _members = new() { Name = "province_garrison", Dock = DockStyle.Top, Height = 108, AllowDrop = true, IntegralHeight = false };
    readonly ComboBox _available = Picker("garrison_roster");
    readonly Button _add, _up, _down, _brush;
    BtlFrontDocument _document;
    int _anchor = -1;
    long _revision = -1;
    byte _shownSpy, _shownMisdirection;
    bool _loading, _readingNumbers;
    Point _dragStart;
    int _dragIndex = -1;

    public ProvinceInspector(ScriptHost host, Action committed, Action<Exception> error, Action<string, ScriptArgs> nativeCommand)
    {
        _host = host; _committed = committed; _error = error; _nativeCommand = nativeCommand;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Dock = DockStyle.Top;
        var root = Stack();
        var info = new GroupBox { Text = "当前省份", AutoSize = true, Dock = DockStyle.Top };
        var contents = Stack();
        contents.Controls.Add(_summary);
        _brush = Button("开启省份笔刷", () => _nativeCommand?.Invoke("toggle_selected_province_brush", new() { CellIndex = _anchor }));
        _brush.Name = "province_brush_toggle";
        _fields.Controls.Add(_brush);
        AddField(_fields, "所属集团军", _owner);
        _fields.Controls.Add(_active);
        AddField(_fields, "间谍封锁剩余回合", _spy);
        AddField(_fields, "情报误导剩余回合", _misdirection);
        contents.Controls.Add(_fields); info.Controls.Add(contents); root.Controls.Add(info);
        var roster = Stack();
        roster.Controls.Add(_members);
        var moves = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        _up = Button("上移", () => MoveMember(_members.SelectedIndex, _members.SelectedIndex - 1));
        _down = Button("下移", () => MoveMember(_members.SelectedIndex, _members.SelectedIndex + 1));
        moves.Controls.AddRange([_up, _down, Button("新建并驻扎…", CreateMember)]);
        roster.Controls.Add(moves);
        AddField(roster, "本关未驻扎部队", _available);
        _add = Button("编入驻军", () =>
        {
            if (_available.SelectedItem is Choice unit) ApplyOrder(CurrentOrder().Append(unit.Id), unit.Id);
        });
        roster.Controls.Add(_add); _garrison.Controls.Add(roster); root.Controls.Add(_garrison);
        BuildBuildingControls();
        root.Controls.Add(_buildings);
        Controls.Add(root);
        _fields.Visible = _garrison.Visible = _buildings.Visible = false;
        _owner.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && _owner.SelectedItem is Choice choice)
                Edit(map => map.EditProvince(_anchor, owner: checked((ushort)choice.Id)));
        };
        _active.CheckedChanged += (_, _) => Edit(map => map.EditProvince(_anchor, active: _active.Checked));
        _spy.ValueChanged += (_, _) => FinishNumberInput();
        _misdirection.ValueChanged += (_, _) => FinishNumberInput();
        _members.SelectedIndexChanged += (_, _) => UpdateButtons();
        _available.SelectedIndexChanged += (_, _) => UpdateButtons();
        _members.MouseDown += (_, e) => { _dragStart = e.Location; _dragIndex = e.Button == MouseButtons.Left ? _members.IndexFromPoint(e.Location) : -1; };
        _members.MouseUp += (_, _) => _dragIndex = -1;
        _members.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _dragIndex < 0 || _dragIndex >= _members.Items.Count) return;
            var threshold = SystemInformation.DragSize;
            if (Math.Abs(e.X - _dragStart.X) < threshold.Width / 2 && Math.Abs(e.Y - _dragStart.Y) < threshold.Height / 2) return;
            var item = (Choice)_members.Items[_dragIndex];
            _dragIndex = -1;
            _members.DoDragDrop(new DragMember(this, _document, _anchor, item.Id), DragDropEffects.Move);
        };
        void DragEffect(object sender, DragEventArgs e) => e.Effect = ReadDrag(e) != null ? DragDropEffects.Move : DragDropEffects.None;
        _members.DragEnter += DragEffect;
        _members.DragOver += DragEffect;
        _members.DragDrop += (_, e) =>
        {
            if (ReadDrag(e) is not { } drag) return;
            int target = _members.IndexFromPoint(_members.PointToClient(new Point(e.X, e.Y)));
            MoveMember(Array.IndexOf(CurrentOrder(), drag.Uid), target < 0 ? _members.Items.Count - 1 : target);
        };
    }

    DragMember ReadDrag(DragEventArgs e) => e.Data?.GetData(typeof(DragMember)) is DragMember d
        && d.Panel == this && d.Document == _document && d.Anchor == _anchor ? d : null;

    internal void ShowBrush(bool active) => _brush.Text = active ? "结束省份笔刷" : "开启省份笔刷";

    static TableLayoutPanel Stack() => new() { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    static ComboBox Picker(string name) => new() { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, IntegralHeight = false, DropDownHeight = 260 };
    static NumericUpDown Number(string name, int maximum) => new() { Name = name, Minimum = 0, Maximum = maximum, Width = 80 };
    static Button Button(string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => click();
        return button;
    }
    static void AddField(TableLayoutPanel parent, string label, Control editor)
    {
        var line = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        editor.AccessibleName = label; line.Controls.Add(editor, 1, 0); parent.Controls.Add(line);
    }
    void UpdateButtons()
    {
        _up.Enabled = _members.SelectedIndex > 0;
        _down.Enabled = _members.SelectedIndex >= 0 && _members.SelectedIndex + 1 < _members.Items.Count;
        _add.Enabled = _available.SelectedIndex >= 0;
    }
    public void Inspect(BtlFrontDocument document, int? cell, string scenarioFile)
    {
        var map = new StrategicMap(document);
        bool enabled = map.Enabled;
        int anchor = enabled && cell >= 0 ? map.At(cell.Value) : -1;
        string unavailable = !enabled ? "本关未启用集团军省份" : cell == null ? "请在地图上选择省份" : "无归属";
        if (_document == document && _revision == document.Editing.Revision && _anchor == anchor &&
            (anchor >= 0 || _summary.Text == unavailable)) return;
        bool sameProvince = _document == document && _anchor == anchor;
        int? keep = sameProvince ? (_members.SelectedItem as Choice)?.Id : null;
        _loading = true;
        try
        {
            _document = document; _anchor = anchor; _revision = document.Editing.Revision;
            var province = anchor < 0 ? null : map.Province(anchor);
            _fields.Visible = _garrison.Visible = _buildings.Visible = province != null;
            _fields.Enabled = _garrison.Enabled = _buildings.Enabled = !document.HasUnresolvedData;
            if (province == null)
            {
                _summary.Text = anchor < 0 ? unavailable : $"省份 {anchor} 缺少省份记录";
                return;
            }
            int count = map.Territory.V.Count(value => Convert.ToInt32(value) == anchor);
            _summary.Text = $"省份 ID（中心格） {anchor}  ·  地块数 {count}";
            var factions = FrontNav.TableItems(FrontNav.FactionList(document)).Select(f => FrontNav.ChildStruct(f, 0))
                .Where(f => f?.V.Count >= 2).Select(f => (Slot:(int)FrontNav.MemberU16(f, 0), Country:(int)FrontNav.MemberU16(f, 1)))
                .Where(f => f.Slot != 0).DistinctBy(f => f.Slot).ToArray();
            int scenario = GameSettings.LegionScenario(scenarioFile, factions);
            int owner = (int)FrontNav.ScalarI64(province, 1);
            var choices = new List<Choice> { new(0, "0 · 无所属集团军") };
            choices.AddRange(factions.Select(f => new Choice(f.Slot, $"{f.Slot} · {GameSettings.GetLegionName(scenario, f.Country, f.Slot)}")));
            if (!choices.Any(c => c.Id == owner)) choices.Add(new(owner, $"{owner} · 本关缺少该势力"));
            _owner.Items.Clear(); _owner.Items.AddRange(choices.ToArray());
            _owner.SelectedIndex = choices.FindIndex(c => c.Id == owner);
            _active.Checked = FrontNav.ScalarI64(province, 2, 1) != 0;
            _spy.Value = _shownSpy = (byte)FrontNav.ScalarI64(province, 3);
            _misdirection.Value = _shownMisdirection = (byte)FrontNav.ScalarI64(province, 4);

            var units = FrontNav.TableItems(FrontNav.Agents(document)).Where(u => FrontNav.AgentU16N(u, 2).HasValue).ToLookup(u => (int)FrontNav.AgentU16(u, 2));
            var assigned = FrontNav.TableItems(FrontNav.ChildVec(FrontNav.Ai(document), 3)).SelectMany(
                g => FrontNav.ChildVec(g, 1)?.V.Select(Convert.ToInt32) ?? Enumerable.Empty<int>()).ToHashSet();
            string Describe(int id, BtlTable unit) => $"UID {id} · {GameSettings.GetUnitName(FrontNav.AgentU16(unit, 3))} · " +
                (FrontNav.DeployedCell(unit) is int pos ? $"格 {pos}" : "离图");
            _members.BeginUpdate(); _available.BeginUpdate();
            try
            {
                _members.Items.Clear(); _available.Items.Clear();
                foreach (int id in map.GarrisonMembers(anchor).Where(units.Contains))
                {
                    _members.Items.Add(new Choice(id, $"{_members.Items.Count + 1}.  {Describe(id, units[id].First())}"));
                    if (id == keep) _members.SelectedIndex = _members.Items.Count - 1;
                }
                if (_members.SelectedIndex < 0 && _members.Items.Count > 0) _members.SelectedIndex = 0;
                foreach (var group in units.Where(g => !assigned.Contains(g.Key) && g.Count() == 1))
                    _available.Items.Add(new Choice(group.Key, Describe(group.Key, group.First())));
                if (_available.Items.Count > 0) _available.SelectedIndex = 0;
            }
            finally { _members.EndUpdate(); _available.EndUpdate(); }
            UpdateButtons();
            LoadBuildings(map, sameProvince);
        }
        catch (FrontEditException ex)
        {
            _fields.Visible = _garrison.Visible = _buildings.Visible = false;
            _summary.Text = ex.Message;
        }
        finally { _loading = false; }
    }

    public void FinishNumberInput()
    {
        if (_loading || _readingNumbers || _anchor < 0 || _document != _host.Document || !_fields.Enabled) return;
        _readingNumbers = true;
        try
        {
            byte spy = (byte)_spy.Value, misdirection = (byte)_misdirection.Value;
            byte? changedSpy = spy != _shownSpy ? spy : null;
            byte? changedMisdirection = misdirection != _shownMisdirection ? misdirection : null;
            if (changedSpy.HasValue || changedMisdirection.HasValue)
                Edit(map => map.EditProvince(_anchor, spy: changedSpy, misdirection: changedMisdirection));
        }
        finally { _readingNumbers = false; }
    }

    bool Edit(Action<StrategicMap> change)
    {
        if (_loading || _document == null || _document != _host.Document || _document.HasUnresolvedData || _anchor < 0) return false;
        try { _document.Editing.Execute(() => change(new StrategicMap(_document))); }
        catch (Exception ex) { _revision = -1; _committed?.Invoke(); _error(ex); return false; }
        _committed?.Invoke();
        return true;
    }
    int[] CurrentOrder() => _members.Items.Cast<Choice>().Select(c => c.Id).ToArray();
    void SelectMember(int uid)
    {
        int i = Array.IndexOf(CurrentOrder(), uid);
        if (i >= 0) _members.SelectedIndex = i;
    }
    void ApplyOrder(IEnumerable<int> order, int selected)
    {
        if (Edit(map => map.DeployGarrison(_anchor, order))) SelectMember(selected);
    }
    void MoveMember(int from, int to)
    {
        var order = CurrentOrder().ToList();
        if ((uint)from >= order.Count || (uint)to >= order.Count || from == to) return;
        int uid = order[from]; order.RemoveAt(from); order.Insert(to, uid); ApplyOrder(order, uid);
    }
    void CreateMember()
    {
        using var dialog = new Form { Text = $"新建并驻扎 · 省份 {_anchor}", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Padding = new Padding(8) };
        var body = Stack(); body.MinimumSize = new Size(310, 0);
        var type = Number("new_unit_type", ushort.MaxValue); type.Value = 101;
        var unitName = new Label { AutoSize = true, Text = GameSettings.GetUnitName(101) };
        type.ValueChanged += (_, _) => unitName.Text = GameSettings.GetUnitName((int)type.Value);
        var faction = Picker("new_unit_faction");
        var slots = FrontNav.TableItems(FrontNav.FactionList(_document)).Select(f => (int)FrontNav.MemberU16(FrontNav.ChildStruct(f, 0), 0)).ToHashSet();
        var choices = _owner.Items.Cast<Choice>().Where(c => c.Id == 0 || slots.Contains(c.Id)).ToArray();
        faction.Items.AddRange(choices);
        faction.SelectedIndex = Math.Max(0, Array.IndexOf(choices, _owner.SelectedItem));
        var hp = Number("new_unit_hp", ushort.MaxValue); hp.Minimum = 1; hp.Value = 100;
        AddField(body, "兵种 ID", type); body.Controls.Add(unitName);
        AddField(body, "所属势力", faction); AddField(body, "初始及最大生命", hp);
        var ok = Button("新建并驻扎", () =>
        {
            if (AddNewMember((int)type.Value, ((Choice)faction.SelectedItem).Id, (int)hp.Value)) dialog.DialogResult = DialogResult.OK;
        });
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top }; actions.Controls.AddRange([ok, cancel]);
        body.Controls.Add(actions); dialog.Controls.Add(body); dialog.AcceptButton = ok; dialog.CancelButton = cancel; dialog.ShowDialog(this);
    }
    bool AddNewMember(int type, int faction, int hp)
    {
        int uid = -1;
        bool added = Edit(map =>
        {
            _host.Run("add_reserve_unit", new ScriptArgs { Input = new() {
                ["unit_type_id"] = type, ["faction_slot"] = faction, ["hp"] = hp, ["max_hp"] = hp } });
            var unit = (BtlTable)FrontNav.Agents(_document).V[^1];
            uid = FrontNav.AgentU16(unit, 2);
            map.DeployGarrison(_anchor, CurrentOrder().Append(uid));
        });
        if (added) SelectMember(uid);
        return added;
    }
}
