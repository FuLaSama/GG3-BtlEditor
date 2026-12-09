using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static partial class ProvinceInspectorChecks
{
    static void CheckAuthoring(MainEditorForm form, ScriptHost host)
    {
        const int home = 40, north = 28, outside = 64;
        var session = FrontSession.NewMap(12, 9, 0, 0, 12, 9, 20, 1, host.CreateSchemaContext(), true);
        var doc = session.Document;
        var map = new StrategicMap(doc);
        typeof(MainEditorForm).GetField("_front", Private)!.SetValue(form, session);
        Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        var tabs = Field<TabControl>(form, "tabControlRight");
        var panel = tabs.TabPages["territory"];
        var site = tabs.TabPages["site"];
        var canvas = Field<EditorMapCanvas>(form, "mapCanvas");
        canvas.Radius = 15;
        tabs.SelectedTab = panel;
        void Pick(int cell) => Call(form, "CellSelectedClick", cell);
        Point Center(int cell)
        {
            Check(canvas.TryGetCellCenter(cell, out float x, out float y), "brush cell center");
            return new Point((int)Math.Round(x) + canvas.AutoScrollPosition.X, (int)Math.Round(y) + canvas.AutoScrollPosition.Y);
        }
        void Mouse(string method, int cell)
        {
            var point = Center(cell);
            Call(canvas, method, new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
        }
        var brush = Named<Button>(panel, "province_brush_toggle");
        var add = Named<Button>(panel, "province_add_building");
        var edit = Named<Button>(panel, "province_edit_building");
        var type = Named<ComboBox>(panel, "province_building_type");
        var buildings = Named<ListBox>(panel, "province_buildings");
        BtlStruct Building(int cell) => FrontNav.BuildingData(canvas.Cells[cell].TriggerBldg);

        Pick(home); Call(form, "ToggleMapBrush");
        Check(!brush.Visible && !canvas.BrushMode, "unassigned land cannot start a province brush");
        Button(panel, "以此格新建省份").PerformClick();
        Pick(north); Button(panel, "以此格新建省份").PerformClick();
        doc.Editing.Execute(() =>
        {
            map.SetLabel(north, true);
            FrontNav.Events(doc).V.Add(FrontNav.NewFortEvent(north, 2, 1));
            FrontEdit.SetAt(FrontNav.Tiles(doc), outside, (ushort)0x0401);
        });
        Call(form, "RefreshAfterEdit", true);
        Pick(home);
        string before = session.ToJson();
        int history = doc.Editing.HistoryIndex;
        brush.PerformClick();
        using var original = Snapshot(canvas);
        Mouse("OnMouseDown", 16); Mouse("OnMouseMove", outside);
        using (var preview = Snapshot(canvas))
        {
            var p = Center(16);
            Check(preview.GetPixel(p.X + 4, p.Y + 4) != original.GetPixel(p.X + 4, p.Y + 4), "province boundary previews during the drag");
        }
        Check(canvas.BrushMode && canvas.SelectedCellIndex == home && map.At(outside) == -1, "stroke retains the selected province");
        Mouse("OnMouseUp", outside);
        Check(new[] { 16, north, home, 52, outside }.All(cell => map.At(cell) == home) &&
            doc.Editing.HistoryIndex == history + 1 && map.HasLabel(north) && canvas.Cells[north].TriggerFort != null &&
            Convert.ToInt32(FrontNav.Tiles(doc).V[outside]) == 0x0401, "stroke crosses unowned land and another province in one edit");
        Call(form, "PerformUndoAction");
        Check(session.ToJson() == before, "one brush undo restores the whole file");
        Call(form, "PerformRedoAction");
        Mouse("OnMouseDown", 16); Mouse("OnMouseUp", outside);
        Check(doc.Editing.HistoryIndex == history + 1, "painting identical ownership makes no history");
        Call(form, "ToggleMapBrush"); Check(!canvas.BrushMode, "toolbar ends the dedicated brush");
        Call(form, "ToggleMapBrush"); Check(canvas.BrushMode && brush.Text == "结束省份笔刷", "toolbar restarts the selected province brush");
        tabs.SelectedTab = site; Check(!canvas.BrushMode, "leaving the province tab returns to selection");

        tabs.SelectedTab = panel; Pick(outside);
        Check(add.Enabled && buildings.Items.Count == 0 && type.Text.StartsWith("101 ·"), "empty province starts with a city");
        host.Run("add_faction", new());
        int owner = FrontNav.MemberU16(FrontNav.ChildStruct(FrontNav.TableItems(FrontNav.FactionList(doc)).Last(), 0), 0);
        doc.Editing.Execute(() => map.EditProvince(home, owner: (ushort)owner));
        Call(form, "RefreshAfterEdit", true);
        type.SelectedIndex = type.FindString("102 ·"); add.PerformClick();
        Check(FrontNav.MemberU16(Building(home), 1) == 102 && Building(outside) == null &&
            FrontNav.MemberU16(Building(home), 0) == owner && buildings.Items.Count == 1, "first city lands on province anchor when selected from a different member cell");
        type.SelectedIndex = type.FindString("104 ·"); add.PerformClick();
        Check(FrontNav.MemberU16(Building(north), 1) == 104 && canvas.Cells[north].TriggerFort != null && map.HasLabel(north),
            "next building uses the north cell and coexists with its fort and label");
        type.SelectedIndex = type.FindString("107 ·"); add.PerformClick();
        Check(FrontNav.MemberU16(Building(52), 1) == 107 && !add.Enabled, "skip foreign or unowned neighbors and stop when the ring is full");

        edit.PerformClick();
        Check(tabs.SelectedTab == site && canvas.SelectedCellIndex == 52 && Named<TextBox>(site, "building_type_id").Text == "107",
            "province entry opens the real building form on the selected record");
        Named<TextBox>(site, "building_type_id").Text = "109";
        Button(site, "保存选中修改").PerformClick();
        tabs.SelectedTab = panel;
        Check(buildings.Items.Cast<object>().Any(b => b.ToString().StartsWith("109 ·")), "a manual building edit appears in the province list");
        tabs.SelectedTab = site; Pick(outside);
        Named<TextBox>(site, "building_type_id").Text = "115";
        Button(site, "添加建筑").PerformClick();
        tabs.SelectedTab = panel;
        Check(buildings.Items.Count == 4 && buildings.Items.Cast<object>().Any(b => b.ToString().StartsWith("115 ·")),
            "manual buildings outside the ring appear in the province without moving");
        int northRow = FrontNav.Events(doc).V.IndexOf(canvas.Cells[north].TriggerBldg);
        host.Run("delete_building", new() { Index = northRow });
        Call(form, "RefreshAfterEdit", true);
        Check(buildings.Items.Count == 3 && Building(north) == null && canvas.Cells[north].TriggerFort != null &&
            FrontNav.MemberU16(Building(52), 1) == 109 && Named<Label>(panel, "province_building_target").Text.Contains("28"),
            "manual removal leaves a free slot for the next addition without moving existing buildings");

        // 旧文件可以有两条建筑记录共用一个格号。名单跳转必须打开用户选的那条。
        doc.Editing.Execute(() => FrontNav.Events(doc).V.Add(FrontNav.NewBuildingEvent(outside, 116, (ushort)owner, 1, 0, null, null, null)));
        Call(form, "RefreshAfterEdit", true);
        buildings.SelectedIndex = buildings.FindString("116 ·");
        edit.PerformClick();
        Check(canvas.SelectedCellIndex == outside && Named<ComboBox>(site, "cell_records").SelectedIndex == 1 &&
            Named<TextBox>(site, "building_type_id").Text == "116", "open the selected legacy row when a tile contains two buildings");

        tabs.SelectedTab = panel;
        Pick(0); Button(panel, "以此格新建省份").PerformClick();
        add.PerformClick();
        Check(FrontNav.MemberU16(Building(0), 1) == 101 && !add.Enabled,
            "create the first city on an otherwise untouched one-cell province at the map edge");
        CheckRoundTrip(session);
        Console.WriteLine("Province authoring PASS: empty map, pinned brush, stroke undo and redo, city at province anchor, clockwise building placement, shared site editor and BTL roundtrip.");
    }
}
