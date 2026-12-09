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
            "fort" => ("fortification", "工事"), "events" => ("event", "地块状态"),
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

    void RefreshCellRecordSelector()
    {
        if (_cellRecords == null) return;
        var doc = _host.Document;
        var data = _recordKind == "unit" ? FrontNav.Agents(doc) : FrontNav.Events(doc);
        var rows = new List<int>();
        for (int i = 0; _cell.HasValue && i < (data?.V.Count ?? 0); i++)
        {
            if (data.V[i] is not BtlTable row) continue;
            if (_recordKind == "unit")
            {
                if (FrontNav.DeployedCell(row) == _cell) rows.Add(i);
            }
            else if (FrontNav.ScalarI64(row, 0) == _cell &&
                (_recordKind == "event" || row.F.ContainsKey(_recordKind == "building" ? 3 : 4))) rows.Add(i);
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
