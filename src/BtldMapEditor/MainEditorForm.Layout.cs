using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor
{
    public partial class MainEditorForm
    {
        readonly Dictionary<string, LayoutPageControl> _editorPages = new(StringComparer.Ordinal);
        ScriptHost _stageHost;
        LayoutBundle _layoutBundle;
        readonly HashSet<string> _staleEditorPages = new(StringComparer.Ordinal);
        string ActivePageId => tabControlRight.SelectedTab?.Name;
        static readonly HashSet<string> NativeHandlers = new(StringComparer.Ordinal)
        {
            "clear_brush", "random_variant", "random_offset", "global_random_variant", "global_random_offset", "create_map",
            "province_brush", "province_erase", "toggle_selected_province_brush", "open_province_building", "open_roster"
        };

        // 先完整创建新布局，再替换；热加载失败时保留当前 XML 页面，不创建旧 UI。
        void InstallEditorLayout()
        {
            EndMapGesture();
            if (_paletteWindow?.CommitSampleInputs() == false) return;
            if (!ResolvePendingDrafts("重新加载布局")) return;
            var result = LayoutLoader.Load(FindLayoutDir("EditorLayout"), FindLayoutDir("EditorLayout.user"));
            if (!result.Ok) { ShowLayoutErrors(result.Errors); return; }
            var host = new ScriptHost();
            var pages = new Dictionary<string, LayoutPageControl>(StringComparer.Ordinal);
            var tabs = new List<TabPage>();
            var settings = new List<TabPage>();
            var errors = new List<string>();
            try
            {
                host.ConfigureFields(result.Bundle.Fields);
                foreach (var script in result.Bundle.Scripts)
                {
                    try { host.Execute(script.Text, script.Name); }
                    catch (Exception ex) { throw new InvalidDataException(script.Path + "：" + ex.GetBaseException().Message, ex); }
                }
                var context=host.CreateSchemaContext(Doc?.Context); // 全部声明完成后再校验字段，失败保留旧布局和解释。
                foreach(var tab in result.Bundle.Tabs)
                    if(tab.Page!=null)host.Fields.Bind(tab.Page,Doc?.Context??context);
                if (HasDoc) host.Load(Doc);
                foreach (var tab in result.Bundle.Tabs)
                {
                    if (tab.Builtin || tab.Page == null)
                        throw new InvalidDataException("页面必须使用 XML page，不能使用旧 builtin 页面：" + tab.Id);
                    foreach (var command in tab.Page.Sections.SelectMany(s => s.Commands))
                        if (!string.IsNullOrEmpty(command.Handler) && !NativeHandlers.Contains(command.Handler))
                            throw new InvalidDataException("未知界面动作：" + command.Handler);
                    LayoutLoader.MarkMissingActions(tab.Page, host.CanRun, host.CanGet);
                    if (tab.Placement is "dialog" or "palette") continue;
                    var view = new LayoutPageControl(tab.Page, host, OnXmlCommitted, RunNativeCommand);
                    if (_strictLayout) view.ErrorOccurred += ex => throw new InvalidOperationException("XML UI 操作失败", ex);
                    pages.Add(tab.Id, view);
                    var page = new TabPage(tab.Title) { Name = tab.Id, AutoScroll = true, Padding = new Padding(6) };
                    page.Controls.Add(view);
                    (tab.Placement == "settings" ? settings : tabs).Add(page);
                }
            }
            catch (Exception ex)
            {
                foreach (var tab in tabs.Concat(settings)) tab.Dispose();
                errors.Add(ex.GetBaseException().Message);
                ShowLayoutErrors(errors);
                return;
            }

            string selected = ActivePageId;
            CloseLayoutWindows();
            tabControlRight.SuspendLayout();
            var oldTabs = tabControlRight.TabPages.Cast<TabPage>().ToArray();
            tabControlRight.TabPages.Clear();
            _editorPages.Clear();
            _stageHost = host;
            _layoutBundle = result.Bundle;
            foreach (var pair in pages) _editorPages.Add(pair.Key, pair.Value);
            tabControlRight.TabPages.AddRange(tabs.ToArray());
            foreach (var tab in oldTabs) tab.Dispose();
            tabControlRight.SelectedTab = tabs.Find(t => t.Name == selected) ?? tabs.FirstOrDefault();
            tabControlRight.ResumeLayout(true);
            if (pages.TryGetValue("terrain", out var terrain))
            {
                terrain.ActivePaletteTarget = _offsetLayer;
                terrain.PaletteTargetChanged += SetTerrainLayer;
                terrain.PaletteSelected += ChooseMaterial;
                terrain.PaletteActivated += (item, layer) => ApplyTerrainMaterial(CursorCell, item, layer);
                terrain.PaletteClearRequested += layer => ApplyTerrainMaterial(CursorCell, null, layer);
                RefreshTerrainBrush();
            }
            InstallSettingsPages(settings);
            RebuildToolsMenu();
            RefreshEditorPages();
        }

        void RefreshEditorPages()
        {
            if (!HasDoc) return;
            _stageHost.Load(Doc);
            foreach (var id in _editorPages.Keys) _staleEditorPages.Add(id);
            RefreshActiveEditorPage();
        }

        void RefreshActiveEditorPage()
        {
            if (mapCanvas.ProvinceBrushAnchor is int anchor && (ActivePageId != "territory" || !CanPaintProvince(anchor)))
                StopProvinceBrush();
            mapCanvas.HighlightSelectedProvince = ActivePageId == "territory";
            mapCanvas.ShowProvinces = ActivePageId == "territory" || chkBrushMode.Checked && (_brushParts & CellParts.Province) != 0
                || _settingsWindow?.Visible == true && _settingsTabs.SelectedTab?.Name == "strategy";
            RefreshPage(ActivePageId);
            if (_settingsWindow?.Visible == true) RefreshPage(_settingsTabs.SelectedTab?.Name);
        }

        void RefreshPage(string id)
        {
            if (!HasDoc || id == null || !_editorPages.TryGetValue(id, out var page)) return;
            if (id == "territory")
            {
                page.ProvinceScenarioFile = _loadedFilePath;
                page.ShowProvinceBrush(mapCanvas.ProvinceBrushAnchor.HasValue);
            }
            if (_staleEditorPages.Remove(id))
            {
                page.FollowMapCursor(CursorCell, refresh: page.HasPendingChanges);
                page.Reload(Doc);
            }
            else page.FollowMapCursor(CursorCell);
            if (id == "terrain")
                page.HighlightPalettes(CursorCell >= 0 && CursorCell < mapCanvas.Cells.Count ? mapCanvas.Cells[CursorCell] : null);
        }

        void OnXmlCommitted()
        {
            RefreshAfterEdit();
        }

        bool RunEdit(string action, ScriptArgs args)
        {
            if (!HasDoc || !(_front?.CanExport ?? false) || _stageHost == null) return false;
            if (!ResolvePendingDrafts("执行地图操作")) return false;
            if (!_stageHost.CanRun(action))
            {
                ShowLayoutErrors(new List<string> { "没有可用的脚本动作：" + action });
                return false;
            }
            _stageHost.Load(Doc);
            try { _stageHost.Run(action, args ?? new ScriptArgs()); }
            catch (Exception ex)
            {
                RefreshAfterEdit();
                ShowLayoutErrors(new List<string> { action + "：" + ex.GetBaseException().Message });
                return false;
            }
            RefreshAfterEdit(refreshPages: false);
            return true;
        }

        void RunNativeCommand(string name, ScriptArgs args)
        {
            switch (name)
            {
                case "toggle_selected_province_brush": ToggleSelectedProvinceBrush(args.CellIndex); break;
                case "open_province_building": OpenProvinceBuilding(args); break;
                case "province_brush": SelectProvinceBrush(args.Index); break;
                case "province_erase": SelectProvinceBrush(null, erase: true); break;
                case "open_roster": OpenRoster(); break;
                case "clear_brush":
                    EndMapGesture();
                    chkBrushMode.Checked = false;
                    if (_editorPages.TryGetValue("terrain", out var terrain))
                    {
                        terrain.ClearPaletteSelection();
                        if (_sample != null) terrain.SetText("brush", "画笔已取消。按 B 可继续使用调色板中的样本。");
                    }
                    statusLabel.Text = "画笔已关闭";
                    break;
                case "random_variant": PerformRandomVariantAction(); break;
                case "random_offset": PerformRandomOffsetAction(); break;
                case "global_random_variant": PerformGlobalRandomVariantAction(); break;
                case "global_random_offset": PerformGlobalRandomOffsetAction(); break;
                default: throw new InvalidOperationException("未知界面动作：" + name);
            }
        }

        void ReloadLayoutClick(object sender, EventArgs e) => InstallEditorLayout();

        void NewMapClick(object sender, EventArgs e)
        {
            var tab = _layoutBundle?.Tabs.Find(t => t.Id == "newMap" && t.Placement == "dialog");
            if (tab?.Page == null) { ShowLayoutErrors(new List<string> { "布局中缺少 newMap 对话框" }); return; }
            using var dialog = new Form { Text = tab.Title, Size = new Size(460, 550), StartPosition = FormStartPosition.CenterParent,
                AutoScroll = true, MinimizeBox = false, MaximizeBox = false };
            var host = new ScriptHost();
            host.Load(new BtlFrontDocument { Root = BtlFrontJson.NewTable() });
            var view = new LayoutPageControl(tab.Page, host, null, (name, args) =>
            {
                if (name != "create_map") throw new InvalidOperationException("新建窗口只支持 create_map");
                ushort Number(string key) => Convert.ToUInt16(args.Input[key] ?? throw new InvalidDataException("请填写 " + key));
                ushort w = Number("width"), h = Number("height"), lm = Number("left"), tm = Number("top");
                ushort pw = Number("play_width"), ph = Number("play_height");
                ushort version = Number("version");
                if (w == 0 || h == 0 || w > 500 || h > 500 || lm + pw > w || tm + ph > h || pw == 0 || ph == 0)
                    throw new InvalidDataException("地图尺寸和可游玩区域不匹配");
                if (version == BtlCore.Fb.WideCellBtl.Version && (long)w * h > BtlCore.Fb.WideCellBtl.MaxCells)
                    throw new InvalidDataException("电脑版扩容关卡最多 65535 格。");
                bool strategic = args.Input.TryGetValue("strategic", out var mode) && mode is true;
                if (!CreateNewMap(w, h, lm, tm, pw, ph, Number("round_limit"), version, strategic)) return;
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            });
            dialog.Controls.Add(view);
            view.Reload(host.Document);
            dialog.ShowDialog(this);
        }

        static Dictionary<string, object> EditInput(params (string Key, object Value)[] pairs) => pairs.ToDictionary(p => p.Key, p => p.Value);

        static string FindLayoutDir(string name)
        {
            string bundled = Path.Combine(AppContext.BaseDirectory, name);
            if (string.IsNullOrEmpty(GameSettings.ExternalDataDir) && Directory.Exists(bundled)) return bundled;
            string game = GameSettings.GetGameDataRoot();
            if (!string.IsNullOrEmpty(game))
            {
                string sibling = Path.GetFullPath(Path.Combine(game, "..", name));
                if (Directory.Exists(sibling)) return sibling;
            }
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, name);
                if (Directory.Exists(candidate)) return candidate;
            }
            return Path.Combine(AppContext.BaseDirectory, name);
        }

        void ShowLayoutErrors(List<string> errors)
        {
            if (_strictLayout && errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            if (errors.Count > 0) MessageBox.Show(string.Join("\n", errors), "布局问题", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
