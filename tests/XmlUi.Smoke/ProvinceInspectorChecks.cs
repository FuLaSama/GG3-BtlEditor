using System.Reflection;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static partial class ProvinceInspectorChecks
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static object Call(object instance, string method, params object[] args) => instance.GetType().GetMethod(method, Private)!.Invoke(instance, args);
    static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, Private)!.GetValue(instance);
    static T Named<T>(Control control, string name) where T : Control => (T)control.Controls.Find(name, true).Single();
    static void Check(bool result, string message) { if (!result) throw new InvalidOperationException(message); }
    static Button Button(Control parent, string text) => Program.Descendants(parent).OfType<Button>().Single(b => b.Text == text);
    static int Cell(BtlFrontDocument doc, int uid) => FrontNav.DeployedCell(FrontNav.TableItems(FrontNav.Agents(doc))
        .Single(u => FrontNav.AgentU16(u, 2) == uid)) ?? -1;

    public static void Run(string root, string sample = null)
    {
        GameSettings.SetExternalDataDir(Path.Combine(root, "dist")); GameSettings.LoadAllSettings();
        using var form = new MainEditorForm(true) { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000,-32000) };
        form.Show();
        var host = Field<ScriptHost>(form, "_stageHost");
        CheckAuthoring(form, host);
        var session = FrontSession.NewMap(12, 9, 0, 0, 12, 9, 20, 1, host.CreateSchemaContext(), true);
        var doc = session.Document;
        var map = new StrategicMap(doc);
        const int home = 40, other = 81, field = 14;
        map.Add(home); map.Assign(map.DeploymentCells(home), home); map.Add(other);
        const int reserve = 50;
        FrontNav.Agents(doc).V.Add(UnitEdits.Create(ushort.MaxValue, 1, reserve, 102, 0, 0, 80, 100, doc.Context));
        typeof(MainEditorForm).GetField("_front", Private)!.SetValue(form, session);
        Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        var tabs = Field<TabControl>(form, "tabControlRight");
        tabs.SelectedTab = tabs.TabPages["territory"];
        var panel = tabs.SelectedTab;
        var canvas = Field<EditorMapCanvas>(form, "mapCanvas");
        canvas.Radius = 15;
        void Pick(int cell) => Call(form, "CellSelectedClick", cell);
        var members = Named<ListBox>(panel, "province_garrison");
        var summary = Named<Label>(panel, "province_summary");
        int[] slots = map.DeploymentCells(home);
        Check(slots.SequenceEqual(new[] { 40,28,29,41,52,39,27 }), "north, clockwise deployment on even columns");
        Check(map.DeploymentCells(81).SequenceEqual(new[] { 81,69,82,94,93,92,80 }), "north, clockwise deployment on odd columns");
        Pick(slots[3]);
        Check(summary.Text.Contains("40") && members.Visible && members.Items.Count == 0, "empty province reached from its neighbor");
        Pick(field);
        Check(summary.Text == "无归属" && !members.Visible, "unassigned cell");
        using var plain = Snapshot(canvas);
        Pick(home);
        using (var highlighted = Snapshot(canvas))
        {
            int ColorAt(Bitmap image, int cell)
            {
                var center = Center(cell);
                return image.GetPixel(center.X + 4, center.Y + 4).ToArgb();
            }
            Check(slots.Skip(1).All(cell => ColorAt(plain, cell) != ColorAt(highlighted, cell))
                && ColorAt(plain, other) == ColorAt(highlighted, other), "renderer highlights all six same-province neighbors and leaves another province unchanged");
        }
        int start = doc.Editing.HistoryIndex;
        host.Run("place_unit", new() { CellIndex = slots[2], Input = new() { ["unit_type_id"] = 103 } });
        int gun = map.GarrisonMembers(home).Single();
        Check(gun != reserve && Cell(doc, gun) == home && doc.Editing.HistoryIndex == start + 1, "first artillery placed NE automatically occupies center in one edit");
        Call(form, "RefreshAfterEdit", true);
        Button(panel, "编入驻军").PerformClick();
        Check(map.GarrisonMembers(home).SequenceEqual(new[] { gun, reserve }) && Cell(doc, reserve) == slots[1], "existing off-map UID added in place");

        using (var submit = new System.Windows.Forms.Timer { Interval = 40 })
        {
            submit.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text.StartsWith("新建并驻扎 ·"));
                if (dialog == null) return;
                submit.Stop();
                Named<NumericUpDown>(dialog, "new_unit_type").Value = 104;
                Named<NumericUpDown>(dialog, "new_unit_hp").Value = 77;
                ((Button)dialog.AcceptButton).PerformClick();
            };
            submit.Start(); Button(panel, "新建并驻扎…").PerformClick();
        }
        int added = map.GarrisonMembers(home).Last();
        Check(members.Items.Count == 3 && added != reserve && Cell(doc, added) == slots[2], "new unit dialog creates and places in one step");
        var newUnit = FrontNav.TableItems(FrontNav.Agents(doc)).Single(u => FrontNav.AgentU16(u, 2) == added);
        Check(FrontNav.AgentU16(newUnit, 3) == 104 && Convert.ToInt32(host.Fields.Read(doc, newUnit, "unit.hp")) == 77 &&
            Convert.ToInt32(host.Fields.Read(doc, newUnit, "unit.max_hp")) == 77, "new unit form values");

        // 通过 WinForms 的 DragEnter/DragDrop 命中目标行，核对名单和开局坐标。
        var inspector = Program.Descendants(panel).Single(c => c.GetType().Name == "ProvinceInspector");
        var dragType = inspector.GetType().GetNestedType("DragMember", BindingFlags.NonPublic)!;
        var payload = Activator.CreateInstance(dragType, inspector, doc, home, added);
        var target = members.PointToScreen(new Point(3, members.GetItemRectangle(0).Top + 2));
        var drop = new DragEventArgs(new DataObject(payload), 1, target.X, target.Y, DragDropEffects.Move, DragDropEffects.None);
        Call(members, "OnDragEnter", drop); Check(drop.Effect == DragDropEffects.Move, "local list accepts drag");
        Call(members, "OnDragDrop", drop);
        Check(map.GarrisonMembers(home).SequenceEqual(new[] { added, gun, reserve }) && Cell(doc, added) == home && Cell(doc, gun) == slots[1], "list drag reorders actual map units");
        string beforeMove = session.ToJson();
        Point Center(int cell)
        {
            Check(canvas.TryGetCellCenter(cell, out float x, out float y), "map cell center");
            return new Point((int)Math.Round(x) + canvas.AutoScrollPosition.X, (int)Math.Round(y) + canvas.AutoScrollPosition.Y);
        }
        void Mouse(string name, Point pt) => Call(canvas, name, new MouseEventArgs(MouseButtons.Left, 1, pt.X, pt.Y, 0));
        Mouse("OnMouseDown", Center(home)); Mouse("OnMouseMove", Center(field)); Mouse("OnMouseUp", Center(field));
        Check(Cell(doc, added) == field && map.GarrisonMembers(home).SequenceEqual(new[] { gun, reserve })
            && Cell(doc, gun) == home && Cell(doc, reserve) == slots[1], "map drag out releases and compacts");
        Call(form, "PerformUndoAction"); Check(session.ToJson() == beforeMove, "one undo restores unit and full order");
        Call(form, "PerformRedoAction"); Check(Cell(doc, added) == field, "redo restores release");
        Mouse("OnMouseDown", Center(field)); Mouse("OnMouseMove", Center(slots[5])); Mouse("OnMouseUp", Center(slots[5]));
        Check(map.GarrisonMembers(home).Last() == added && Cell(doc, added) == slots[2], "map drag onto a later slot snaps to roster order");

        // 旧图可有名单外的占位者，选省不动它，下一次编辑驻军时一并登记。
        const int outsider = 90;
        FrontNav.Agents(doc).V.Add(UnitEdits.Create((ushort)slots[5], 1, outsider, 101, 0, 0, 100, 100, doc.Context));
        Pick(other); Pick(home);
        Check(!map.GarrisonMembers(home).Contains(outsider), "viewing never normalizes pre-existing deployments");
        members.SelectedIndex = 1; Button(panel, "上移").PerformClick();
        Check(map.GarrisonMembers(home).Last() == outsider && Cell(doc, outsider) == slots[3], "unlisted occupant registered on next deployment edit");
        while (map.GarrisonMembers(home).Length < 7) host.Run("place_unit", new() { CellIndex = slots[6] });
        string full = session.ToJson(); int history = doc.Editing.HistoryIndex;
        try { host.Run("place_unit", new() { CellIndex = home }); throw new InvalidOperationException("excess deployment was accepted"); }
        catch (Exception ex) when (ex.ToString().Contains("个可用部署格")) { }
        Check(full == session.ToJson() && history == doc.Editing.HistoryIndex, "full province rolls back creation, UID, position and membership");
        int rowIndex = FrontNav.Agents(doc).V.FindIndex(u => FrontNav.AgentU16((BtlTable)u, 2) == outsider);
        ResearchEdits.SetMember(doc, $"/6/0[{rowIndex}]/0", "UnitInfo", 0, field.ToString());
        Check(Cell(doc, outsider) == field && map.GarrisonMembers(home).Length == 6, "unit detail field releases the same UID");
        int previousFirst = map.GarrisonMembers(home)[0];
        host.Run("delete_unit", new() { Index = FrontNav.Agents(doc).V.FindIndex(u => FrontNav.AgentU16((BtlTable)u, 2) == previousFirst) });
        Check(map.GarrisonMembers(home).Length == 5 && Cell(doc, map.GarrisonMembers(home)[0]) == home, "deleting a garrison unit compacts the remaining units");

        // 制作一份名单成员不在顺位格的旧图。只改 UID、整体平移地图都应保留这种摆位。
        var legacyRows = map.GarrisonMembers(home).Select(uid => FrontNav.TableItems(FrontNav.Agents(doc)).Single(u => FrontNav.AgentU16(u,2) == uid)).ToArray();
        FrontEdit.SetMember(FrontNav.ChildStruct(legacyRows[0],0), 0, (short)13);
        var positions = legacyRows.Select(FrontNav.DeployedCell).ToArray();
        host.RunTool("assign_unit_uids");
        Check(legacyRows.Select(FrontNav.DeployedCell).SequenceEqual(positions) &&
            map.GarrisonMembers(home).SequenceEqual(legacyRows.Select(u => (int)FrontNav.AgentU16(u,2))), "renumbering UIDs preserves legacy positions and references");
        host.Run("resize_map", new() { Input = new() { ["left"] = 1, ["right"] = -1 } });
        Check(legacyRows.Select(FrontNav.DeployedCell).SequenceEqual(positions.Select(p => p + 1)) &&
            map.GarrisonMembers(home + 1).SequenceEqual(legacyRows.Select(u => (int)FrontNav.AgentU16(u,2))), "same-size map translation preserves legacy relative deployment");
        CheckRoundTrip(session);
        if (sample != null) CheckOriginal(form, sample);
        Console.WriteLine("Province inspector PASS: selection, roster, creation, list and map drag, registration, compaction, undo, capacity and BTL roundtrip.");
    }

    static void CheckOriginal(MainEditorForm form, string path)
    {
        Call(form, "ApplyBtlFile", path); Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        var panel = Field<TabControl>(form, "tabControlRight").TabPages["territory"];
        var session = Field<FrontSession>(form, "_front");
        var doc = session.Document;
        var map = new StrategicMap(doc);
        var canvas = Field<EditorMapCanvas>(form,"mapCanvas");
        int Highlighted() => (int)canvas.GetType().GetProperty("HighlightedProvince", Private)!.GetValue(canvas);
        void Pick(int cell) => Call(form, "CellSelectedClick", cell);
        string baseline = session.ToJson();
        Pick(13646); Pick(20690);
        Check(baseline == session.ToJson() && Cell(doc, 629) == 13646 && Highlighted() == 20448, "original Prague deployment preserved; selected Skopje province");
        var buildings = Named<ListBox>(panel, "province_buildings");
        var addBuilding = Named<Button>(panel, "province_add_building");
        Check(buildings.Items.Count == 4 && Named<ComboBox>(panel, "province_building_city").Text.Contains("20690") &&
            Named<Label>(panel, "province_building_target").Text.Contains("20691"), "use Skopje's actual city rather than its strategic center");
        addBuilding.PerformClick();
        Check(buildings.Items.Count == 5 && canvas.Cells[20691].TriggerBldg != null, "real province shortcut placed the next building");
        CheckRoundTrip(session);
        Call(form, "PerformUndoAction");
        Check(baseline == session.ToJson(), "undo of the real-map building restores every original field");
        var owner = Named<ComboBox>(panel, "province_owner");
        Check(owner.Text.Contains("南斯拉夫第二集团军"), "original scenario names follow the faction slot");
        var row = map.Province(20448);
        Check(!row.F.ContainsKey(2) && !row.F.ContainsKey(3) && !row.F.ContainsKey(4), "original sample omits the defaults");
        owner.SelectedIndex = owner.FindString("17 ·");
        Check(FrontNav.ScalarI64(row,1) == 17 && !row.F.ContainsKey(2) && !row.F.ContainsKey(3) && !row.F.ContainsKey(4), "writing owner leaves omitted fields absent");
        Named<CheckBox>(panel, "province_active").Checked = false;
        Named<NumericUpDown>(panel, "province_spy").Value = 255;
        Named<NumericUpDown>(panel, "province_misdirection").Text = "3";
        Pick(21169);
        Check(Highlighted() == 21167 && owner.Text.StartsWith("0 ·") && Named<NumericUpDown>(panel,"province_spy").Value == 0, "unowned province is selectable and independently editable");
        Pick(22138); Check(Highlighted() == -1 && Named<Label>(panel, "province_summary").Text == "无归属", "blank tile clears highlight");
        Pick(20691);
        Check(owner.Text.Contains("南斯拉夫第一集团军") && !Named<CheckBox>(panel,"province_active").Checked &&
            FrontNav.ScalarI64(row,3) == 255 && FrontNav.ScalarI64(row,4) == 3 && Cell(doc,629) == 13646, "all selected province fields survive switching, including typed input");
        Pick(11667);
        Check(buildings.Items.Count == 7 && !addBuilding.Enabled, "full London building ring preserves all seven occupied cells");
        var london = Named<ListBox>(panel,"province_garrison");
        Check(map.GarrisonMembers(11667).SequenceEqual(new[] { 10, 4, 7, 13 }), "original London roster");
        london.SelectedIndex = 2; Button(panel, "上移").PerformClick();
        int[] reordered = { 10, 7, 4, 13 };
        Check(map.GarrisonMembers(11667).SequenceEqual(reordered) &&
            reordered.Select(uid => Cell(doc,uid)).SequenceEqual(new[] { 11667, 11425, 11668, 11910 }), "London artillery moves into the second, north position");
        Check(Cell(doc,629) == 13646, "editing London leaves Prague in its original position");
        CheckRoundTrip(session);
        Console.WriteLine("Original conquest1 PASS: province 20448 edited from city cell 20690, London UID 7 moved to north, old Prague UID 629 preserved and every exported field reopened.");
    }
    static Bitmap Snapshot(Control control)
    {
        var image = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(image, control.ClientRectangle);
        return image;
    }
    static void CheckRoundTrip(FrontSession session)
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".btl");
        try
        {
            session.SaveBtl(file);
            var reopened = FrontSession.FromBtl(file, session.Document.Context);
            reopened.EnsureCanExport();
            Check(StageJson.ToFieldIds(session.Document) == StageJson.ToFieldIds(reopened.Document), "reopen all emitted BTL fields");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
}
