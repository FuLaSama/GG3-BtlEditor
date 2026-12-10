using System.Reflection;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static class CampaignChecks
{
    public static void Run(LayoutBundle layout, string sample = null)
    {
        var host = new ScriptHost();
        host.ConfigureFields(layout.Fields);
        foreach (var script in layout.Scripts) host.Execute(script.Text, script.Name);
        var context = host.CreateSchemaContext();
        var session = sample == null ? FrontSession.NewMap(3, 3, 0, 0, 3, 3, 20, 1, context)
            : FrontSession.FromBtl(sample, context);
        session.EnsureCanExport();
        host.Load(session.Document);
        using var form = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(900, 900) };
        form.Show();
        LayoutPageControl page = null;
        void Show(string tab, int cell = 0)
        {
            page?.Dispose();
            page = new LayoutPageControl(layout.Tabs.Single(t => t.Id == tab).Page, host, () => page.Reload(session.Document));
            page.ErrorOccurred += ex => throw new InvalidOperationException("campaign control", ex);
            form.Controls.Add(page);
            page.SetCell(cell, refresh: false);
            page.Reload(session.Document);
            Application.DoEvents();
        }
        void Choose(string field, string label)
        {
            var picker = page.Controls.Find(field + ".choices", true).OfType<ComboBox>().First();
            picker.SelectedIndex = picker.Items.IndexOf(label);
            Check(picker.SelectedIndex >= 0, label);
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(picker, new object[] { EventArgs.Empty });
        }
        Show("objectives");
        Choose("evacuation", "隐藏出口");
        Choose("target_marker", "主要及附加目标");
        int previousTargetCount = host.Count("/2/0");
        Choose("objective_type", "撤离部队");
        page.Controls.Find("objective_value", true).OfType<NullableNumericUpDown>().First().Text = "2";
        Button Button(string label) => Descendants(page).OfType<Button>().First(b => b.Text == label);
        Button("添加").PerformClick();
        for (int i = 0; i < previousTargetCount; i++) Button("上移").PerformClick();
        int unitIndex = host.Count("/6/0");
        Show("roster");
        page.Controls.Find("reinforcement_registration_turn", true).Single().Text = "5";
        page.Controls.Find("can_evacuate", true).OfType<CheckBox>().Last().Checked = true;
        Button("新增场外增援").PerformClick();

        int cells = FrontNav.MapWidth(session.Document) * FrontNav.MapHeight(session.Document);
        int site = Enumerable.Range(0, cells).First(c => host.ResolveIndex("building",c)==null && host.ResolveIndex("fort",c)==null);
        Show("objectives", site);
        Choose("target_marker", "主要及附加目标");
        Show("site", site);
        Control Input(string id) => page.Controls.Find(id,true).First();
        Input("building_type_id").Text="101";
        ((CheckBox)Input("capture_reward")).Checked=true;
        Input("reward_code").Text="1";
        Input("amount").Text="160";
        Button("添加建筑").PerformClick();
        int building=host.ResolveIndex("building",site).Value;
        Input("amount").Text="275";
        Button("保存选中修改").PerformClick();
        Check(session.Editing.Undo(), "undo reward change");
        Check(Convert.ToInt32(host.ReadBind("/5/0","/3/1.1",building,null,"number",null,null))==160, "old reward amount");
        Check(session.Editing.Redo(),"redo reward change");
        Show("objectives", site);
        var eventFold = Descendants(page).OfType<CollapsibleGroup>().Single(c => c.Name == "objectives/event_details");
        eventFold.SetCollapsed(false);
        page.Controls.Find($"detail.value/5/0[{building}]/1", true).Single().Text = "83";
        Descendants(page).OfType<Button>().Single(b => b.Name == $"detail.apply/5/0[{building}]/1").PerformClick();
        Button("添加占领目标").PerformClick();
        Button("添加守住目标").PerformClick();
        Button("添加到达目标").PerformClick();
        int countPoints=host.Count("/3/1");
        Show("deployment", site);
        var pointList = Descendants(page).OfType<ListView>().Single();
        Check(pointList.Items.Count == countPoints && Input("selected_cell").Text == site.ToString(),
            "deployment tab shows all points and the current map cell");
        Button("将当前格设为增援点").PerformClick();
        int withPoint = host.Count("/3/1");
        Button("将当前格设为增援点").PerformClick();
        Check(withPoint >= countPoints && host.Count("/3/1") == withPoint, "no duplicate deployment point");
        int newPointCell = site == 0 ? 1 : 0;
        Input("cell_index").Text = newPointCell.ToString();
        Input("spawn_facing").Text = "1";
        Choose("allowed_unit_branch", "步兵");
        Button("添加增援点").PerformClick();
        Check(page.SelectedRow("/3/1") == withPoint, "added point selects its row");
        ((CheckBox)Input("force_navy_only")).CheckState = CheckState.Checked;
        Choose("allowed_unit_branch", "海军");
        Button("保存选中修改").PerformClick();

        Show("weather");
        int weather = host.Count("/9/0");
        Choose("weather_type", "雷雨");
        Input("start_turn").Text = "6";
        Input("duration_turns").Text = "3";
        Button("添加天气").PerformClick();

        Show("faction");
        Button("添加势力").PerformClick();
        int faction=host.Count("/4/0")-1;
        Input("artillery_level").Text="4";
        Input("industry_balance").Text="300";
        Input("r").Text="17";
        Button("保存选中修改").PerformClick();

        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".btl");
        try
        {
            session.SaveBtl(output);
            var reopened = FrontSession.FromBtl(output, context);
            reopened.EnsureCanExport();
            Check(StageJson.ToFieldIds(session.Document)==StageJson.ToFieldIds(reopened.Document), "full BTL field roundtrip");
            host.Load(reopened.Document);
            var selected = new ScriptArgs { CellIndex = 0 };
            Check(Equals(host.CallGet("ui_evacuation", selected), 2d), "hidden exit at zero");
            Check(Equals(host.CallGet("ui_target_marker", selected), 3d), "cell mission marker");
            Check(host.Count("/2/0") == previousTargetCount + 4, "added targets");
            int Read(string path, int row, string field) =>
                Convert.ToInt32(host.ReadBind(path, field, row, null, "number", null, null));
            Check(Read("/2/0", 0, "/0") == 2 && Read("/2/0", 0, "/1") == 2, "first objective");
            Check(host.Count("/6/0") == unitIndex + 1 && Read("/6/0", unitIndex, "/0.0") == -1, "reserve unit");
            Check(Read("/6/0", unitIndex, "/4") == 5 && (Read("/6/0", unitIndex, "/7") & 128) != 0, "round and unit flag");
            Check(Read("/5/0",building,"/3/1.0")==1 && Read("/5/0",building,"/3/1.1")==275, "capture reward");
            Check(Read("/5/0",building,"/2")==3 && Read("/5/0",building,"/1")==83, "mission marker and city name survive adding building");
            foreach (var (offset,kind) in new[] {(1,9),(2,11),(3,1)})
                Check(Read("/2/0",previousTargetCount+offset,"/0")==kind && Read("/2/0",previousTargetCount+offset,"/1")==site, "map-picked objective");
            Check(Enumerable.Range(0,withPoint).Any(i=>Read("/3/1",i,"/0")==site), "map-picked point");
            Check(host.Count("/3/1") == withPoint + 1 && Read("/3/1", withPoint, "/0") == newPointCell
                && Read("/3/1", withPoint, "/1") == 1 && Read("/3/1", withPoint, "/2") == 1
                && Read("/3/1", withPoint, "/3") == 4, "deployment tab fields survive BTL export");
            Check(host.Count("/9/0") == weather + 1 && Read("/9/0", weather, "/0") == 2
                && Read("/9/0", weather, "/1") == 6 && Read("/9/0", weather, "/2") == 3, "weather tab fields survive BTL export");
            Check(Read("/4/0",faction,"/1[2]")==4 && Read("/4/0",faction,"/0.7")==300, "faction technology and industry");
            uint tint=Convert.ToUInt32(host.ReadBind("/4/0","/0.11",faction,null,"number",null,null));
            Check(tint==0xffffff11, "red stored in low byte");
            host.Run("delete_building",new() { Index=building });
            Check(host.ResolveIndex("building",site)==null && Read("/5/0",building,"/2")==3 && Read("/5/0",building,"/1")==83, "remove building alone");
        }
        finally { if (File.Exists(output)) File.Delete(output); }
        Console.WriteLine("Campaign controls and BTL roundtrip PASS: " + (sample == null ? "new map" : Path.GetFileName(sample)));
    }

    static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var node in Descendants(child)) yield return node;
        }
    }
    static void Check(bool valid, string field)
    {
        if (!valid) throw new InvalidOperationException("Campaign check failed: " + field);
    }
}
