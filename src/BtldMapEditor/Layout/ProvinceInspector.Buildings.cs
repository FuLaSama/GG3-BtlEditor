using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

internal sealed partial class ProvinceInspector
{
    sealed record ProvinceBuilding(int Row, int Cell, int Type, int Owner)
    {
        public override string ToString() => $"{Type} · {GameSettings.GetBuildingName(Type)} · 格 {Cell} · 势力 {Owner}";
    }

    readonly GroupBox _buildings = new() { Text = "省内建筑", AutoSize = true, Dock = DockStyle.Top };
    readonly ComboBox _city = Picker("province_building_city");
    readonly ComboBox _buildingType = Picker("province_building_type");
    readonly Label _nextBuilding = new() { Name = "province_building_target", AutoSize = true };
    readonly ListBox _buildingList = new() { Name = "province_buildings", Dock = DockStyle.Top, Height = 96,
        IntegralHeight = false, HorizontalScrollbar = true };
    Button _addBuilding, _editBuilding;
    readonly List<ProvinceBuilding> _sites = new();
    int _nextBuildingCell = -1;

    void BuildBuildingControls()
    {
        var box = Stack();
        AddField(box, "城市锚点", _city);
        box.Controls.Add(_buildingList);
        AddField(box, "建筑类型", _buildingType);
        box.Controls.Add(_nextBuilding);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _addBuilding = Button("添加建筑", AddBuilding);
        _addBuilding.Name = "province_add_building";
        _editBuilding = Button("在「建筑」中编辑", OpenBuilding);
        _editBuilding.Name = "province_edit_building";
        actions.Controls.AddRange([_addBuilding, _editBuilding]);
        box.Controls.Add(actions);
        _buildings.Controls.Add(box);
        _city.SelectedIndexChanged += (_, _) => { if (!_loading) ShowBuildings(_buildingList.SelectedItem as ProvinceBuilding); };
        _buildingList.SelectedIndexChanged += (_, _) => _editBuilding.Enabled = _buildingList.SelectedIndex >= 0;
        _buildingList.DoubleClick += (_, _) => OpenBuilding();
    }

    void LoadBuildings(StrategicMap map, bool sameProvince)
    {
        var keep = sameProvince ? _buildingList.SelectedItem as ProvinceBuilding : null;
        int? previousCity = (_city.SelectedItem as Choice)?.Id;
        int? previousType = (_buildingType.SelectedItem as Choice)?.Id;
        // 名单来自当前省份覆盖的实际建筑记录，包含手动放在城市周围六格以外的建筑。
        _sites.Clear();
        var territory = map.Territory;
        bool InProvince(int cell) => (uint)cell < (territory?.V.Count ?? 0) && Convert.ToInt32(territory.V[cell]) == _anchor;
        foreach (var (index, cell, row) in FrontNav.CellStatesIn(_document, _host.Fields, InProvince, "building"))
        {
            int type = Convert.ToInt32(_host.Fields.Read(_document, row, "building.building_type_id"));
            int owner = Convert.ToInt32(_host.Fields.Read(_document, row, "building.owner_faction_slot"));
            _sites.Add(new(index, cell, type, owner));
        }

        var cities = _sites.Where(b => GameSettings.IsCityBuilding(b.Type)).DistinctBy(b => b.Cell)
            .OrderByDescending(b => b.Cell == _anchor).ThenBy(b => b.Cell).ToArray();
        _city.Items.Clear();
        if (cities.Length == 0) _city.Items.Add(new Choice(-1, "尚未建城"));
        else foreach (var b in cities) _city.Items.Add(new Choice(b.Cell, $"{GameSettings.GetBuildingName(b.Type)} · 格 {b.Cell}"));
        _city.SelectedIndex = Math.Max(0, sameProvince ? Array.FindIndex(cities, b => b.Cell == previousCity) : -1);
        _city.Enabled = cities.Length > 1;

        bool firstCity = cities.Length == 0;
        IEnumerable<int> ids = GameSettings.Buildings.Count > 0 ? GameSettings.Buildings.Keys : GameSettings.DefaultBuildingTypes.Keys;
        var types = ids.Where(id => id is > 0 and <= ushort.MaxValue && (!firstCity || GameSettings.IsCityBuilding(id))).Order().ToArray();
        _buildingType.Items.Clear();
        foreach (int id in types) _buildingType.Items.Add(new Choice(id, $"{id} · {GameSettings.GetBuildingName(id)}"));
        bool sameTypeChoices = firstCity ? previousCity == -1 : previousCity >= 0;
        int selection = sameTypeChoices && previousType.HasValue ? Array.IndexOf(types, previousType.Value) : -1;
        if (selection < 0 && !firstCity) selection = Array.FindIndex(types, id => !GameSettings.IsCityBuilding(id));
        if (types.Length > 0) _buildingType.SelectedIndex = Math.Max(0, selection);
        ShowBuildings(keep);
    }

    void ShowBuildings(ProvinceBuilding keep)
    {
        int city = (_city.SelectedItem as Choice)?.Id ?? -1;
        int center = city >= 0 ? city : _anchor;
        int width = FrontNav.MapWidth(_document), height = FrontNav.MapHeight(_document);
        var slots = new List<int>(7);
        if (width > 0 && height > 0 && (uint)center < (long)width * height)
        {
            slots.Add(center);
            for (int direction = 0; direction < 6; direction++)
            {
                int cell = BattleHexGrid.NeighborIndex(width, height, center, direction);
                if (cell >= 0) slots.Add(cell);
            }
        }
        var map = new StrategicMap(_document);
        var occupied = _sites.Select(b => b.Cell).ToHashSet();
        _nextBuildingCell = slots.FirstOrDefault(cell => cell <= ushort.MaxValue && map.At(cell) == _anchor && !occupied.Contains(cell), -1);
        _nextBuilding.Text = _buildingType.Items.Count == 0 ? "建筑配置中没有可选类型。"
            : _nextBuildingCell < 0 ? "周围没有可用的本省空格，可在「建筑」中选格放置。"
            : city < 0 && _nextBuildingCell == _anchor ? $"首座城市放在省份锚点格 {_anchor}"
            : city < 0 ? $"省中心不可用，城市将放在格 {_nextBuildingCell}"
            : $"下一座建筑放在格 {_nextBuildingCell}";
        _addBuilding.Enabled = _nextBuildingCell >= 0 && _buildingType.SelectedIndex >= 0 && _host.CanRun("place_building");
        var order = slots.Select((cell, index) => (cell, index)).ToDictionary(p => p.cell, p => p.index);
        _buildingList.BeginUpdate();
        try
        {
            _buildingList.Items.Clear();
            foreach (var b in _sites.OrderBy(b => order.GetValueOrDefault(b.Cell, int.MaxValue)).ThenBy(b => b.Cell))
                _buildingList.Items.Add(b);
            int index = keep == null ? -1 : _buildingList.Items.Cast<ProvinceBuilding>().ToList()
                .FindIndex(b => b.Cell == keep.Cell && b.Row == keep.Row);
            if (_buildingList.Items.Count > 0) _buildingList.SelectedIndex = Math.Max(0, index);
        }
        finally { _buildingList.EndUpdate(); }
        _editBuilding.Enabled = _buildingList.SelectedIndex >= 0 && _nativeCommand != null;
    }

    void AddBuilding()
    {
        int cell = _nextBuildingCell;
        if (cell < 0 || _buildingType.SelectedItem is not Choice type) return;
        if (!Edit(map =>
        {
            if (!map.Enabled || map.At(cell) != _anchor || map.Province(_anchor) is not BtlTable province)
                throw new FrontEditException("目标格已不属于当前省份，请重新选省。");
            _host.Run("place_building", new ScriptArgs { CellIndex = cell, Input = new()
            {
                ["owner_faction_slot"] = FrontNav.ScalarI64(province, 1), ["building_type_id"] = type.Id, ["sprite_mode"] = 1
            } });
        })) return;
        foreach (ProvinceBuilding b in _buildingList.Items)
            if (b.Cell == cell) { _buildingList.SelectedItem = b; break; }
    }

    void OpenBuilding()
    {
        if (_buildingList.SelectedItem is ProvinceBuilding b)
            _nativeCommand?.Invoke("open_province_building", new() { CellIndex = b.Cell, Index = b.Row });
    }
}
