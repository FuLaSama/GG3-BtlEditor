/*
 * EditorMapCanvas.cs  （BtldMapEditor）
 *
 * 六角格画布。工作视图是 MapCell 列表，Document 是 BtlFront：
 *   cell.Unit / TriggerBldg / TriggerFort 与 Document 向量里是同一张表。
 *
 * 六边形与游戏贴图共用 BtlMapRenderer。桌面编辑标记由画布叠加。
 * 鼠标交互发出编辑请求，由主窗体通过事务修改 Document，再重建投影。
 *
 * 滚动与缩放只动视图，不改格子数据。
 */
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using BtlCore.Front;
using BtldMapEditor.Front;

namespace BtldMapEditor
{
    public enum MapRenderMode
    {
        All,
        TerrainOnly,
        UnitsOnly,
        BuildingsOnly,
        FortificationsOnly,
        DecorationsOnly,
        Reinforcements
    }

    public enum MapVisualStyle
    {
        Sketch,
        Sprite
    }

    public partial class EditorMapCanvas : Control
    {
        private BtlFrontDocument _doc;
        private List<MapCell> _cells = new List<MapCell>();
        private int _selectedCellIndex = -1;
        private int _dropPreviewIndex = -1;
        private int _radius = 25; // 默认六角格半径
        private MapRenderMode _renderMode = MapRenderMode.All;
        private MapVisualStyle _visualStyle = MapVisualStyle.Sketch;
        private bool _showCellIds = true;
        private bool _showCellCoordinates;
        private bool _showCellOffsets;
        private string _spriteLoadError;
        private readonly Dictionary<int, int> _factionCamp = new Dictionary<int, int>();
        private int _playerFactionId = -1;
        private int _playerCamp = -1;
        public bool ShowCellIds
        {
            get => _showCellIds;
            set
            {
                if (_showCellIds == value) return;
                _showCellIds = value;
                Invalidate();
            }
        }

        public bool ShowCellCoordinates
        {
            get => _showCellCoordinates;
            set
            {
                _showCellCoordinates = value;
                Invalidate();
            }
        }

        public bool ShowCellOffsets
        {
            get => _showCellOffsets;
            set
            {
                _showCellOffsets = value;
                Invalidate();
            }
        }

        public event Action<int> CellSelected;
        public event Action<int> CellDoubleClicked;
        public event MouseEventHandler MapMouseDown;
        public event MouseEventHandler MapMouseMove;
        public event MouseEventHandler MapMouseUp;
        public event Action EditGestureStarted;
        public event Action EditGestureEnded;

        public bool BrushMode { get; set; } = false;
        public Action<int> PaintCellRequested { get; set; }

        public MapRenderMode RenderMode
        {
            get => _renderMode;
            set
            {
                _renderMode = value;
                Invalidate();
            }
        }

        public MapVisualStyle VisualStyle
        {
            get => _visualStyle;
            set
            {
                if (_visualStyle == value) return;
                _visualStyle = value;
                if (value == MapVisualStyle.Sprite && _spriteLoadError != null)
                {
                    DisposeRenderers();
                    _mapAssets?.Dispose();
                    _mapAssets = null;
                    _spriteLoadError = null;
                }
                Invalidate();
            }
        }

        public string SpriteLoadError => _spriteLoadError;

        public BtlFrontDocument Document
        {
            get => _doc;
            set
            {
                _doc = value;
                _selectedCellIndex = -1;
                _dropPreviewIndex = -1;
                RebuildCells();
                UpdateScrollSize();
                Invalidate();
            }
        }

        public List<MapCell> Cells => _cells;

        public int SelectedCellIndex
        {
            get => _selectedCellIndex;
            set
            {
                if (_selectedCellIndex == value) return;
                _selectedCellIndex = value;
                Invalidate();
            }
        }

        public int DropPreviewIndex
        {
            get => _dropPreviewIndex;
            set
            {
                if (_dropPreviewIndex == value) return;
                _dropPreviewIndex = value;
                Invalidate();
            }
        }

        public int Radius
        {
            get => _radius;
            set
            {
                int next=Math.Clamp(value,5,300);
                if(_radius==next)return;
                _radius = next;
                UpdateScrollSize();
                Invalidate();
            }
        }

        private PointF[] _hexTemplate = new PointF[6];

        public EditorMapCanvas()
        {
            BackColor = Color.FromArgb(248, 250, 252);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.StandardDoubleClick
                | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            UpdateHexTemplate();
        }

        private void UpdateHexTemplate()
        {
            for (int j = 0; j < 6; j++)
            {
                double angle = j * Math.PI / 3.0;
                _hexTemplate[j] = new PointF(
                    _radius * (float)Math.Cos(angle),
                    RowPitch * (float)(Math.Sin(angle) / Math.Sqrt(3))
                );
            }
        }

        /// <summary>Document 变了（打开/撤销）时重建格子列表并刷新势力颜色。</summary>
        public void RebuildCells()
        {
            _cells = FrontNav.RebuildCells(_doc);
            RefreshFactionRoles();
            NotifyContentChanged();
        }

        public void NotifyContentChanged()
        {
            _mapContentDirty = true;
            if (_cells.Count == 0) DisposeScene();
            else DropOverlayTiles();
            Invalidate();
        }

        public void LoadPreparedDocument(BtlFrontDocument doc, List<MapCell> cells)
        {
            _doc = doc;
            _cells = cells;
            _selectedCellIndex = _dropPreviewIndex = -1;
            RefreshFactionRoles();
            NotifyContentChanged();
            UpdateScrollSize();
            Invalidate();
        }

        /// <summary>脚本改完当前文档后，按这份文档重投影格子，保留选中格。</summary>
        public void ReloadCells(BtlFrontDocument doc)
        {
            _doc = doc;
            RebuildCells();
            UpdateScrollSize();
            Invalidate();
        }

        /// <summary>撤销/重做时更新 Document，保留 sprite 缓存并对变化格做脏区重绘。</summary>
        public void ApplyDocumentFromHistory(BtlFrontDocument doc)
        {
            ReloadCells(doc);
        }

        int MapCols => FrontNav.MapWidth(_doc);
        int MapRows => FrontNav.MapHeight(_doc);
        bool HasMap => FrontNav.MapSize(_doc) != null;

        public void UpdateScrollSize()
        {
            if (!HasMap)
            {
                AutoScrollMinSize = Size.Empty;
                return;
            }

            int cols = MapCols;
            int rows = MapRows;

            float hDist = _radius * 1.5f;
            float vDist = RowPitch;

            int width = (int)((cols - 1) * hDist + _radius * 2) + 40;
            int height = (int)(rows * vDist + vDist / 2f) + 40;

            AutoScrollMinSize = new Size(width, height);
            UpdateHexTemplate();
        }

        /// <summary>
        /// 开屏介绍文本 (未加载 BTL/地图时渲染在背景上的极简纯文本，无边框与外框)
        /// 您可以直接在此修改占位符文本内容。
        /// </summary>
        public string WelcomeText { get; set; } =
            "将军的荣耀3 地图编辑器\n\n" +
            "【简介】\n" +
            "版本：0.2.3\n本编辑器处于早期开发阶段，使用时如遇到bug欢迎反馈\n\n" +
            "【使用说明】\n" +
            "点击顶部菜单【文件】->【打开...】或【新建关卡地图...】开始使用\n\n" +
            "【快捷键操作】\n" +
            "• 鼠标右键  : 拖动地图\n• Ctrl + Z  : 撤销修改\n" +
            "• Ctrl + Y  : 重做修改\n" +
            "• Ctrl + C  : 复制当前选中地块完整属性至剪贴板\n" +
            "• Ctrl + V  : 粘贴剪贴板属性至目标格子\n" +
            "• B    : 切换画笔涂色模式（长按左键拖动涂色，批量粘贴剪贴板数据）\n• V    : 地形贴图随机变种\n• O    : 地形贴图随机偏移\n" +
            "• 双击地块  : 在注册表界面内显示\n\n" +
            "【更新日志】\n" +
            "1.添加更多可修改项\n2.外部lua脚本支持\n3.bug修复\n4.其他小改动\n\n" +
            "" +
            "";

        private struct LinkRegion
        {
            public RectangleF Bounds;
            public string Url;
        }

        private List<LinkRegion> _welcomeLinkRegions = new List<LinkRegion>();

        private void DrawWelcomeText(Graphics g)
        {
            _welcomeLinkRegions.Clear();
            if (string.IsNullOrWhiteSpace(WelcomeText)) {DrawRepositoryLink(g);return;}

            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (Font titleFont = new Font("Microsoft YaHei", 22f, FontStyle.Bold))
            using (Font sectionFont = new Font("Microsoft YaHei", 14f, FontStyle.Bold))
            using (Font bodyFont = new Font("Microsoft YaHei", 12f, FontStyle.Regular))
            using (Font linkFont = new Font("Microsoft YaHei", 12f, FontStyle.Underline))
            using (Brush titleBrush = new SolidBrush(Color.FromArgb(30, 41, 59)))
            using (Brush sectionBrush = new SolidBrush(Color.FromArgb(51, 65, 85)))
            using (Brush bodyBrush = new SolidBrush(Color.FromArgb(100, 116, 139)))
            using (Brush linkBrush = new SolidBrush(Color.FromArgb(37, 99, 235)))
            {
                float x = 45;
                float y = 45;

                string[] lines = WelcomeText.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if(y+bodyFont.GetHeight(g)>WelcomeFooterTop)break;
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line))
                    {
                        y += 14;
                        continue;
                    }

                    if (i == 0)
                    {
                        g.DrawString(line, titleFont, titleBrush, x, y);
                        y += 52;
                    }
                    else if (line.StartsWith("【") && line.EndsWith("】"))
                    {
                        g.DrawString(line, sectionFont, sectionBrush, x, y);
                        y += 34;
                    }
                    else
                    {
                        int httpIdx = line.IndexOf("http://");
                        if (httpIdx < 0) httpIdx = line.IndexOf("https://");

                        if (httpIdx >= 0)
                        {
                            string prefix = line.Substring(0, httpIdx);
                            string rest = line.Substring(httpIdx);
                            int endIdx = rest.IndexOf(' ');
                            string url = endIdx > 0 ? rest.Substring(0, endIdx) : rest;
                            string suffix = endIdx > 0 ? rest.Substring(endIdx) : "";

                            float curX = x;
                            if (!string.IsNullOrEmpty(prefix))
                            {
                                g.DrawString(prefix, bodyFont, bodyBrush, curX, y);
                                SizeF pSize = g.MeasureString(prefix, bodyFont);
                                curX += pSize.Width - 5;
                            }

                            g.DrawString(url, linkFont, linkBrush, curX, y);
                            SizeF urlSize = g.MeasureString(url, linkFont);

                            _welcomeLinkRegions.Add(new LinkRegion
                            {
                                Bounds = new RectangleF(curX, y, urlSize.Width, urlSize.Height),
                                Url = url
                            });

                            curX += urlSize.Width - 5;

                            if (!string.IsNullOrEmpty(suffix))
                            {
                                g.DrawString(suffix, bodyFont, bodyBrush, curX, y);
                            }
                        }
                        else
                        {
                            g.DrawString(line, bodyFont, bodyBrush, x, y);
                        }
                        y += 28;
                    }
                }
            }
            DrawRepositoryLink(g);
        }

        void PaintEditorOverlays(Graphics g, Rectangle clip, bool spriteMode)
        {
            int cols = MapCols, rows = MapRows;
            g.SmoothingMode = spriteMode ? SmoothingMode.None : SmoothingMode.AntiAlias;
            g.InterpolationMode = spriteMode ? InterpolationMode.NearestNeighbor : InterpolationMode.Default;
            float hDist = _radius * 1.5f, vDist = RowPitch;
            float clipLeft = clip.Left, clipTop = clip.Top, clipRight = clip.Right, clipBottom = clip.Bottom;

            // 1. 视口裁剪 (Viewport Culling): 仅计算在当前可视矩形中的列和行

            int minCol = Math.Max(0, (int)((clipLeft - _radius * 2 - 20) / hDist));
            int maxCol = Math.Min(cols - 1, (int)((clipRight + _radius * 2 + 20) / hDist));

            int minRow = Math.Max(0, (int)((clipTop - vDist * 2 - 20) / vDist));
            int maxRow = Math.Min(rows - 1, (int)((clipBottom + vDist * 2 + 20) / vDist));

            var coordFont=PaintFont(7f,FontStyle.Regular);
            var provinces = ShowProvinces ? new ProvinceOverlay(this) : null;
            using var provinceEdge = new Pen(Color.FromArgb(220, 64, 61, 53), 1.6f) { DashStyle = DashStyle.Dash };
            using var selectedProvinceEdge = new Pen(Color.FromArgb(255, 7, 112, 100), 3f);
            using var ownerEdge = new Pen(Color.FromArgb(240, 53, 40, 39), 2.6f);
            var unitFont=PaintFont(8f,FontStyle.Bold);
            using (var cityPen = new Pen(Color.FromArgb(120, 0, 0, 0), 1.5f) { DashStyle = DashStyle.Dash })
            using (var playableBorderPen = new Pen(Color.FromArgb(220, 245, 158, 11), 2.5f) { DashStyle = DashStyle.Dash })
            using (var riverPen = new Pen(Color.FromArgb(34, 211, 238), 3.5f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var textBrush = new SolidBrush(Color.FromArgb(15, 23, 42)))
            {
                // 地形画刷缓存
                var brushCache = new Dictionary<Color, SolidBrush>();

                SolidBrush GetCachedBrush(Color color)
                {
                    if (!brushCache.TryGetValue(color, out var b))
                    {
                        b = new SolidBrush(color);
                        brushCache[color] = b;
                    }
                    return b;
                }

                Dictionary<int, BtlTable> reinforceByCell = null;
                if (_renderMode == MapRenderMode.Reinforcements)
                {
                    reinforceByCell = new Dictionary<int, BtlTable>();
                    foreach (var point in FrontNav.TableItems(FrontNav.ReinforcePoints(_doc)))
                        reinforceByCell.TryAdd((int)FrontNav.ScalarI64(point, 0), point);
                }
                PointF[] points = new PointF[6];

                // ----------------------------------------------------
                // Pass 2: 绘制所有河流线段 (位于遮罩图层下方)
                // ----------------------------------------------------
                if (!spriteMode && _renderMode != MapRenderMode.Reinforcements)
                {
                    for (int col = minCol; col <= maxCol; col++)
                    {
                        float cx = col * hDist + _radius + 10;
                        float cyOffset = (col % 2 == 1 ? vDist / 2f : 0f) + 10;

                        for (int row = minRow; row <= maxRow; row++)
                        {
                            int cellIndex = row * cols + col;
                            if (cellIndex < 0 || cellIndex >= _cells.Count) continue;

                            MapCell cell = _cells[cellIndex];
                            if (!IsRiver(cell)) continue;

                            float cy = row * vDist + cyOffset;
                            Point[] neighbors = GetNeighbors(cell.X, cell.Y);
                            foreach (var n in neighbors)
                            {
                                if (n.X >= 0 && n.X < cols && n.Y >= 0 && n.Y < rows)
                                {
                                    int nIndex = n.Y * cols + n.X;
                                    if (nIndex > cellIndex && nIndex < _cells.Count && IsRiver(_cells[nIndex]))
                                    {
                                        float ncx = n.X * hDist + _radius + 10;
                                        float ncy = n.Y * vDist + (n.X % 2 == 1 ? vDist / 2f : 0f) + 10;
                                        g.DrawLine(riverPen, cx, cy, ncx, ncy);
                                    }
                                }
                            }
                        }
                    }
                }

                // ----------------------------------------------------
                // Pass 3: 绘制不可游玩区域半透明遮罩与边界框 (覆盖在地形与河流上方)
                // 贴图模式贴近游戏画面，不叠编辑器辅助层。
                // ----------------------------------------------------
                if (!spriteMode && HasMap)
                {
                    var sz = FrontNav.MapSize(_doc);
                    ushort leftM = FrontNav.MemberU16(sz, 2);
                    ushort topM = FrontNav.MemberU16(sz, 3);
                    ushort playW = FrontNav.MemberU16(sz, 4);
                    ushort playH = FrontNav.MemberU16(sz, 5);

                    if (playW > 0 && playH > 0)
                    {
                        for (int col = minCol; col <= maxCol; col++)
                        {
                            float cx = col * hDist + _radius + 10;
                            float cyOffset = (col % 2 == 1 ? vDist / 2f : 0f) + 10;

                            for (int row = minRow; row <= maxRow; row++)
                            {
                                int cellIndex = row * cols + col;
                                if (cellIndex < 0 || cellIndex >= _cells.Count) continue;

                                MapCell cell = _cells[cellIndex];
                                float cy = row * vDist + cyOffset;

                                for (int j = 0; j < 6; j++)
                                {
                                    points[j] = new PointF(cx + _hexTemplate[j].X, cy + _hexTemplate[j].Y);
                                }

                                bool isPlayable = cell.X >= leftM && cell.X < leftM + playW &&
                                                  cell.Y >= topM && cell.Y < topM + playH;

                                if (!isPlayable)
                                {
                                    g.FillPolygon(GetCachedBrush(Color.FromArgb(100, 15, 23, 42)), points);
                                }
                                else if (cell.X == leftM || cell.X == leftM + playW - 1 || cell.Y == topM || cell.Y == topM + playH - 1)
                                {
                                    g.DrawPolygon(playableBorderPen, points);
                                }
                            }
                        }
                    }
                }

                // ----------------------------------------------------
                // Pass 4: 绘制网格边框、坐标、建筑、工事、部队等上层元素
                // ----------------------------------------------------
                for (int col = minCol; col <= maxCol; col++)
                {
                    float cx = col * hDist + _radius + 10;
                    float cyOffset = (col % 2 == 1 ? vDist / 2f : 0f) + 10;

                    for (int row = minRow; row <= maxRow; row++)
                    {
                        int cellIndex = row * cols + col;
                        if (cellIndex < 0 || cellIndex >= _cells.Count) continue;

                        MapCell cell = _cells[cellIndex];
                        float cy = row * vDist + cyOffset;

                        for (int j = 0; j < 6; j++)
                        {
                            points[j] = new PointF(cx + _hexTemplate[j].X, cy + _hexTemplate[j].Y);
                        }

                        provinces?.Draw(g, cellIndex, points, GetCachedBrush, provinceEdge, ownerEdge, selectedProvinceEdge);
                        // 突出显示建筑/城市的虚线边框
                        if (!spriteMode)
                        {
                            bool hasBldg = cell.TriggerBldg != null;
                            bool hasFort = cell.TriggerFort != null;
                            bool showBldgBorder = (_renderMode == MapRenderMode.All || _renderMode == MapRenderMode.BuildingsOnly) && hasBldg;
                            bool showFortBorder = (_renderMode == MapRenderMode.All || _renderMode == MapRenderMode.FortificationsOnly) && hasFort;
                            if (showBldgBorder || showFortBorder)
                            {
                                g.DrawPolygon(cityPen, points);
                            }
                        }

                        // 地块 ID 是文件中的 0 起格号：y * 地图宽度 + x，与单位 UID 不同。
                        // 标签放在地块下沿；同时开坐标时合并为一行。
                        if (_showCellIds || _showCellCoordinates)
                        {
                            string label = _showCellIds
                                ? (_showCellCoordinates ? $"{cell.Index} ({cell.X},{cell.Y})" : $"{cell.Index}")
                                : $"{cell.X},{cell.Y}";
                            SizeF size = g.MeasureString(label, coordFont);
                            // 标签落在整像素上，平移复用帧时与重新绘制保持相同的文字栅格。
                            float x = MathF.Round(cx - size.Width / 2f), y = MathF.Round(cy + _radius * 0.45f);
                            if (spriteMode)
                                g.FillRectangle(GetCachedBrush(Color.FromArgb(220, 248, 250, 252)), x, y, size.Width, size.Height);
                            g.DrawString(label, coordFont, textBrush, x, y);
                        }

                        // 5. 独立绘制建筑物与工事标签（贴图模式已经画了精灵，不再叠文字徽章）
                        if (!spriteMode && cell.TriggerBldg != null && (_renderMode == MapRenderMode.All || _renderMode == MapRenderMode.BuildingsOnly))
                        {
                            var bData = FrontNav.BuildingData(cell.TriggerBldg);
                            int bId = (int)FrontNav.MemberU16(bData, 1);
                            int owner = FrontNav.MemberU16(bData, 0);
                            string bName = GameSettings.GetBuildingName(bId);
                            string bSymbol = bName.Length > 0 ? bName.Substring(0, Math.Min(3, bName.Length)) : "建";
                            string bText = $"{bSymbol}{owner}";

                            var bFont=PaintFont(7.5f,FontStyle.Bold);
                            using (var bBrush = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
                            {
                                SizeF bSize = g.MeasureString(bText, bFont);
                                var rect = new RectangleF(cx - bSize.Width / 2f - 2, cy - _radius * 0.48f - bSize.Height / 2f, bSize.Width + 4, bSize.Height);

                                Color factionBgColor = GetFactionBgColor(owner);
                                using (var bgBrush = new SolidBrush(Color.FromArgb(230, factionBgColor)))
                                using (var badgePen = new Pen(Color.FromArgb(120, Color.DimGray), 0.8f))
                                {
                                    g.FillRectangle(bgBrush, rect);
                                    g.DrawRectangle(badgePen, rect.X, rect.Y, rect.Width, rect.Height);
                                }
                                g.DrawString(bText, bFont, bBrush, cx - bSize.Width / 2f, cy - _radius * 0.48f - bSize.Height / 2f);
                            }
                        }

                        if (!spriteMode && cell.TriggerFort != null && (_renderMode == MapRenderMode.All || _renderMode == MapRenderMode.FortificationsOnly))
                        {
                            string fName = GameSettings.GetFortName((int)FrontNav.ScalarI64(FrontNav.FortDetail(cell.TriggerFort), 0));
                            string fSymbol = fName.Length > 0 ? fName.Substring(0, Math.Min(2, fName.Length)) : "工";

                            var fFont=PaintFont(6.5f,FontStyle.Bold);
                            using (var fBrush = new SolidBrush(Color.FromArgb(220, 71, 85, 105)))
                            {
                                SizeF fSize = g.MeasureString(fSymbol, fFont);
                                float fY = cy - _radius * 0.25f;

                                var fRect = new RectangleF(cx - fSize.Width / 2f - 1, fY - fSize.Height / 2f, fSize.Width + 2, fSize.Height);
                                using (var fBgBrush = new SolidBrush(Color.FromArgb(180, 203, 213, 225)))
                                using (var fPen = new Pen(Color.FromArgb(100, Color.Gray), 0.5f))
                                {
                                    g.FillRectangle(fBgBrush, fRect);
                                    g.DrawRectangle(fPen, fRect.X, fRect.Y, fRect.Width, fRect.Height);
                                }
                                g.DrawString(fSymbol, fFont, fBrush, cx - fSize.Width / 2f, fY - fSize.Height / 2f);
                            }
                        }

                        if (!spriteMode && _renderMode == MapRenderMode.DecorationsOnly)
                        {
                            byte decId = GetPrimaryDecorationId(cell);
                            if (decId > 0)
                            {
                                byte tileIdx = GetPrimaryDecorationTileIndex(cell);
                                string decSymbol = "";
                                if (decId == 49) decSymbol = "出";
                                else if (decId == 50) decSymbol = "滩";
                                else if (decId == 51) decSymbol = "田";
                                else if (decId == 52) decSymbol = "丘";
                                else if (decId == 53) decSymbol = "土";
                                else if (decId == 54) decSymbol = "草";
                                else if (decId == 55) decSymbol = "雪";
                                else if (decId == 56) decSymbol = "沙";
                                else decSymbol = $"D{decId}";

                                string decText = $"{decSymbol}{tileIdx}";
                                var dFont=PaintFont(7.5f,FontStyle.Bold);
                                using (var dBrush = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
                                {
                                    SizeF dSize = g.MeasureString(decText, dFont);
                                    var rect = new RectangleF(cx - dSize.Width / 2f - 2, cy - _radius * 0.25f - dSize.Height / 2f, dSize.Width + 4, dSize.Height);
                                    using (var bgBrush = new SolidBrush(Color.FromArgb(220, 241, 245, 249)))
                                    using (var badgePen = new Pen(Color.FromArgb(120, Color.DimGray), 0.8f))
                                    {
                                        g.FillRectangle(bgBrush, rect);
                                        g.DrawRectangle(badgePen, rect.X, rect.Y, rect.Width, rect.Height);
                                    }
                                    g.DrawString(decText, dFont, dBrush, cx - dSize.Width / 2f, cy - _radius * 0.25f - dSize.Height / 2f);
                                }
                            }
                        }

                        if (_showCellOffsets && !spriteMode && _renderMode != MapRenderMode.UnitsOnly && _renderMode != MapRenderMode.Reinforcements)
                        {
                            bool hasOffset = false;
                            sbyte dx = 0, dy = 0;
                            if (cell.TriggerBldg != null)
                            {
                                var bData = FrontNav.BuildingData(cell.TriggerBldg);
                                dx = (sbyte)FrontNav.MemberI64(bData, 4);
                                dy = (sbyte)FrontNav.MemberI64(bData, 5);
                                if (dx != 0 || dy != 0) hasOffset = true;
                            }
                            else
                            {
                                var slots = new[] { cell.Attr, cell.AttrA2, cell.AttrA3 };
                                foreach (var s in slots)
                                {
                                    if (s != null)
                                    {
                                        sbyte sDx = FrontNav.AttrI8(s, 2);
                                        sbyte sDy = FrontNav.AttrI8(s, 3);
                                        if (sDx != 0 || sDy != 0)
                                        {
                                            dx = sDx;
                                            dy = sDy;
                                            hasOffset = true;
                                            break;
                                        }
                                    }
                                }
                            }

                            if (hasOffset && _showCellOffsets)
                            {
                                string offText = $"o:{dx},{dy}";
                                var fFont=PaintFont(6f,FontStyle.Regular);
                                using (var fBrush = new SolidBrush(Color.FromArgb(140, 100, 116, 139)))
                                {
                                    SizeF fSize = g.MeasureString(offText, fFont);
                                    float oY = cy + _radius * 0.18f;
                                    if (cell.TriggerFort != null || (cell.Attr != null && FrontNav.AttrU8(cell.Attr, 0) > 0))
                                    {
                                        oY = cy - _radius * 0.35f;
                                    }
                                    g.DrawString(offText, fFont, fBrush, cx - fSize.Width / 2f, oY - fSize.Height / 2f);
                                }
                            }
                        }

                        // 6. 绘制部队 Unit
                        if ((_renderMode == MapRenderMode.All || _renderMode == MapRenderMode.UnitsOnly) && cell.Unit != null)
                        {
                            DrawUnitItem(g, cell.Unit, cx, cy, unitFont);
                        }

                        // 7. 绘制增兵点 Badge
                        if (_renderMode == MapRenderMode.Reinforcements)
                        {
                            reinforceByCell.TryGetValue(cell.Index, out var rpHit);

                            if (rpHit != null)
                            {
                                int rpFaction = (int)FrontNav.ScalarI64(rpHit, 1);
                                float rBadge = _radius * 0.45f;
                                RectangleF badgeRect = new RectangleF(cx - rBadge, cy - rBadge, rBadge * 2, rBadge * 2);
                                using (var badgeBrush = new SolidBrush(Color.FromArgb(249, 115, 22)))
                                using (var whiteBorderPen = new Pen(Color.White, 1.8f))
                                {
                                    g.FillEllipse(badgeBrush, badgeRect);
                                    g.DrawEllipse(whiteBorderPen, badgeRect);
                                }

                                string rText = $"R{rpFaction}";
                                var rFont=PaintFont(7.5f,FontStyle.Bold);
                                using (var rBrush = new SolidBrush(Color.White))
                                {
                                    SizeF rSize = g.MeasureString(rText, rFont);
                                    g.DrawString(rText, rFont, rBrush, cx - rSize.Width / 2f, cy - rSize.Height / 2f);
                                }

                                if (FrontNav.ScalarI64(rpHit, 2) != 0)
                                {
                                    var starFont=PaintFont(9,FontStyle.Bold);
                                    using (var starBrush = new SolidBrush(Color.FromArgb(234, 179, 8)))
                                    {
                                        g.DrawString("★", starFont, starBrush, cx - rBadge * 1.3f, cy - rBadge * 1.3f);
                                    }
                                }
                            }
                        }

                    }
                }

                // 释放地形画刷缓存
                foreach (var b in brushCache.Values)
                {
                    b.Dispose();
                }
            }
        }

        private string GetDoodadName(int id)
        {
            if (id == 0) return "";
            if (GameSettings.MapTerrains.TryGetValue(id, out var terrain))
                return terrain.Name;
            if (GameSettings.Buildings.TryGetValue(id, out var bldg))
                return bldg.Name;
            if (GameSettings.Fortifications.TryGetValue(id, out var fort))
                return fort.Name;
            if (GameSettings.TerrainTypes.TryGetValue(id, out var typeName))
                return typeName;
            return $"D{id}";
        }

        private void DrawUnitItem(Graphics g, BtlTable agent, float cx, float cy, Font font)
        {
            if (agent == null || FrontNav.ChildStruct(agent, 0) == null) return;

            int unitId = FrontNav.AgentU16(agent, 3);
            int factionId = FrontNav.AgentU16(agent, 1);
            var info = FrontNav.ChildStruct(agent, 0);
            int facing = FrontNav.MemberU16(info, info.V.Count == 12 ? 6 : 5) & 0xFF;
            bool faceLeft = facing == 0;
            UnitIconRole role = ClassifyUnitRole(factionId);

            Image icon = UnitIconCache.Get(unitId, role);
            float size = Math.Max(16f, _radius * 0.9f);

            if (icon != null)
            {
                var dest = new RectangleF(
                    faceLeft ? cx + size / 2f : cx - size / 2f,
                    cy - size / 2f,
                    faceLeft ? -size : size,
                    size);
                g.DrawImage(icon, dest);
            }
            else
            {
                float uRadius = _radius * 0.65f;
                RectangleF unitRect = new RectangleF(cx - uRadius, cy - uRadius, uRadius * 2, uRadius * 2);
                Color factionColor = GetUnitRoleColor(role);
                using (var unitBaseBrush = new SolidBrush(Color.FromArgb(200, 10, 13, 24)))
                using (var factionPen = new Pen(factionColor, 2.5f))
                {
                    g.FillEllipse(unitBaseBrush, unitRect);
                    g.DrawEllipse(factionPen, unitRect);
                }

                string unitName = GameSettings.GetUnitName(unitId);
                string idText = unitName.Length > 0 ? unitName.Substring(0, Math.Min(2, unitName.Length)) : "兵";
                SizeF textSize = g.MeasureString(idText, font);
                using (var textBrush = new SolidBrush(Color.White))
                    g.DrawString(idText, font, textBrush, cx - textSize.Width / 2f, cy - textSize.Height / 2f);
            }

            bool hasGeneral = FrontNav.Has(agent, 11);
            if (hasGeneral)
            {
                var starFont=PaintFont(9,FontStyle.Bold);
                using (var starBrush = new SolidBrush(Color.FromArgb(251, 191, 36)))
                {
                    g.DrawString("★", starFont, starBrush, cx - size * 0.55f, cy - size * 0.55f);
                }
            }
        }

        static byte Attr0(BtlStruct st) => st == null ? (byte)0 : FrontNav.AttrU8(st, 0);
        static byte Attr1(BtlStruct st) => st == null ? (byte)0 : FrontNav.AttrU8(st, 1);

        private byte GetPrimaryDecorationId(MapCell cell)
        {
            if (cell.Attr != null && Attr0(cell.Attr) >= 49 && Attr0(cell.Attr) < 100)
                return Attr0(cell.Attr);
            if (cell.AttrA2 != null && Attr0(cell.AttrA2) >= 49 && Attr0(cell.AttrA2) < 100)
                return Attr0(cell.AttrA2);
            if (cell.AttrA3 != null && Attr0(cell.AttrA3) >= 49 && Attr0(cell.AttrA3) < 100)
                return Attr0(cell.AttrA3);
            return 0;
        }

        private byte GetPrimaryDecorationTileIndex(MapCell cell)
        {
            if (cell.Attr != null && Attr0(cell.Attr) >= 49 && Attr0(cell.Attr) < 100)
                return Attr1(cell.Attr);
            if (cell.AttrA2 != null && Attr0(cell.AttrA2) >= 49 && Attr0(cell.AttrA2) < 100)
                return Attr1(cell.AttrA2);
            if (cell.AttrA3 != null && Attr0(cell.AttrA3) >= 49 && Attr0(cell.AttrA3) < 100)
                return Attr1(cell.AttrA3);
            return 0;
        }

        private int GetFinalTerrainType(MapCell cell)
        {
            ushort terrain = cell.Terrain;
            byte low = (byte)(terrain & 0xFF);
            byte high = (byte)(terrain >> 8);
            int v7 = low & 7;

            if ((high & 2) != 0) return 1;

            byte slot2Val = 0;
            if (cell.AttrA2 != null)
                slot2Val = Attr0(cell.AttrA2);

            if (slot2Val == 0)
            {
                if (v7 == 2) return 3;
                if (v7 == 3) return 2;
                return 0;
            }

            if (GameSettings.MapTerrains.TryGetValue(slot2Val, out var setting))
            {
                return setting.Type;
            }

            switch (slot2Val)
            {
                case 11: case 12: case 13: case 14: return 4;
                case 21: case 22: case 23: case 24: case 25: return 6;
                case 31: case 34: case 37: case 40: return 7;
                case 32: case 35: case 38: case 41: return 8;
                case 33: case 36: case 39: case 42: case 44: return 9;
                case 46: case 47: case 48: return 10;
                default:
                    if (v7 == 2) return 3;
                    if (v7 == 3) return 2;
                    return 0;
            }
        }

        private bool IsRiver(MapCell cell)
        {
            return GetFinalTerrainType(cell) == 10;
        }

        private Point[] GetNeighbors(int x, int y)
        {
            Point[] neighbors = new Point[6];
            neighbors[0] = new Point(x, y - 1);
            neighbors[1] = new Point(x, y + 1);

            if (x % 2 == 0)
            {
                neighbors[2] = new Point(x + 1, y - 1);
                neighbors[3] = new Point(x + 1, y);
                neighbors[4] = new Point(x - 1, y - 1);
                neighbors[5] = new Point(x - 1, y);
            }
            else
            {
                neighbors[2] = new Point(x + 1, y);
                neighbors[3] = new Point(x + 1, y + 1);
                neighbors[4] = new Point(x - 1, y);
                neighbors[5] = new Point(x - 1, y + 1);
            }
            return neighbors;
        }

        private void RefreshFactionRoles()
        {
            _factionCamp.Clear();
            _playerFactionId = -1;
            _playerCamp = -1;
            var factions = FrontNav.TableItems(FrontNav.FactionList(_doc));
            if (factions.Count == 0) return;

            foreach (var faction in factions)
            {
                var info = FrontNav.ChildStruct(faction, 0);
                if (info == null) continue;
                int id = (int)FrontNav.MemberU16(info, 0);
                int camp = (int)FrontNav.MemberI64(info, 2);
                _factionCamp[id] = camp;
                if (_playerFactionId < 0 && FrontNav.MemberI64(info, 3) == 0)
                {
                    _playerFactionId = id;
                    _playerCamp = camp;
                }
            }
        }

        private UnitIconRole ClassifyUnitRole(int factionId)
        {
            if (factionId == 0) return UnitIconRole.Neutral;
            if (!_factionCamp.TryGetValue(factionId, out int camp) || camp == 0)
                return UnitIconRole.Neutral;
            if (factionId == _playerFactionId) return UnitIconRole.Player;
            if (_playerCamp >= 0 && camp == _playerCamp) return UnitIconRole.Ally;
            return UnitIconRole.Enemy;
        }

        private Color GetUnitRoleColor(UnitIconRole role)
        {
            switch (role)
            {
                case UnitIconRole.Player:
                case UnitIconRole.Ally:
                    return Color.FromArgb(59, 130, 246);
                case UnitIconRole.Enemy:
                    return Color.FromArgb(239, 68, 68);
                default:
                    return Color.FromArgb(148, 163, 184);
            }
        }

        private Color GetFactionBgColor(int factionId)
        {
            switch (factionId)
            {
                case 1: return Color.FromArgb(254, 242, 242);
                case 2: return Color.FromArgb(239, 246, 255);
                case 3: return Color.FromArgb(240, 253, 244);
                case 4: return Color.FromArgb(254, 243, 199);
                default: return Color.FromArgb(248, 250, 252);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeMapDrawing();
                foreach(var font in _paintFonts.Values)font.Dispose();
                _paintFonts.Clear();
                _githubMark?.Dispose();_githubMark=null;
            }
            base.Dispose(disposing);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(e is HandledMouseEventArgs handled)handled.Handled=true;
            if(!HasMap)return;
            _wheelRemainder+=e.Delta;
            int notches=_wheelRemainder/SystemInformation.MouseWheelScrollDelta;
            _wheelRemainder%=SystemInformation.MouseWheelScrollDelta;
            if(notches!=0)ZoomAt(e.Location,Radius+notches*3);
        }

        public int HitTestCell(Point client)
        {
            return GetCellAtPoint(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
        }

        private bool _isMouseDown = false;
        private int _lastPaintedIndex = -1;
        private PointF _lastBrushPoint;
        private bool _isPanning;
        private Point _panStartClient;
        private Point _panStartScroll;

        /// <summary>
        /// O(1) 级别的鼠标命中检测算法（取代传统的 O(n) 全局格子循环比对）
        /// </summary>
        public int GetCellAtPoint(float clickX, float clickY)
        {
            return GetCellAtPointInternal(clickX, clickY);
        }

        public bool TryGetCellCenter(int cellIndex, out float cx, out float cy)
        {
            cx = cy = 0;
            if (!HasMap || cellIndex < 0 || cellIndex >= _cells.Count)
                return false;
            int cols = MapCols;
            var cell = _cells[cellIndex];
            float hDist = _radius * 1.5f;
            float vDist = RowPitch;
            cx = cell.X * hDist + _radius + 10;
            cy = cell.Y * vDist + ((cell.X % 2 == 1) ? vDist / 2f : 0f) + 10;
            return true;
        }

        private int GetCellAtPointInternal(float clickX, float clickY)
        {
            if (!HasMap || _cells.Count == 0) return -1;
            SyncMapScene();
            return _mapScene?.HitTest(CameraAt(Point.Empty).ToWorld(new(clickX, clickY))) ?? -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!HasMap || _cells.Count == 0)
            {
                if (e.Button == MouseButtons.Left)
                {
                    foreach (var link in _welcomeLinkRegions)
                    {
                        if (link.Bounds.Contains(e.Location))
                        {
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = link.Url,
                                    UseShellExecute = true
                                });
                            }
                            catch (Exception ex)
                            {
                                MessageBox.Show($"无法打开链接: {ex.Message}", "提示", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                            break;
                        }
                    }
                }
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                _isPanning = true;
                _panStartClient = e.Location;
                _panStartScroll = new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y);
                Cursor = Cursors.SizeAll;
                Capture = true;
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            Focus();
            _isMouseDown = true;
            Capture = true;
            EditGestureStarted?.Invoke();
            HandleMousePaintOrSelect(e);
            MapMouseDown?.Invoke(this, e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            MapMouseMove?.Invoke(this, e);
            if (!HasMap || _cells.Count == 0)
            {
                bool isOverLink = false;
                foreach (var link in _welcomeLinkRegions)
                {
                    if (link.Bounds.Contains(e.Location))
                    {
                        isOverLink = true;
                        break;
                    }
                }
                Cursor = isOverLink ? Cursors.Hand : Cursors.Default;
                return;
            }

            if (_isPanning)
            {
                int dx = e.X - _panStartClient.X;
                int dy = e.Y - _panStartClient.Y;
                AutoScrollPosition = new Point(_panStartScroll.X - dx, _panStartScroll.Y - dy);
                return;
            }

            if (_isMouseDown && BrushMode)
            {
                HandleMousePaintOrSelect(e);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && _isPanning)
            {
                _isPanning = false;
                Capture = false;
                Cursor = Cursors.Default;
            }
            if (e.Button == MouseButtons.Left)
            {
                if (_isMouseDown && BrushMode && _lastPaintedIndex >= 0 && (ModifierKeys & Keys.Shift) == 0)
                    HandleMousePaintOrSelect(e);
                _isMouseDown = false;
                _lastPaintedIndex = -1;
            }
            MapMouseUp?.Invoke(this, e);
            if (e.Button == MouseButtons.Left)
            {
                EditGestureEnded?.Invoke();
                Capture = false;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            if(_isPanning)Cursor=Cursors.Default;
            _isMouseDown = false;
            _lastPaintedIndex = -1;
            _isPanning = false;
            EditGestureEnded?.Invoke();
        }

        /// <summary>窗口失焦、撤销或其他命令中断拖动时停止继续落笔。</summary>
        public void StopPainting()
        {
            _isMouseDown = false;
            _lastPaintedIndex = -1;
            if (!_isPanning) Capture = false;
        }

        private void HandleMousePaintOrSelect(MouseEventArgs e)
        {
            if (!HasMap) return;

            float clickX = e.X - AutoScrollPosition.X;
            float clickY = e.Y - AutoScrollPosition.Y;

            int closestIndex = GetCellAtPointInternal(clickX, clickY);

            if (closestIndex < 0) { _lastPaintedIndex = -1; return; }
            if (BrushMode && (ModifierKeys & Keys.Shift) == 0)
            {
                var point = new PointF(clickX, clickY);
                if (closestIndex != _lastPaintedIndex)
                {
                    // WinForms 可合并快速拖动的 MouseMove。沿鼠标路径先命中格子，再写文档。
                    var hits = new List<int>();
                    int previous = _lastPaintedIndex;
                    if (previous >= 0)
                    {
                        float dx = clickX - _lastBrushPoint.X, dy = clickY - _lastBrushPoint.Y;
                        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)) / Math.Max(1f, Math.Min(_radius, RowPitch) / 4f));
                        for (int i = 1; i < steps; i++)
                        {
                            int hit = GetCellAtPointInternal(_lastBrushPoint.X + dx * i / steps, _lastBrushPoint.Y + dy * i / steps);
                            if (hit >= 0 && hit != previous) hits.Add(hit);
                            previous = hit;
                        }
                    }
                    if (previous != closestIndex) hits.Add(closestIndex);
                    foreach (int hit in hits)
                    {
                        if (!_isMouseDown) break;
                        _lastPaintedIndex = hit;
                        if (!ProvinceBrushAnchor.HasValue) SelectedCellIndex = hit;
                        PaintCellRequested?.Invoke(hit);
                    }
                }
                _lastBrushPoint = point;
                return;
            }
            _lastPaintedIndex = -1;
            if (_selectedCellIndex != closestIndex)
            {
                SelectedCellIndex = closestIndex;
                CellSelected?.Invoke(closestIndex);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (!HasMap) return;

            float clickX = e.X - AutoScrollPosition.X;
            float clickY = e.Y - AutoScrollPosition.Y;

            int closestIndex = GetCellAtPointInternal(clickX, clickY);

            if (closestIndex != -1)
            {
                CellDoubleClicked?.Invoke(closestIndex);
            }
        }
    }
}
