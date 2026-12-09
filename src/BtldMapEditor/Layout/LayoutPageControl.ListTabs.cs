namespace BtldMapEditor;

public partial class LayoutPageControl
{
    Control BuildListTabs(ListSection holder)
    {
        var section = holder.Section;
        var list = holder.View;
        list.Name = "list" + section.Bind;
        list.HideSelection = false;
        FitListColumns(list);

        var tabs = new TabControl { Name = "listTabs" + section.Bind, Dock = DockStyle.Fill,
            Multiline = false, Margin = Padding.Empty };
        holder.Tabs = tabs;
        foreach (var tab in section.Tabs)
        {
            var pane = new TabPage(tab.Title) { Name = tab.Id, AutoScroll = true, Padding = new Padding(3) };
            if (tab.DetailField is int field)
                pane.Controls.Add(BuildDetails(section, field));
            else
            {
                var form = NewTriple();
                form.Padding = new Padding(4);
                foreach (var row in tab.Rows) PlaceRow(form, row, holder);
                pane.Controls.Add(form);
            }
            tabs.TabPages.Add(pane);
        }

        var body = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var listHeight = new RowStyle(SizeType.Absolute);
        void FitListHeight() => listHeight.Height = list.Font.Height * 7 + list.Margin.Vertical + 4;
        FitListHeight();
        list.FontChanged += (_, _) => FitListHeight();
        body.RowStyles.Add(listHeight);
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Controls.Add(list, 0, 0);
        body.Controls.Add(tabs, 0, 1);
        var commands = CommandBar(holder, () => SelectedListRow(holder));
        if (commands != null) body.Controls.Add(commands, 0, 2);
        return body;
    }

    static void FitListColumns(ListView list)
    {
        bool queued = false;
        void ScheduleResize(object sender, EventArgs e)
        {
            if (queued || !list.IsHandleCreated) return;
            queued = true;
            // 等原生列表完成增删行和滚动条布局，再按实际可见宽度分配各列。
            list.BeginInvoke((Action)(() =>
            {
                queued = false;
                if (list.IsDisposed || !list.IsHandleCreated) return;
                int width = list.ClientSize.Width, count = list.Columns.Count;
                if (width <= 0 || count == 0) return;
                for (int i = 0; i < count; i++)
                {
                    int columnWidth = width * (i + 1) / count - width * i / count;
                    if (list.Columns[i].Width != columnWidth) list.Columns[i].Width = columnWidth;
                }
            }));
        }
        list.HandleCreated += ScheduleResize;
        list.ClientSizeChanged += ScheduleResize;
    }
}
