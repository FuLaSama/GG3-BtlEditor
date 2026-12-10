using BtlCore.Front;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class LayoutPageControl
{
    ComboBox _cellRecords;
    Label _cellRecordLabel;
    string _recordKind, _recordLabel;
    int? _recordCell;
    List<int> _recordRows = new();
    internal int? SelectedCellRecord => _cellRecords?.SelectedIndex is int i && i >= 0 && i < _recordRows.Count
        ? _recordRows[i] : null;

    void BuildCellRecordSelector(TableLayoutPanel stack)
    {
        (_recordKind, _recordLabel) = _page.Id switch
        {
            "unit" => ("unit", "部队"), "site" => ("building", "建筑"),
            "fort" => ("fortification", "工事"), "objectives" => ("event", "地块状态"),
            _ => (null, null)
        };
        if (_recordKind == null) return;
        var strip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _cellRecordLabel = new Label { AutoSize = true, Padding = new Padding(0, 5, 0, 0) };
        _cellRecords = new ComboBox { Name = "cell_records", DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
        strip.Controls.AddRange([_cellRecordLabel, _cellRecords]);
        StackAdd(stack, strip);
        _cellRecords.SelectionChangeCommitted += (_, _) =>
        {
            int requested = _cellRecords.SelectedIndex;
            if (!ResolvePendingChanges("是否查看同格的另一条记录？"))
            {
                _cellRecords.SelectedIndex = _bound.FirstOrDefault(b => b.Section.Resolve == _recordKind)?.ShownIndex is int old
                    ? _recordRows.IndexOf(old) : -1;
                return;
            }
            _cellRecords.SelectedIndex = requested;
            RefreshResolved(selectionOnly: true);
            RefreshDetails(selectionOnly: true);
        };
    }

    int? ResolveCellRow(string kind)
    {
        if (_cellRecords != null && kind == _recordKind)
            return SelectedCellRecord;
        return _host.ResolveIndex(kind, _cell);
    }

    internal void SelectCellRecord(int row)
    {
        int index = _recordRows.IndexOf(row);
        if (index < 0 || _cellRecords.SelectedIndex == index) return;
        _cellRecords.SelectedIndex = index;
        RefreshResolved(selectionOnly: true);
        RefreshDetails(selectionOnly: true);
    }

    void RefreshCellRecordSelector()
    {
        if (_cellRecords == null) return;
        var doc = _host.Document;
        var rows = new List<int>();
        if (_cell is int cell)
        {
            if (_recordKind == "unit")
            {
                var agents = FrontNav.Agents(doc);
                for (int i = 0; i < (agents?.V.Count ?? 0); i++)
                    if (agents.V[i] is BtlTable unit && FrontNav.DeployedCell(unit) == cell) rows.Add(i);
            }
            else
            {
                string component = _recordKind == "event" ? null : _recordKind;
                rows.AddRange(FrontNav.CellStatesIn(doc, _host.Fields, c => c == cell, component).Select(e => e.Index));
            }
        }
        if (_recordCell != _cell || !rows.SequenceEqual(_recordRows))
        {
            _recordCell = _cell;
            _recordRows = rows;
            _cellRecords.Items.Clear();
            foreach (int index in rows) _cellRecords.Items.Add($"第 {_cellRecords.Items.Count + 1} 条（记录 {index}）");
            if (rows.Count > 0) _cellRecords.SelectedIndex = 0;
        }
        _cellRecords.Visible = rows.Count > 1;
        _cellRecordLabel.Text = _cell == null ? "请先在地图上选格" : rows.Count == 0
            ? $"此格没有{_recordLabel}" : $"格 {_cell} · {_recordLabel} {rows.Count} 条";
    }
}
