using System.Reflection;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor;
using BtldMapEditor.Front;

internal static class CellPaletteChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private)!.GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private)!.Invoke(obj, args);
    static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static IEnumerable<T> Controls<T>(Control owner) where T : Control =>
        owner.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Controls<Control>(c))).OfType<T>();
    static void Keyboard(MainEditorForm form, Keys keys) =>
        Check((bool)Call(form, "ProcessCmdKey", new Message(), keys), "map shortcut handled: " + keys);
    static List<BtlTable> Units(BtlFrontDocument doc, int cell) => FrontNav.TableItems(FrontNav.Agents(doc))
        .Where(row => FrontNav.AgentU16N(row, 0) == cell).ToList();

    public static void Run(string root, bool render = false)
    {
        if (render) { GameSettings.SetExternalDataDir(Path.Combine(root, "dist")); GameSettings.LoadAllSettings(); }
        VerifyCellTransfers(root);
        using var form = new MainEditorForm(true) { ShowInTaskbar = false, Opacity = 0,
            StartPosition = FormStartPosition.Manual, Location = new Point(-32000,-32000) };
        form.Show();
        var session = FrontSession.NewMap(4, 1, 0, 0, 4, 1, 20, 1, Field<ScriptHost>(form,"_stageHost").CreateSchemaContext());
        var doc = session.Document;
        var agents = FrontNav.Agents(doc);
        foreach (var (cell, uid, hp) in new (ushort, ushort, ushort)[] { (0,11,80), (1,12,60), (0,13,70), (65535,14,90) })
            agents.V.Add(UnitEdits.Create(cell, 1, uid, 101, 1, 0, hp, 100, doc.Context));
        FrontEdit.SetAt(FrontNav.Tiles(doc), 0, (ushort)0x0401);
        FrontNav.Attrs(doc).V.Add(FrontNav.NewAttr(20, 1, -4, 0));
        var binding = typeof(MainEditorForm);
        binding.GetField("_front",Private)!.SetValue(form,session);
        string clipboard = null;
        binding.GetProperty("WriteMapClipboard",Private)!.SetValue(form,(Action<string,string>)((v,_) => clipboard = v));
        binding.GetProperty("ReadMapClipboard",Private)!.SetValue(form,(Func<string>)(() => clipboard));
        Call(form,"OnDocumentLoaded"); Call(form,"InitHistory");
        var canvas = Field<EditorMapCanvas>(form,"mapCanvas");
        var tabs = Field<TabControl>(form,"tabControlRight");
        var pages = Field<Dictionary<string,LayoutPageControl>>(form,"_editorPages");
        tabs.SelectedTab = tabs.TabPages["unit"];
        var unit = pages["unit"];
        unit.PendingChangesPrompt = _ => throw new InvalidOperationException("map navigation prompted for a cell draft");
        var hpBox = unit.Controls.Find("hp",true).OfType<TextBox>().Single();
        void Mouse(string name, int index, MouseButtons button = MouseButtons.Left)
        {
            Check(canvas.TryGetCellCenter(index,out float x,out float y),"map hit-test coordinates");
            Call(canvas,name,new MouseEventArgs(button,1,(int)x+canvas.AutoScrollPosition.X,(int)y+canvas.AutoScrollPosition.Y,0));
        }
        void Click(int i) { Mouse("OnMouseDown",i); Mouse("OnMouseUp",i); }

        var brush = Field<CheckBox>(form,"chkBrushMode");
        var initial = BtlFrontJson.CloneDocument(doc);
        brush.Checked = true; Click(1); brush.Checked = false;
        Check(BtlFrontJson.ContentEquals(doc,initial),"enabling a brush before taking a sample does not erase anything");
        Click(0); Check(hpBox.Text == "80","first unit shown");
        hpBox.Focus(); hpBox.Text = "50"; Click(1);
        Check(hpBox.Text=="60" && canvas.SelectedCellIndex==1,"click follows B and silently discards A draft");
        Click(0); Mouse("OnMouseMove",2,MouseButtons.None);
        Check(hpBox.Text=="80" && canvas.SelectedCellIndex==0 && FrontNav.AgentU16(Units(doc,0)[0],6)==80,"hover and discarded draft");
        var selector = (ComboBox)unit.Controls.Find("cell_records",true).Single();
        selector.SelectedIndex = 1;
        Call(selector,"OnSelectionChangeCommitted",EventArgs.Empty);
        Check(hpBox.Text=="70","second overlapping unit has real details");
        canvas.Focus(); Keyboard(form,Keys.Control|Keys.C);
        Check(clipboard.StartsWith("unit\n"),"copy identifies one active category");
        var copied = BtlFrontJson.Parse(clipboard[(clipboard.IndexOf('\n')+1)..],doc.Context);
        Check(Units(copied,0).Select(u=>FrontNav.AgentU16(u,2)).SequenceEqual(new ushort[]{11,13}),"Ctrl+C copies both raw records in file order");

        string aClipboard = clipboard;
        Controls<Button>(form).Single(b=>b.Text=="取色").PerformClick();
        var palette = Field<Form>(form,"_paletteWindow");
        var sample = Field<CellSample>(form,"_sample");
        Check(palette.Visible && clipboard==aClipboard && Units(sample.Data,0).Count==2
            && TerrainEdits.Project(sample.Data)[0].Decor!=null,"pick gets entire cell into a detached palette");
        var decorPage = Controls<TerrainPalettePanel>(palette).Single(p=>p.Target==PaletteTarget.Decor);
        Call(Controls<LinkLabel>(decorPage).Single(b => b.Text == "清除此层"), "OnClick", EventArgs.Empty);
        Check(TerrainEdits.Project(sample.Data)[0].Decor==null && TerrainEdits.Project(doc)[0].Decor!=null,"clearing palette decoration changes just the sample");
        Click(1); canvas.Focus(); Keyboard(form,Keys.Control|Keys.C);
        Check(clipboard!=aClipboard && ReferenceEquals(sample,Field<CellSample>(form,"_sample")),"normal copy keeps edited brush");
        brush.Checked = true;
        var before = BtlFrontJson.CloneDocument(doc);
        int history = doc.Editing.HistoryCount;
        hpBox.Focus(); hpBox.Text = "18";
        Mouse("OnMouseDown",0);
        Check(hpBox.Text=="80" && TerrainEdits.Project(doc)[0].Decor==null,"first dab follows target using its own units");
        Mouse("OnMouseMove",1);
        Check(hpBox.Text=="60" && canvas.SelectedCellIndex==1,"stroke keeps unit inspector on the current target");
        Mouse("OnMouseUp",1);
        Check(doc.Editing.HistoryCount==history+1 && tabs.SelectedTab.Name=="unit","whole stroke is one undo frame");
        Call(form,"PerformUndoAction");
        Check(canvas.SelectedCellIndex==1 && hpBox.Text=="60" && BtlFrontJson.ContentEquals(before,doc),"undo restores all painted cells and keeps cursor");
        brush.Checked = false;
        Click(2); Check(Controls<Label>(unit).Any(l=>l.Text=="此格没有部队"),"empty unit state");
        canvas.Focus(); Keyboard(form,Keys.Control|Keys.V);
        Check(Units(doc,2).Count==1 && FrontNav.AgentU16(Units(doc,2)[0],6)==60 && FrontNav.AgentU16(Units(doc,2)[0],2)!=12,
            "paste uses B's unit clipboard, not the terrain brush");
        Click(1);
        Exception rosterError = null;
        form.BeginInvoke((Action)(() =>
        {
            var dialog = Application.OpenForms.Cast<Form>().Single(f=>f.Text=="离图增援名册");
            var roster = Controls<LayoutPageControl>(dialog).Single();
            roster.PendingChangesPrompt = _ => DialogResult.No;
            try
            {
                var list = Controls<ListView>(roster).First(l=>l.Items.Count==1);
                list.Items[0].Selected = true;
                roster.Controls.Find("hp",true).OfType<TextBox>().Single().Text="77";
                Controls<Button>(roster).Single(b=>b.Text=="保存选中部队").PerformClick();
                Check(FrontNav.AgentU16(Units(doc,65535).Single(),6)==77,"roster commits only the chosen reserve");
            }
            catch (Exception ex) { rosterError=ex; }
            finally { dialog.Close(); }
        }));
        Controls<Button>(unit).Single(b=>b.Text=="离图增援名册…").PerformClick();
        if (rosterError!=null) throw new InvalidOperationException("roster interaction failed",rosterError);
        Check(canvas.SelectedCellIndex==1 && tabs.SelectedTab.Name=="unit" && hpBox.Text=="60","closing roster retains local inspector");
        canvas.Focus(); Keyboard(form,Keys.Control|Keys.C);
        copied=BtlFrontJson.Parse(clipboard[(clipboard.IndexOf('\n')+1)..],doc.Context);
        Check(FrontNav.AgentU16(Units(copied,1).Single(),2)==12,"map copy after roster preserves the stationed unit and its original coordinates");
        var category = Field<ComboBox>(palette,"_category");
        Check(!category.Items.Contains("按格队列"), "runtime queues are absent from the authoring palette");
        category.SelectedItem = "地块状态";
        Call(category,"OnSelectionChangeCommitted",EventArgs.Empty);
        var sampleView = Field<LayoutPageControl>(palette,"_view");
        Check(sampleView.Controls.Find("target_marker.choices",true).Length == 1
            && sampleView.Controls.Find("objective_value",true).Length == 0, "cell sample shows only the cell fields from the objectives tab");
        category.SelectedItem = "增援与撤离";
        Call(category,"OnSelectionChangeCommitted",EventArgs.Empty);
        sampleView = Field<LayoutPageControl>(palette,"_view");
        Check(sampleView.Controls.Find("evacuation.choices",true).Length == 1
            && sampleView.Controls.Find("cell_index",true).Length == 1, "cell sample retains point editing");
        category.SelectedItem = "部队";
        Call(category,"OnSelectionChangeCommitted",EventArgs.Empty);
        var sampleHp = Field<LayoutPageControl>(palette,"_view").Controls.Find("hp",true).OfType<TextBox>().Single();
        sampleHp.Text = "32";
        foreach (var (part, check) in Field<Dictionary<CellParts,CheckBox>>(palette,"_checks"))
            check.Checked = part == CellParts.Units;
        byte Hp(int i) => (byte)FrontNav.AgentU16(Units(doc,i)[0],6);
        brush.Checked = true;
        Mouse("OnMouseDown",2);
        Check(Hp(2)==32 && Hp(0)==80 && Units(doc,2).Count==2,"next stroke uses edited sample fields and its new mask");
        sampleHp.Text = "17";
        Check((bool)palette.GetType().GetMethod("CommitSampleInputs")!.Invoke(palette,null),"save edited sample");
        Mouse("OnMouseMove",3); Mouse("OnMouseUp",3);
        Check(Hp(3)==32 && Hp(2)==32,"a stroke holds one version of its sample");
        Click(3);
        Check(Hp(3)==17 && Hp(2)==32 && Hp(0)==80,"next stroke uses new HP without changing source or previous cells");
        Mouse("OnMouseDown",2); Keyboard(form,Keys.Escape);
        Check(!doc.Editing.IsGroupingHistory,"Escape ends stroke");
        Mouse("OnMouseMove",0);
        Check(Hp(0)==80,"no more paint after Escape");
        before = BtlFrontJson.CloneDocument(doc);
        Mouse("OnMouseDown",0); Mouse("OnMouseMove",3); Mouse("OnMouseUp",3);
        Check(Enumerable.Range(0,4).All(i=>Hp(i)==17) && canvas.SelectedCellIndex==3,"fast drag covers intermediate hexes");
        Call(form,"PerformUndoAction");
        Check(BtlFrontJson.ContentEquals(before,doc),"fast drag undoes as one stroke");
        brush.Checked = false;
        tabs.SelectedTab = tabs.TabPages["objectives"];
        var objectives = pages["objectives"];
        var limit = Controls<GroupBox>(objectives).Single(g => g.Text == "回合");
        var limitInput = Controls<NullableNumericUpDown>(limit).Single();
        canvas.Focus();
        limitInput.Text = "39";
        Click(0); Click(1);
        Check(objectives.HasPendingChanges && limitInput.Text == "39", "moving the cursor preserves an independent turn-limit draft");
        objectives.DiscardPendingChanges();
        VerifyTerrainGallery(form, palette, pages["terrain"], doc, root, render);
        VerifyCoastBrush(form, palette, pages["terrain"], Click);
        Console.WriteLine("Cell palette PASS: cursor, scoped drafts, overlapping units, palette editing, clipboard, drag history and independent roster.");
    }

    static void VerifyCoastBrush(MainEditorForm form, Form palette, LayoutPageControl terrain, Action<int> click)
    {
        const int sea = 0x0200, grass = 1 | (3 << 3), sand = 2 | (4 << 3);
        const int inland = 0x0100 | grass, coast = 0x9f00 | grass, other = 0x4100 | 3;
        var session = FrontSession.NewMap(3, 1, 0, 0, 3, 1, 20, 1, Field<ScriptHost>(form, "_stageHost").CreateSchemaContext());
        var doc = session.Document;
        var tiles = FrontNav.Tiles(doc);
        tiles.V[0] = (ushort)inland; tiles.V[1] = (ushort)coast; tiles.V[2] = (ushort)other;
        FrontNav.Attrs(doc).V.AddRange([FrontNav.NewAttr(4, 1, -5, 8), FrontNav.NewAttr(12, 2, 3, -4), FrontNav.NewAttr(22, 3, 7, 1)]);
        FrontNav.Agents(doc).V.Add(FrontNav.NewAgent(1, 1, 42, 101, 1, 0, 80, 100));
        typeof(MainEditorForm).GetField("_front", Private)!.SetValue(form, session);
        Call(form, "OnDocumentLoaded"); Call(form, "InitHistory");
        var expected = BtlFrontJson.CloneDocument(doc);
        void Expect(int cell, int word, string why)
        {
            FrontEdit.SetAt(FrontNav.Tiles(expected), cell, (ushort)word);
            Check(BtlFrontJson.ContentEquals(expected, doc), why);
        }
        var picker = Controls<TerrainPalettePanel>(terrain).Single(p => p.Target == PaletteTarget.Climate);
        var materials = EditorPaletteCatalog.Climate;
        var desert = materials.FirstOrDefault(i => i.T == 2 && i.Variant == 4) ?? new PaletteItem { T = 2, Variant = 4, Label = "沙漠" };
        var ocean = materials.FirstOrDefault(i => i.Sea == true) ?? new PaletteItem { Sea = true, Label = "开阔海" };
        var checks = Field<Dictionary<CellParts, CheckBox>>(palette, "_checks");
        var brush = Field<CheckBox>(form, "chkBrushMode");
        picker.SelectItem(desert, true);
        Check(checks[CellParts.Climate].Checked && !checks[CellParts.Sea].Checked, "fresh geology brush selects geology only");
        brush.Checked = true; click(1);
        int sandyCoast = (coast & ~0xff) | sand;
        Expect(1, sandyCoast, "painting desert on coastal water preserves water, layers, flags, units and inland grass");
        picker.SelectItem(ocean, true);
        Check(checks[CellParts.Sea].Checked && !checks[CellParts.Climate].Checked, "open sea selects water only");
        click(0);
        Expect(0, inland | sea, "adding water preserves the inland geology and variant");
        Call(form, "PerformUndoAction"); Expect(0, inland, "undo restores dry grass");

        var gallery = Controls<TerrainPalettePanel>(palette).Single(p => p.Target == PaletteTarget.Climate);
        Call(Controls<LinkLabel>(gallery).Single(), "OnClick", EventArgs.Empty);
        Check(checks[CellParts.Sea].Text.Contains("无水") && checks[CellParts.Sea].Checked, "clear water selects a dry water brush");
        click(1); Expect(1, sandyCoast & ~sea, "dry brush removes only the sea bit");
        Call(form, "PerformUndoAction"); Expect(1, sandyCoast, "undo restores the sandy coast");

        brush.Checked = false; click(1); Call(form, "PickCellSample");
        Check(Field<CellParts>(form, "_brushParts") == CellParts.Terrain && checks[CellParts.Sea].Checked, "whole terrain picks up coastal water");
        foreach (var (part, check) in checks) check.Checked = part == CellParts.Climate;
        var grassTile = materials.FirstOrDefault(i => i.T == 1 && i.Variant == 3) ?? new PaletteItem { T = 1, Variant = 3 };
        picker.SelectItem(grassTile, true);
        Check(Field<CellSample>(form, "_sample").HasContent(CellParts.Sea), "editing geology in a wet sample preserves its water");
        if (materials.Count != 0) Check(ReferenceEquals(picker.SelectedItem, grassTile), "wet sample shows the underlying brush material");
        brush.Checked = true; click(2);
        Expect(2, (other & ~0xff) | grass, "geology from a wet sample keeps a dry target dry");
        checks[CellParts.Sea].Checked = true; picker.SelectItem(desert, true); click(2);
        Expect(2, (other & ~0xff) | sand | sea, "both filters apply water and geology together");

        var flagsOnly = BtlFrontJson.CloneDocument(doc);
        CellSample.Capture(doc, 0).Apply(flagsOnly, 1, CellParts.Flags);
        Check((FrontNav.ToI64(FrontNav.Tiles(flagsOnly).V[1]) & 0x02ff) == (sea | sand), "other flags exclude both water and geology");
        var built = FrontToBtl.Build(doc);
        Check(built.Ok, "export coast BTL");
        var reopened = BtlToFront.FromBytes(built.Bytes, doc.Context);
        Check(reopened.Ok && TerrainEdits.Project(reopened.Document)[1].Terrain == sandyCoast, "sandy water survives BTL round trip");
        Console.WriteLine("Coast brush PASS: separate geology and sea, wet/dry samples, combined filters, undo and BTL roundtrip.");
    }

    static void VerifyTerrainGallery(MainEditorForm form, Form palette, LayoutPageControl terrain, BtlFrontDocument doc, string root, bool render)
    {
        var tabs = Field<TabControl>(form, "tabControlRight");
        tabs.SelectedTab = tabs.TabPages["terrain"];
        var gallery = Field<LayoutPageControl>(palette, "_gallery");
        terrain.ActivePaletteTarget = PaletteTarget.Main;
        Check(gallery.ActivePaletteTarget == PaletteTarget.Main, "the two material browsers follow the same layer");
        var main = Controls<TerrainPalettePanel>(terrain).Single(p => p.Target == PaletteTarget.Main);
        var item = EditorPaletteCatalog.Terrain.FirstOrDefault(i => i.TerrainId > 0)
            ?? new PaletteItem { TerrainId = 34, Variant = 2, Label = "测试贴图" };
        var before = BtlFrontJson.CloneDocument(doc);
        main.SelectItem(item, true);
        var sample = Field<CellSample>(form, "_sample");
        Check(FrontNav.AttrU8(TerrainEdits.Project(sample.Data)[0].Main, 0) == item.TerrainId
            && BtlFrontJson.ContentEquals(before, doc), "selecting a thumbnail changes the shared sample only");
        var category = Field<ComboBox>(palette, "_category");
        category.SelectedItem = "地形";
        Call(category, "OnSelectionChangeCommitted", EventArgs.Empty);
        var fields = Field<LayoutPageControl>(palette, "_view");
        Check(fields.Controls.Find("climate", true).Length == 1 && !Controls<TerrainPalettePanel>(fields).Any(),
            "sample terrain retains numeric controls with a single material gallery");

        var canvas = Field<EditorMapCanvas>(form, "mapCanvas");
        Check(canvas.TryGetCellCenter(3, out float x, out float y), "drop destination");
        var point = canvas.PointToScreen(new Point((int)x + canvas.AutoScrollPosition.X, (int)y + canvas.AutoScrollPosition.Y));
        var data = new DataObject();
        data.SetData(new PaletteDrag { Item = item, Target = main.Target, ApplyLayerOnly = main.DropAppliesLayer });
        Call(canvas, "OnDragDrop", new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.Copy));
        sample.Apply(before, 3, CellParts.Main);
        Check(canvas.SelectedCellIndex == 3, $"thumbnail drop places the cursor on 3, got {canvas.SelectedCellIndex}");
        Check(Field<CellParts>(form, "_brushParts") == CellParts.Units, "thumbnail drop retains the unit filter");
        var expected = FrontToBtl.Build(before);
        var dropped = FrontToBtl.Build(doc);
        Check(expected.Ok && dropped.Ok && expected.Bytes.SequenceEqual(dropped.Bytes),
            "only the dropped layer changes in the exported BTL, even with a unit filter");
        Call(Controls<LinkLabel>(main).Single(), "OnClick", EventArgs.Empty);
        Check(TerrainEdits.Project(doc)[3].Main == null && TerrainEdits.Project(sample.Data)[0].Main != null,
            "right-side clear edits the cursor cell only");
        if (render)
        {
            var tile = Controls<Control>(main).Single(c => ReferenceEquals(c.GetType().GetProperty("Item")?.GetValue(c), item));
            Call(tile, "OnDoubleClick", EventArgs.Empty);
            var reapplied = FrontToBtl.Build(doc);
            Check(reapplied.Ok && expected.Bytes.SequenceEqual(reapplied.Bytes), "double clicking the real thumbnail reapplies its layer");
        }
        var brush = Field<CheckBox>(form, "chkBrushMode");
        brush.Checked = true;
        Controls<Button>(terrain).Single(b => b.Text == "取消画笔").PerformClick();
        Check(!brush.Checked && main.SelectedItem == null && ReferenceEquals(sample, Field<CellSample>(form, "_sample")),
            "cancel puts down the material brush and retains the sample");
        var paletteTabs = Field<TabControl>(palette, "_tabs");
        paletteTabs.SelectedTab = paletteTabs.TabPages.Cast<TabPage>().Single(p => p.Text == "地形素材");
        Application.DoEvents();
        gallery.ActivePaletteTarget = PaletteTarget.Climate;
        Check(terrain.ActivePaletteTarget == PaletteTarget.Climate, "floating selection updates the right-side layer");
        if (render)
        {
            Check(EditorPaletteCatalog.Climate.Any(i => i.Thumb != null), "shipped climate thumbnails rendered");
            Call(form, "ClearTerrainBrush");
            form.Size = new Size(1320, 1280);
            var split = Field<SplitContainer>(form, "splitMain");
            split.SplitterDistance = split.ClientSize.Width - 510;
            Application.DoEvents();
            using var bitmap = new Bitmap(tabs.Width, tabs.Height);
            tabs.DrawToBitmap(bitmap, tabs.ClientRectangle);
            string output = Path.Combine(root, "artifacts", "xml-ui");
            Directory.CreateDirectory(output);
            bitmap.Save(Path.Combine(output, "terrain-restored.png"));
        }
    }

    static void VerifyCellTransfers(string root)
    {
        var doc = StageJson.LoadFile(Path.Combine(root,"src/BtldMapEditor/samples/stage10101.json"));
        var source = FrontNav.TableItems(FrontNav.Events(doc)).Single(e=>FrontNav.ScalarI64(e,0)==436);
        var fort = FrontNav.Child(source,4);
        Check(fort!=null && FrontNav.Child(source,3)!=null,"mixed building and fort sample");
        var full = CellSample.Capture(doc,436);
        Check(full.HasContent(CellParts.Buildings) && full.HasContent(CellParts.Forts) && full.HasContent(CellParts.Units),
            "whole-cell pick includes all overlapping categories");
        var empty = CellSample.Empty(doc.Context);
        empty.Apply(doc,436,CellParts.Buildings);
        Check(FrontNav.Child(source,3)==null && ReferenceEquals(FrontNav.Child(source,4),fort)
            && FrontNav.ScalarI64(fort,0)==2 && FrontNav.ScalarI64N(source,1)==0,"empty building clears only that component and retains explicit zero");
        var bytes = FrontToBtl.Build(doc); Check(bytes.Ok,"export edited original sample");
        var reopened=BtlToFront.FromBytes(bytes.Bytes,doc.Context);
        var saved=FrontNav.TableItems(FrontNav.Events(reopened.Document)).Single(e=>FrontNav.ScalarI64(e,0)==436);
        Check(reopened.Ok && FrontNav.Child(saved,3)==null && FrontNav.ScalarI64(FrontNav.Child(saved,4),0)==2,"mixed event survives BTL round trip");
        var local=FrontSession.NewMap(3,1,0,0,3,1,20,1,strategic:true).Document;
        var strategy=new StrategicMap(local); strategy.Add(0); strategy.Assign([1],0); strategy.SetLabel(1,true);
        var state=FrontNav.Triggers(local);
        FrontEdit.EnsureVec(state,1,"i16").V.Add((short)-2);
        var point=BtlFrontJson.NewTable(); FrontEdit.SetScalar(point,0,"i16",(short)1); FrontEdit.SetScalar(point,2,"bool",false);
        FrontEdit.EnsureVec(FrontEdit.EnsureTable(local.Root,3),1,"table").V.Add(point);
        var queue=FrontEdit.CloneTable(point); FrontEdit.EnsureVec(FrontEdit.EnsureTable(local.Root,8),0,"table").V.Add(queue);
        var a=FrontNav.NewAgent(1,1,21,101,1,0,45,70);
        var b=FrontNav.NewAgent(1,1,22,102,1,0,56,80);
        FrontEdit.SetScalar(a,98,"u32",12345u);
        FrontEdit.SetScalar(FrontEdit.EnsureTable(a,3),5,"u16",(ushort)22);
        FrontNav.Agents(local).V.AddRange([a,b]);
        FrontEdit.SetAt(FrontNav.Tiles(local),1,(ushort)0x1802);
        FrontEdit.SetAt(FrontNav.Tiles(local),2,(ushort)0x8405);
        var attrs=FrontNav.Attrs(local);
        attrs.V.AddRange([FrontNav.NewAttr(4,3,-5,6),FrontNav.NewAttr(8,7,9,-8),FrontNav.NewAttr(17,2,-9,0),FrontNav.NewAttr(99,1,0,0)]);
        var picked=CellSample.Capture(local,1);
        picked.Apply(local,2,CellParts.Main);
        var cell=TerrainEdits.Project(local)[2];
        Check(cell.Terrain==0x8c05 && cell.Secondary==null && FrontNav.AttrU8(cell.Decor,0)==17
            && FrontNav.AttrI8(cell.Main,2)==-5 && FrontNav.AttrU8((BtlStruct)attrs.V[^1],0)==99,"partial terrain preserves flags, other layers and unmapped tail");
        picked.Apply(local,2,CellParts.Decor);
        cell=TerrainEdits.Project(local)[2];
        Check(cell.Terrain==0x8805 && cell.Decor==null && FrontNav.AttrU8(cell.Main,0)==4,"empty selected decoration clears exactly its own layer");
        picked.Apply(local,2,CellParts.Units|CellParts.Points|CellParts.Province|CellParts.Queues);
        var us=Units(local,2);
        Check(us.Count==2 && FrontNav.AgentU16(us[0],2)!=21 && FrontNav.AgentU16(us[0],2)!=FrontNav.AgentU16(us[1],2)
            && FrontNav.ScalarI64(FrontNav.Child(us[0],3),5)==FrontNav.AgentU16(us[1],2)
            && FrontNav.ScalarI64(us[0],98)==12345,"new UIDs, full records and intra-sample reference");
        Check(FrontNav.ChildVec(state,1).V.Contains((short)-3) && strategy.At(2)==0 && strategy.HasLabel(2)
            && FrontNav.TableItems(FrontNav.ReinforcePoints(local)).Any(p=>FrontNav.ScalarI64(p,0)==2 && Equals(FrontNav.ScalarV(p,2),false))
            && ((BtlVector)((BtlTable)local.Root.F[8]).F[0]).V.Count==2,"position-bound metadata remapped");
        var clean=CellSample.Empty(local.Context); clean.Apply(local,2,CellParts.Points|CellParts.Province|CellParts.Units|CellParts.Queues);
        Check(!Units(local,2).Any() && Units(local,1).Count==2 && !strategy.HasLabel(2) && strategy.At(2)==-1
            && !FrontNav.ChildVec(state,1).V.Contains((short)-3) && FrontNav.ReinforcePoints(local).V.Count==1,"empty enabled categories erase only the target cell");
    }
}
