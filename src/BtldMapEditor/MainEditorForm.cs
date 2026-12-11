using System.Text.Json;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor
{
    // WinForms 只负责窗口、菜单和地图容器；编辑页全部由 EditorLayout XML 创建。
    public partial class MainEditorForm : Form
    {
        BtlFrontDocument Doc => _front?.Document;
        bool HasDoc => Doc?.Root != null;
        FrontSession _front;
        string _loadedFilePath;
        int CursorCell => mapCanvas?.SelectedCellIndex ?? -1;
        bool _openingFile;
        List<MapCell> _preparedCells;
        BtlFrontDocument _preparedHistory;
        long _preparedHistoryBytes;
        bool _isUndoRedoAction;
        readonly bool _strictLayout;
        MenuStrip menuStrip;
        ToolStripMenuItem fileMenu, newMapItem, openItem, exportItem, exitItem;
        StatusStrip statusStrip;
        ToolStripStatusLabel statusLabel;
        SplitContainer splitMain;
        EditorMapCanvas mapCanvas;
        TabControl tabControlLeft, tabControlRight;
        FrontRegistryViewer fbRegistryViewer;
        JsonViewer txtJsonEditor;
        bool _registryEdited, _suppressRegistryHistory;
        ComboBox cbRenderMode, cbVisualStyle;
        CheckBox chkBrushMode;
        bool _terrainOffsetDragging;

        public MainEditorForm() : this(false) { }

        public MainEditorForm(bool strictLayout)
        {
            _strictLayout = strictLayout;
            Text = "BTLD 关卡与地图逻辑编辑器 - GG3 Mod Tools";
            Size = new Size(1280, 800);
            MinimumSize = new Size(1050, 650);
            StartPosition = FormStartPosition.CenterScreen;
            InitializeComponent();
            UpdateSaveButtonState();
        }

        private void InitializeComponent()

        {

            // 菜单栏

            menuStrip = new MenuStrip();

            fileMenu = new ToolStripMenuItem("文件");

            newMapItem = new ToolStripMenuItem("新建关卡地图...", null, NewMapClick);

            openItem = new ToolStripMenuItem("打开...", null, OpenFileClick);

            exportItem = new ToolStripMenuItem("导出为...", null, ExportAsClick);

            exitItem = new ToolStripMenuItem("退出", null, (s, e) => Close());

            fileMenu.DropDownItems.Add(newMapItem);
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(openItem);
            fileMenu.DropDownItems.Add(exportItem);
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(new ToolStripMenuItem("重新加载布局", null, ReloadLayoutClick));
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(exitItem);

            menuStrip.Items.Add(fileMenu);

            Controls.Add(menuStrip);

            // 状态栏

            statusStrip = new StatusStrip();

            statusLabel = new ToolStripStatusLabel("未加载文件") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

            statusStrip.Items.Add(statusLabel);
            var mapBackend = new ToolStripStatusLabel { Visible = false };
            statusStrip.Items.Add(mapBackend);

            Controls.Add(statusStrip);

            // 分割视口

            splitMain = new SplitContainer();

            splitMain.Dock = DockStyle.Fill;

            splitMain.SplitterWidth = 5;

            splitMain.SplitterDistance = 800;

            Controls.Add(splitMain);

            splitMain.Size = ClientSize;
            splitMain.FixedPanel = FixedPanel.Panel2;
            splitMain.Panel1MinSize = 300;
            splitMain.Panel2MinSize = 460;
            splitMain.SplitterDistance = Math.Max(300, ClientSize.Width - 500);

            splitMain.BringToFront();

            menuStrip.SendToBack();

            statusStrip.SendToBack();

            // 左侧 Tab 容器

            tabControlLeft = new TabControl();

            tabControlLeft.Dock = DockStyle.Fill;

            splitMain.Panel1.Controls.Add(tabControlLeft);

            // Tab 1: 六边形地图模式

            TabPage tabMapMode = new TabPage("六边形地图模式");

            tabMapMode.Padding = new Padding(3);

            tabControlLeft.TabPages.Add(tabMapMode);

            Panel pnlLeft = new Panel();

            pnlLeft.Dock = DockStyle.Fill;

            tabMapMode.Controls.Add(pnlLeft);

            // 工具栏

            FlowLayoutPanel pnlToolbar = new FlowLayoutPanel

            {

                Dock = DockStyle.Top,

                Height = 35,

                BackColor = Color.FromArgb(226, 232, 240),

                FlowDirection = FlowDirection.LeftToRight,

                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,

                Padding = new Padding(10, 4, 10, 4)

            };

            pnlLeft.Controls.Add(pnlToolbar);

            Label lblRenderMode = new Label { Text = "图层:", AutoSize = true, Margin = new Padding(0, 6, 5, 0) };

            cbRenderMode = new ComboBox { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 12, 0) };

            cbRenderMode.Items.AddRange(Enum.GetNames(typeof(MapRenderMode)));

            cbRenderMode.SelectedIndex = 0;

            cbRenderMode.SelectedIndexChanged += (s, e) =>

            {

                if (mapCanvas != null)

                {

                    mapCanvas.RenderMode = (MapRenderMode)Enum.Parse(typeof(MapRenderMode), cbRenderMode.SelectedItem.ToString());
                    mapCanvas.Focus();
                }

            };

            Label lblVisualStyle = new Label { Text = "外观:", AutoSize = true, Margin = new Padding(0, 6, 5, 0) };
            cbVisualStyle = new ComboBox { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 15, 0) };
            cbVisualStyle.Items.Add("简笔六边形");
            cbVisualStyle.Items.Add("游戏贴图");
            cbVisualStyle.SelectedIndex = 0;
            cbVisualStyle.SelectedIndexChanged += (s, e) =>
            {
                if (mapCanvas == null) return;
                mapCanvas.VisualStyle = cbVisualStyle.SelectedIndex == 1 ? MapVisualStyle.Sprite : MapVisualStyle.Sketch;
                if (mapCanvas.VisualStyle == MapVisualStyle.Sprite && !string.IsNullOrEmpty(mapCanvas.SpriteLoadError))
                    statusLabel.Text = "贴图模式：" + mapCanvas.SpriteLoadError;
                mapCanvas.Focus();
            };

            CheckBox chkShowIds = new CheckBox { Name = "show_cell_ids", Text = "显示地块ID", AutoSize = true, Checked = true, Margin = new Padding(0, 4, 15, 0) };
            chkShowIds.CheckedChanged += (s, e) =>
            {
                if (mapCanvas != null) mapCanvas.ShowCellIds = chkShowIds.Checked;
            };

            CheckBox chkShowCoords = new CheckBox { Text = "显示地块坐标", AutoSize = true, Checked = false, Margin = new Padding(0, 4, 15, 0) };

            chkShowCoords.CheckedChanged += (s, e) =>

            {

                if (mapCanvas != null)

                {

                    mapCanvas.ShowCellCoordinates = chkShowCoords.Checked;

                }

            };

            CheckBox chkShowOffsets = new CheckBox { Text = "显示贴图偏移", AutoSize = true, Checked = false, Margin = new Padding(0, 4, 15, 0) };

            chkShowOffsets.CheckedChanged += (s, e) =>

            {

                if (mapCanvas != null)

                {

                    mapCanvas.ShowCellOffsets = chkShowOffsets.Checked;

                }

            };

            chkBrushMode = new CheckBox { Text = "画笔工具 (B)", AutoSize = true, AutoCheck = false, Checked = false, Margin = new Padding(0, 4, 15, 0) };
            chkBrushMode.Click += (_, _) => ToggleMapBrush();

            chkBrushMode.CheckedChanged += (s, e) =>

            {

                if (mapCanvas != null)

                {

                    if (!chkBrushMode.Checked && mapCanvas.ProvinceBrushAnchor.HasValue)
                    {
                        EndMapGesture();
                        mapCanvas.ProvinceBrushAnchor = null;
                    }
                    mapCanvas.BrushMode = chkBrushMode.Checked;
                    RefreshTerrainBrush();
                    RefreshActiveEditorPage();

                    statusLabel.Text = mapCanvas.ProvinceBrushAnchor is int anchor ? $"省份笔刷 · {anchor}，按住左键绘制，按 B 结束"
                        : chkBrushMode.Checked ? "按住左键刷写调色板中勾选的内容" : "画笔工具已关闭";

                }

            };

            pnlToolbar.Controls.Add(lblRenderMode);

            pnlToolbar.Controls.Add(cbRenderMode);

            pnlToolbar.Controls.Add(lblVisualStyle);
            pnlToolbar.Controls.Add(cbVisualStyle);

            pnlToolbar.Controls.Add(chkShowIds);
            pnlToolbar.Controls.Add(chkShowCoords);

            pnlToolbar.Controls.Add(chkShowOffsets);

            pnlToolbar.Controls.Add(chkBrushMode);

            AddMapTools(pnlToolbar);

            // 画布

            mapCanvas = new EditorMapCanvas();
            mapCanvas.RenderingBackendChanged += backend =>
            {
                mapBackend.Text = backend;
                mapBackend.Visible = backend != null;
            };

            mapCanvas.Dock = DockStyle.Fill;

            mapCanvas.CellSelected += CellSelectedClick;

            mapCanvas.CellDoubleClicked += CellDoubleClickedClick;

            mapCanvas.PaintCellRequested += PaintCell;
            mapCanvas.MapMouseDown += MapCanvasMouseDown;
            mapCanvas.MapMouseMove += MapCanvasMouseMove;
            mapCanvas.MapMouseUp += MapCanvasMouseUp;
            mapCanvas.AllowDrop = true;
            mapCanvas.DragEnter += MapCanvasPaletteDragEnter;
            mapCanvas.DragOver += MapCanvasPaletteDragOver;
            mapCanvas.DragDrop += MapCanvasPaletteDragDrop;
            mapCanvas.DragLeave += (s, e) => { mapCanvas.DropPreviewIndex = -1; };
            mapCanvas.EditGestureStarted += BeginMapGesture;
            mapCanvas.EditGestureEnded += EndMapGesture;
            Deactivate += (_, _) => EndMapGesture();
            FormClosed += (_, _) => EndMapGesture();

            pnlLeft.Controls.Add(mapCanvas);

            mapCanvas.BringToFront();

            // Tab 2: JSON 展示模式 (代码保留，默认隐藏)
            TabPage tabJsonMode = new TabPage("JSON 展示模式");
            tabJsonMode.Padding = new Padding(5);
            // tabControlLeft.TabPages.Add(tabJsonMode); // 隐藏 JSON 展示模式 Tab

            txtJsonEditor = new JsonViewer
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Both,
                Font = new Font("Consolas", 10f),
                WordWrap = false,
                HideSelection = false
            };
            tabJsonMode.Controls.Add(txtJsonEditor);

            // Tab 2: 原始字节解释与工作文档分别查看。
            TabPage tabFbRegistryMode = new TabPage("注册表模式");
            tabFbRegistryMode.Padding = new Padding(2);
            fbRegistryViewer = new FrontRegistryViewer { Dock = DockStyle.Fill };
            fbRegistryViewer.DataChanged += (s, e) =>
            {
                if (_front == null) return;
                _registryEdited = true;
                _suppressRegistryHistory = true;
                try
                {
                    OnDocumentLoaded();
                }
                finally
                {
                    _suppressRegistryHistory = false;
                }
            };
            fbRegistryViewer.UndoRequested += () => PerformUndoAction();
            fbRegistryViewer.RedoRequested += () => PerformRedoAction();
            tabFbRegistryMode.Controls.Add(fbRegistryViewer);
            tabControlLeft.TabPages.Add(tabFbRegistryMode);

            TabPage _lastSelectedTab = null;

            // 提前拦截 Tab 切页事件（在原生控件擦除背景画板前冻结屏幕，防止切页白屏/闪烁）
            tabControlLeft.Selecting += (s, e) =>
            {
                if (!ResolvePendingDrafts("切换编辑模式")) { e.Cancel = true; return; }
                SuspendDrawing(this);
            };

            // 左侧 Tab 只切换文档投影；修改在各自操作入口提交。
            tabControlLeft.SelectedIndexChanged += (s, e) =>
            {
                try
                {
                    // 1. 从注册表切出：提交内联编辑；若改过则再投影一次（DataChanged 多半已刷过）
                    if (_lastSelectedTab == tabFbRegistryMode && tabControlLeft.SelectedTab != tabFbRegistryMode)
                    {
                        if (fbRegistryViewer != null)
                        {
                            fbRegistryViewer.CommitInlineEdit();
                            if (_registryEdited && _front != null)
                            {
                                OnDocumentLoaded();
                            }
                            _registryEdited = false;
                        }
                    }

                    // 2. 切入查看不触发 SyncGrid；原文件视图独立于地图投影和历史。
                    if (tabControlLeft.SelectedTab == tabFbRegistryMode)
                    {
                        splitMain.Panel2Collapsed = true;
                        if (_front?.Document != null)
                            fbRegistryViewer.LoadSession(_front, collapseAll: false);
                        _registryEdited = false;
                    }
                    else
                    {
                        splitMain.Panel2Collapsed = false;
                        if (tabControlLeft.SelectedTab == tabJsonMode)
                        {
                            RefreshJsonEditor();
                        }
                    }
                }
                finally
                {
                    _lastSelectedTab = tabControlLeft.SelectedTab;
                    ResumeDrawing(this);
                }
            };

            // 多行按钮页签在切换选中项时保持行顺序。
            tabControlRight = new TabControl
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                Appearance = TabAppearance.FlatButtons
            };
            tabControlRight.SelectedIndexChanged += (_, _) => RefreshActiveEditorPage();
            splitMain.Panel2.Controls.Add(tabControlRight);
            InstallEditorLayout();
        }

        private async void OpenFileClick(object sender, EventArgs e)
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "打开关卡或战局存档",
                Filter =
                    "关卡与存档 (*.btl;*.json;*.sav)|*.btl;*.json;*.sav|" +
                    "BTL (*.btl)|*.btl|" +
                    "JSON (*.json)|*.json|" +
                    "战局存档 (*.sav)|*.sav|" +
                    "所有文件 (*.*)|*.*"
            })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                await OpenPath(ofd.FileName);
            }
        }

        async Task OpenPath(string path)
        {
            EndMapGesture();
            if (_openingFile) return;
            if (!CanLeaveDocument("打开其他关卡")) return;
            _openingFile = true;
            try
            {
                UseWaitCursor = true;
                menuStrip.Enabled = false;
                splitMain.Enabled = false;
                SetAuxiliaryEditing(false);
                statusLabel.Text = "正在读取关卡并准备地图：" + Path.GetFileName(path);
                var context = _stageHost?.CreateSchemaContext() ?? SoftSchema.DefaultContext;
                var loaded = await Task.Run(() =>
                {
                    var session = IsBtlFile(path) ? FrontSession.FromBtl(path, context)
                        : IsSaveFile(path) ? FrontSession.FromSave(path, context)
                        : IsJsonFile(path) ? FrontSession.FromJsonFile(path, context)
                        : throw new InvalidDataException("无法识别后缀。请使用 .btl、.json 或 .sav");
                    var cells = session.CanExport ? FrontNav.RebuildCells(session.Document) : new List<MapCell>();
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    var history = session.CanExport ? BtlFrontJson.CloneDocument(session.Document) : null;
                    return (Session: session, Cells: cells, History: history,
                        HistoryBytes: GC.GetAllocatedBytesForCurrentThread() - allocated);
                });
                if (IsDisposed) return;
                _front = loaded.Session;
                _preparedCells = loaded.Cells;
                _preparedHistory = loaded.History;
                _preparedHistoryBytes = loaded.HistoryBytes;

                _loadedFilePath = path;
                TrackDocument();
                statusLabel.Text = $"已打开 ({_front.OpenedKind}): {Path.GetFileName(path)}" +
                    (_front.CanExport ? "" : $" · 只读：存在未解析数据（诊断 {_front.Issues.Count} 条）");
                OnDocumentLoaded();
                InitHistory();
                if (!_front.CanExport)
                    foreach (TabPage page in tabControlLeft.TabPages)
                        if (page.Text == "注册表模式") tabControlLeft.SelectedTab = page;
            }
            catch (Exception ex)
            {
                if (!IsDisposed) MessageBox.Show($"打开失败:\n{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _openingFile = false;
                _preparedCells = null;
                _preparedHistory = null;
                if (!IsDisposed)
                {
                    UseWaitCursor = false;
                    menuStrip.Enabled = true;
                    splitMain.Enabled = true;
                    SetAuxiliaryEditing(HasDoc && _front.CanExport);
                }
            }
        }

        static bool IsBtlFile(string path) =>
            !string.IsNullOrEmpty(path)
            && path.EndsWith(".btl", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith(".btlf", StringComparison.OrdinalIgnoreCase);

        static bool IsJsonFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsSaveFile(string path) => string.Equals(Path.GetExtension(path), ".sav", StringComparison.OrdinalIgnoreCase);

        void ApplyBtlFile(string path)
        {
            EndMapGesture();
            _front = FrontSession.FromBtl(path, _stageHost?.CreateSchemaContext());
            _loadedFilePath = path;
            TrackDocument();
        }

        void ApplyJsonFile(string path)
        {
            EndMapGesture();
            _front = FrontSession.FromJsonFile(path, _stageHost?.CreateSchemaContext());
            _loadedFilePath = path;
            TrackDocument();
        }

        void ApplyFrontJson(string json)
        {
            EndMapGesture();
            _front = FrontSession.FromJson(json, _stageHost?.CreateSchemaContext());
            TrackDocument();
        }

        string SnapshotFrontJson()
        {
            if (!HasDoc) return null;
            return _front.ToJson();
        }

        void SaveBtlFile(string path, bool wideCells = false)
        {
            if (!HasDoc)
                throw new InvalidOperationException("没有可导出的关卡数据");
            _front.EnsureCanExport();
            _front.SaveBtl(path, wideCells);
            MarkExported();
        }

        void SaveSavFile(string path, BattleSave envelope)
        {
            _front.SaveSav(path, envelope);
            MarkExported();
        }

        private void UpdateSaveButtonState()
        {
            if (exportItem != null)
                exportItem.Enabled = HasDoc && (_front?.CanExport ?? false);
            if (_toolsMenu != null)
                foreach (ToolStripItem item in _toolsMenu.DropDownItems) item.Enabled = HasDoc && (_front?.CanExport ?? false) && item.Tag is ScriptTool;
            if (mapCanvas != null) mapCanvas.Enabled = _front?.CanExport ?? true;
            if (tabControlRight != null) tabControlRight.Enabled = _front?.CanExport ?? true;
            SetAuxiliaryEditing(!_openingFile && HasDoc && _front.CanExport);
        }

        void RefreshRegistryViewIfVisible()
        {
            if (fbRegistryViewer == null || _front?.Document == null) return;
            // 注册表内联编辑触发的 Reproject：树已就地更新，不要整树重建
            if (_suppressRegistryHistory) return;
            fbRegistryViewer.NotifyExternalDataChanged();
            if (tabControlLeft?.SelectedTab?.Text != "注册表模式") return;
            fbRegistryViewer.LoadSession(_front, collapseAll: false);
        }

        private void InitHistory()
        {
            if (HasDoc) _front.Editing.ResetHistory(_preparedHistory, _preparedHistoryBytes);
            _preparedHistory = null;
        }

        IDisposable _mapGesture;

        void BeginMapGesture()
        {
            if (!HasDoc || !_front.CanExport) return;
            if (_mapGesture != null) EndMapGesture();
            _terrainOffsetDragging = false;
            _strokeSample = null;
            _mapGesture = _front.Editing.BeginHistoryGroup();
        }

        void EndMapGesture()
        {
            if (_deploymentDrag != null) { _deploymentDrag = null; mapCanvas.DropPreviewIndex = -1; }
            _terrainOffsetDragging = false;
            var gesture = _mapGesture;
            _mapGesture = null;
            _strokeSample = null;
            if (gesture == null) return;
            var cells = mapCanvas.TakeProvinceStroke();
            Exception failure = null;
            try
            {
                if (cells.Length > 0 && mapCanvas.ProvinceBrushAnchor is int anchor)
                    _front.Editing.Execute(() => new StrategicMap(Doc).Assign(cells, anchor));
            }
            catch (Exception ex) { failure = ex; }
            finally { gesture.Dispose(); mapCanvas.StopPainting(); }
            if (failure != null) MapEditError(failure);
            else if (cells.Length > 0)
            {
                RefreshAfterEdit();
                statusLabel.Text = $"已把 {cells.Length} 格划入省份 {mapCanvas.ProvinceBrushAnchor}";
            }
        }

        void RestoreHistory(bool redo)
        {
            if (!HasDoc) return;
            if (!ResolvePendingDrafts(redo ? "重做" : "撤销")) return;
            EndMapGesture();
            _isUndoRedoAction = true;
            try
            {
                bool changed = redo ? _front.Editing.Redo() : _front.Editing.Undo();
                if (!changed) { statusLabel.Text = redo ? "已到达历史记录最后" : "已到达历史记录最前"; return; }
                OnDocumentLoaded();
                statusLabel.Text = $"{(redo ? "重做" : "撤销")}成功：步骤 {_front.Editing.HistoryIndex + 1}/{_front.Editing.HistoryCount}";
            }
            finally { _isUndoRedoAction = false; }
        }

        private void PerformUndoAction() => RestoreHistory(false);
        private void PerformRedoAction() => RestoreHistory(true);

        private void ExportAsClick(object sender, EventArgs e) => TryExportDocument();

        bool TryExportDocument()
        {
            EndMapGesture();
            if (!HasDoc || !ResolvePendingDrafts("导出关卡")) return false;
            if (!_front.CanExport)
            {
                MessageBox.Show("原文件存在未解析数据，不能安全重建导出。请查看注册表中的原始字节和诊断。", "导出已阻止", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            using (var sfd = new SaveFileDialog
            {
                Title = "导出为",
                FileName = SuggestExportFileName(),
                Filter =
                    "BTL 关卡 (*.btl)|*.btl|" +
                    "JSON 字段名 (*.json)|*.json|" +
                    "JSON 原始字段ID (*.json)|*.json|" +
                    "战局存档 (*.sav)|*.sav|" +
                    "电脑版地块扩容 BTL (*.btl)|*.btl",
                FilterIndex = _front.SaveEnvelope == null ? 1 : 4
            })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return false;

                try
                {
                    string outPath = sfd.FileName;
                    int fmt = sfd.FilterIndex;
                    if (IsBtlFile(outPath) && fmt != 5) fmt = 1;
                    if (IsSaveFile(outPath)) fmt = 4;

                    BattleSave envelope = _front.SaveEnvelope;
                    if (fmt == 4 && !IsSaveFile(outPath))
                    {
                        outPath += ".sav";
                        if (File.Exists(outPath) && MessageBox.Show(this,
                            $"是否替换现有存档？\n{outPath}", "确认替换存档", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                            return false;
                    }
                    if (fmt == 4 && envelope == null)
                    {
                        using var options = new SaveExportDialog(_loadedFilePath, Doc);
                        if (options.ShowDialog(this) != DialogResult.OK) return false;
                        envelope = options.Envelope;
                    }

                    Cursor = Cursors.WaitCursor;
                    switch (fmt)
                    {
                        case 1:
                        case 5:
                            if (!IsBtlFile(outPath))
                                outPath += ".btl";
                            SaveBtlFile(outPath, wideCells: fmt == 5);
                            break;
                        case 2:
                            if (!outPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                                outPath += ".json";
                            ExportStageJson(outPath, rawFieldIds: false);
                            break;
                        case 3:
                            if (!outPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                                outPath += ".json";
                            ExportStageJson(outPath, rawFieldIds: true);
                            break;
                        case 4:
                            SaveSavFile(outPath, envelope);
                            break;
                        default:
                            SaveBtlFile(outPath);
                            break;
                    }

                    statusLabel.Text = $"已导出: {Path.GetFileName(outPath)}";
                    MessageBox.Show("导出成功！", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"导出失败:\n{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        string SuggestExportFileName()
        {
            if (!string.IsNullOrEmpty(_loadedFilePath))
                return Path.GetFileNameWithoutExtension(_loadedFilePath);
            return "stage";
        }

        void ExportStageJson(string path, bool rawFieldIds)
        {
            if (_front == null)
                throw new InvalidOperationException("没有可导出的关卡数据");
            _front.EnsureCanExport();
            var schema = Doc.Context.Schema ?? throw new InvalidDataException("当前文档没有可用于 JSON 导出的 schema。");
            string fbsPath = schema.SourcePath;
            string json = rawFieldIds
                ? BtlCore.Fb.StageJson.ToFieldIds(Doc, schema)
                : BtlCore.Fb.StageJson.ToNamed(Doc, schema);
            File.WriteAllText(path, json, System.Text.Encoding.UTF8);
            MarkExported();
            statusLabel.Text = rawFieldIds
                ? $"已导出字段 ID JSON（fbs: {Path.GetFileName(fbsPath)}）"
                : $"已导出字段名 JSON（fbs: {Path.GetFileName(fbsPath)}）";
        }

        public static void SuspendDrawing(Control control)
        {
            if (control != null && !control.IsDisposed && control.IsHandleCreated)
            {
                SendMessage(control.Handle, WM_SETREDRAW, false, IntPtr.Zero);
            }
        }

        public static void ResumeDrawing(Control control)
        {
            if (control != null && !control.IsDisposed && control.IsHandleCreated)
            {
                SendMessage(control.Handle, WM_SETREDRAW, true, IntPtr.Zero);
                control.Refresh();
            }
        }

        private void RefreshJsonEditor()
        {
            if (!HasDoc || txtJsonEditor == null)
            {
                if (txtJsonEditor != null) txtJsonEditor.Text = "";
                return;
            }

            try
            {

                txtJsonEditor.Text = _front.ToJson();
            }
            catch
            {
                // JSON 展示页面已被隐藏，静默忽略所有格式化/渲染异常
            }
        }

        private void CellDoubleClickedClick(int cellIdx)
        {
            if (cellIdx != CursorCell || cellIdx < 0 || mapCanvas.BrushMode) return;
            var page = _editorPages.GetValueOrDefault(ActivePageId ?? "");
            int? row = page?.SelectedCellRecord;
            string path = ActivePageId switch
            {
                "terrain" => "/1/2",
                "unit" when row.HasValue => $"/6/0/i{row}",
                "site" when row.HasValue => $"/5/0/i{row}/3",
                "fort" when row.HasValue => $"/5/0/i{row}/4",
                "objectives" when row.HasValue => $"/5/0/i{row}",
                "deployment" when page?.SelectedRow("/3/1") is int point
                    && Convert.ToInt32(_stageHost.ReadBind("/3/1", "/0", point, null, "number", null, null)) == cellIdx
                    => $"/3/1/i{point}",
                _ => null
            };
            if (path == null) return;
            var registry = tabControlLeft.TabPages.Cast<TabPage>().FirstOrDefault(t => t.Text == "注册表模式");
            if (registry == null) return;
            tabControlLeft.SelectedTab = registry;
            if (tabControlLeft.SelectedTab == registry) fbRegistryViewer.NavigateToPath(path);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)

        {
            if (_openingFile) return base.ProcessCmdKey(ref msg, keyData);
            if (tabControlLeft?.SelectedTab?.Text == "注册表模式" && !fbRegistryViewer.CanEdit
                && !IsEditingText() && keyData is not Keys.Back)
            {
                if (keyData == Keys.Delete || keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y)
                    || keyData == (Keys.Control | Keys.Shift | Keys.Z) || keyData == (Keys.Control | Keys.V)
                    || keyData == Keys.B || keyData == Keys.V || keyData == Keys.O) return true;
                if (keyData == (Keys.Control | Keys.C)) return base.ProcessCmdKey(ref msg, keyData);
            }
            if (tabControlLeft?.SelectedIndex != 0
                && (keyData == (Keys.Control | Keys.C) || keyData == (Keys.Control | Keys.V)))
                return base.ProcessCmdKey(ref msg, keyData);

            if (keyData == Keys.Escape && _mapGesture != null) { EndMapGesture(); return true; }

            if (keyData == Keys.B)

            {

                if (IsEditingText())

                {

                    return base.ProcessCmdKey(ref msg, keyData);

                }

                ToggleMapBrush();

                return true;

            }

            if (keyData == Keys.V)

            {

                if (IsEditingText())

                    return base.ProcessCmdKey(ref msg, keyData);

                if (ActivePageId == "terrain")

                {

                    PerformRandomVariantAction();

                    return true;

                }

            }

            if (keyData == Keys.O)

            {

                if (IsEditingText())

                    return base.ProcessCmdKey(ref msg, keyData);

                if (ActivePageId == "terrain")

                {

                    PerformRandomOffsetAction();

                    return true;

                }

            }

            if (keyData == (Keys.Control | Keys.C))

            {

                if (IsEditingText())

                {

                    return base.ProcessCmdKey(ref msg, keyData);

                }

                PerformCopyAction();

                return true;

            }

            if (keyData == (Keys.Control | Keys.V))

            {

                if (IsEditingText())

                {

                    return base.ProcessCmdKey(ref msg, keyData);

                }

                PerformPasteAction();

                return true;

            }

            if (keyData == (Keys.Control | Keys.Z))

            {

                if (IsEditingText())

                {

                    return base.ProcessCmdKey(ref msg, keyData);

                }

                PerformUndoAction();

                return true;

            }

            if (keyData == (Keys.Control | Keys.Y))

            {

                if (IsEditingText())

                {

                    return base.ProcessCmdKey(ref msg, keyData);

                }

                PerformRedoAction();

                return true;

            }

            return base.ProcessCmdKey(ref msg, keyData);

        }

        private bool IsEditingText()

        {

            Control c = this.ActiveControl;

            while (c != null)

            {

                if (c is TextBoxBase)

                    return true;

                if (c is ComboBox cb && cb.DropDownStyle != ComboBoxStyle.DropDownList)

                    return true;

                if (c is NumericUpDown)

                    return true;

                if (c.GetType().Name == "UpDownEdit")

                    return true;

                if (c is ContainerControl container)

                    c = container.ActiveControl;

                else

                    break;

            }

            return false;

        }

        private bool CreateNewMap(ushort w, ushort h, ushort lm, ushort tm, ushort pw, ushort ph, ushort stageNum, ushort version, bool strategic)
        {
            if (!CanLeaveDocument("新建关卡")) return false;
            EndMapGesture();
            _front = FrontSession.NewMap(w, h, lm, tm, pw, ph, stageNum, version, _stageHost?.CreateSchemaContext(), strategic);

            _loadedFilePath = ""; // Clean loaded path for new file!
            TrackDocument(newlyCreated: true);

            OnDocumentLoaded();
            InitHistory();

            statusLabel.Text = "新建地图成功（内存中）";
            if (strategic) tabControlRight.SelectedTab = tabControlRight.TabPages["territory"];

            MessageBox.Show("新地图创建成功！您可以开始编辑它了。需要落盘时请用【文件】→【导出为…】。", "创建成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, bool wParam, IntPtr lParam);
        const int WM_SETREDRAW = 0x000B;

        void OnDocumentLoaded()
        {
            bool newMap = !ReferenceEquals(mapCanvas.Document, Doc);
            if (newMap)
            {
                StopProvinceBrush();
                ClearTerrainBrush();
            }
            if (!ReferenceEquals(_trackedDocument, Doc)) TrackDocument();
            UpdateSaveButtonState();
            RefreshRegistryViewIfVisible();
            UpdateDocumentCaption();
            if (_front?.CanExport == false)
            {
                mapCanvas.LoadPreparedDocument(Doc, _preparedCells ?? new List<MapCell>());
                return;
            }
            if (_isUndoRedoAction || !newMap) mapCanvas.ApplyDocumentFromHistory(Doc);
            else if (_preparedCells != null) mapCanvas.LoadPreparedDocument(Doc, _preparedCells);
            else mapCanvas.Document = Doc;
            if (CursorCell >= mapCanvas.Cells.Count) mapCanvas.SelectedCellIndex = -1;
            RefreshEditorPages();
        }

        void CellSelectedClick(int cellIdx)
        {
            if (cellIdx < 0 || cellIdx >= mapCanvas.Cells.Count) return;
            MoveMapCursor(cellIdx);
            RefreshActiveEditorPage();
            var cell = mapCanvas.Cells[cellIdx];
            statusLabel.Text = $"cellIdx: {cellIdx} (X: {cell.X}, Y: {cell.Y})";
        }

    }
}
