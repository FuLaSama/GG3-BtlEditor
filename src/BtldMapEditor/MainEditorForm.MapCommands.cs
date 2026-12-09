using BtlCore.Front;
using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor
{
    public partial class MainEditorForm
    {

        const int RandomOffsetMin = -32, RandomOffsetMax = 32;
        static readonly HashSet<int> ProtectedRandomTerrainIds = new() { 46, 47, 48, 49, 50 };
        PaletteTarget GetActiveTerrainLayerTarget() => _offsetLayer;

        void MapCanvasPaletteDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(PaletteDrag)) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        void MapCanvasPaletteDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(PaletteDrag)))
            {
                e.Effect = DragDropEffects.None;
                mapCanvas.DropPreviewIndex = -1;
                return;
            }
            e.Effect = DragDropEffects.Copy;
            Point pt = mapCanvas.PointToClient(new Point(e.X, e.Y));
            mapCanvas.DropPreviewIndex = mapCanvas.HitTestCell(pt);
        }

        void MapCanvasPaletteDragDrop(object sender, DragEventArgs e)
        {
            mapCanvas.DropPreviewIndex = -1;
            if (!e.Data.GetDataPresent(typeof(PaletteDrag))) return;
            var drag = (PaletteDrag)e.Data.GetData(typeof(PaletteDrag));
            if (drag?.Item == null) return;
            Point pt = mapCanvas.PointToClient(new Point(e.X, e.Y));
            int idx = mapCanvas.HitTestCell(pt);
            if (idx < 0) return;
            if (drag.ApplyLayerOnly)
            {
                ApplyTerrainMaterial(idx, drag.Item, drag.Target);
                return;
            }
            MoveMapCursor(idx);
            ChooseMaterial(drag.Item, drag.Target);
            PaintCell(idx);
            _strokeSample = null;
        }

        void ApplyTerrainMaterial(int cell, PaletteItem item, PaletteTarget layer)
        {
            if (!HasDoc || !_front.CanExport || cell < 0 || cell >= mapCanvas.Cells.Count) return;
            MoveMapCursor(cell);
            bool applied;
            if (layer == PaletteTarget.Climate)
                applied = item == null
                    ? RunEdit("set_sea", new ScriptArgs { CellIndex = cell, Value = false })
                    : RunEdit("apply_climate", new ScriptArgs { CellIndex = cell,
                        Item = EditInput(("sea", item.Sea == true), ("t", item.T), ("variant", item.Variant)) });
            else
                applied = item == null
                    ? RunEdit("clear_layer", new ScriptArgs { CellIndex = cell, Input = EditInput(("layer", TerrainLayerKey(layer))) })
                    : RunEdit("apply_layer", new ScriptArgs { CellIndex = cell, Item = EditInput(("layer", TerrainLayerKey(layer)),
                        ("terrain_id", item.TerrainId ?? 0), ("variant", item.Variant), ("dx", item.Dx), ("dy", item.Dy)) });
            RefreshActiveEditorPage();
            string title = CellSample.PartForMaterial(layer, item) == CellParts.Sea ? "水面" : PaletteTargetName(layer);
            if (applied) statusLabel.Text = $"格 {cell} · {title} · {item?.Label ?? "已清除"}";
        }

        void MapCanvasMouseDown(object sender, MouseEventArgs e)
        {
            StartDeploymentDrag(e);
            if (e.Button != MouseButtons.Left || (Control.ModifierKeys & Keys.Shift) == 0) return;
            if (ActivePageId != "terrain") return;
            if (CursorCell < 0) return;
            if (!LayerHasContent(mapCanvas.Cells[CursorCell], GetActiveTerrainLayerTarget())) return;
            float mapX = e.X - mapCanvas.AutoScrollPosition.X;
            float mapY = e.Y - mapCanvas.AutoScrollPosition.Y;
            if (mapCanvas.GetCellAtPoint(mapX, mapY) != CursorCell) return;
            _terrainOffsetDragging = true;
            mapCanvas.Capture = true;
            ApplyTerrainOffsetFromMouse(mapX, mapY);
        }

        void MapCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (_deploymentDrag != null && e.Button == MouseButtons.Left)
                mapCanvas.DropPreviewIndex = DeploymentDropCell(e.Location);
            if (!_terrainOffsetDragging) return;
            if ((Control.ModifierKeys & Keys.Shift) == 0 || e.Button != MouseButtons.Left) return;
            float mapX = e.X - mapCanvas.AutoScrollPosition.X;
            float mapY = e.Y - mapCanvas.AutoScrollPosition.Y;
            ApplyTerrainOffsetFromMouse(mapX, mapY);
        }

        void MapCanvasMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) DropDeploymentUnit(e.Location);
            if (!_terrainOffsetDragging || e.Button != MouseButtons.Left) return;
            _terrainOffsetDragging = false;
            mapCanvas.Capture = false;
        }

        static bool IsProtectedRandomTerrain(int terrainId)
        {
            if (terrainId <= 0) return false;
            if (ProtectedRandomTerrainIds.Contains(terrainId)) return true;
            return GameSettings.MapTerrains.TryGetValue(terrainId, out var setting) && setting.Type == 10;
        }

        void PerformRandomVariantAction()
        {
            if (!HasDoc || CursorCell < 0 || CursorCell >= mapCanvas.Cells.Count) return;
            if (ActivePageId != "terrain") return;

            if (!RunNativeEdit(() =>
            {
                var cell = TerrainEdits.Project(Doc)[CursorCell];
                RandomizeCellVariants(CursorCell, cell, Random.Shared);
            })) return;

            mapCanvas.Invalidate();
            RefreshActiveEditorPage();
            statusLabel.Text = $"随机变种：地块 #{CursorCell}";
        }

        void PerformRandomOffsetAction()
        {
            if (!HasDoc || CursorCell < 0 || CursorCell >= mapCanvas.Cells.Count) return;
            if (ActivePageId != "terrain") return;

            int changed = 0;
            if (!RunNativeEdit(() => changed = RandomizeCellOffsets(TerrainEdits.Project(Doc)[CursorCell], Random.Shared))) return;

            if (changed == 0)
            {
                statusLabel.Text = "随机偏移：当前地块无可偏移的贴图层";
                return;
            }

            mapCanvas.Invalidate();
            RefreshActiveEditorPage();
            statusLabel.Text = $"随机偏移：地块 #{CursorCell}（{changed} 层）";
        }

        void PerformGlobalRandomVariantAction()
        {
            if (!HasDoc || mapCanvas.Cells.Count == 0) return;

            var rng = Random.Shared;
            if (!RunNativeEdit(() =>
            {
                var cells = TerrainEdits.Project(Doc);
                for (int i = 0; i < cells.Count; i++) RandomizeCellVariants(i, cells[i], rng);
            })) return;

            mapCanvas.Invalidate();
            RefreshActiveEditorPage();
            statusLabel.Text = $"全局随机变种：{mapCanvas.Cells.Count} 格";
        }

        void PerformGlobalRandomOffsetAction()
        {
            if (!HasDoc || mapCanvas.Cells.Count == 0) return;

            var rng = Random.Shared;
            int layerCount = 0;
            if (!RunNativeEdit(() =>
            {
                foreach (var cell in TerrainEdits.Project(Doc)) layerCount += RandomizeCellOffsets(cell, rng);
            })) return;

            mapCanvas.Invalidate();
            RefreshActiveEditorPage();
            statusLabel.Text = layerCount > 0
                ? $"全局随机偏移：{mapCanvas.Cells.Count} 格，{layerCount} 层"
                : "全局随机偏移：地图上没有可偏移的贴图层";
        }

        static string PaletteTargetName(PaletteTarget target)
        {
            switch (target)
            {
                case PaletteTarget.Climate: return "地质";
                case PaletteTarget.Main: return "主地形";
                case PaletteTarget.Secondary: return "次地形";
                case PaletteTarget.Decor: return "装饰";
                default: return target.ToString();
            }
        }

        static TerrainEdits.Cell ViewOf(MapCell cell)
        {
            if (cell == null) return null;
            return new TerrainEdits.Cell
            {
                Terrain = cell.Terrain,
                Decor = cell.Attr,
                Main = cell.AttrA2,
                Secondary = cell.AttrA3,
            };
        }

        static string TerrainLayerKey(PaletteTarget target)
        {
            if (target == PaletteTarget.Decor) return "decor";
            if (target == PaletteTarget.Main) return "main";
            return "secondary";
        }

        static BtlStruct GetLayerAttr(MapCell cell, PaletteTarget target)
        {
            if (target == PaletteTarget.Decor) return cell.Attr;
            if (target == PaletteTarget.Main) return cell.AttrA2;
            if (target == PaletteTarget.Secondary) return cell.AttrA3;
            return null;
        }

        static bool LayerHasContent(MapCell cell, PaletteTarget target)
        {
            if (cell == null || target == PaletteTarget.Climate) return false;
            return TerrainEdits.HasContent(ViewOf(cell), TerrainLayerKey(target));
        }

        void ApplyTerrainOffsetFromMouse(float mapX, float mapY)
        {
            if (CursorCell < 0 || CursorCell >= mapCanvas.Cells.Count) return;
            var target = GetActiveTerrainLayerTarget();
            if (target == PaletteTarget.Climate) return;
            var cell = mapCanvas.Cells[CursorCell];
            if (!LayerHasContent(cell, target)) return;
            if (!mapCanvas.TryGetCellCenter(CursorCell, out float cx, out float cy)) return;

            float pixelsPerOffset = (float)mapCanvas.Radius / TerrainGeometry.OriginX;
            int dx = (int)Math.Round((mapX - cx) / pixelsPerOffset);
            int dy = (int)Math.Round((mapY - cy) / pixelsPerOffset);
            dx = Math.Max(-128, Math.Min(127, dx));
            dy = Math.Max(-128, Math.Min(127, dy));

            var attr = GetLayerAttr(cell, target);
            if (attr == null) return;
            if (FrontNav.AttrI8(attr, 2) == (sbyte)dx && FrontNav.AttrI8(attr, 3) == (sbyte)dy) return;
            if (!RunEdit("set_offset", new ScriptArgs
            {
                CellIndex = CursorCell,
                Input = EditInput(("layer", TerrainLayerKey(target)), ("dx", dx), ("dy", dy))
            })) return;
            RefreshActiveEditorPage();
        }

        static BtlStruct GetTerrainLayer(TerrainEdits.Cell cell, PaletteTarget target) => target switch
        {
            PaletteTarget.Decor => cell.Decor,
            PaletteTarget.Main => cell.Main,
            PaletteTarget.Secondary => cell.Secondary,
            _ => null
        };

        bool RunNativeEdit(Action edit)
        {
            if (!HasDoc || !_front.CanExport) return false;
            if (!ResolvePendingDrafts("执行地图操作")) return false;
            EndMapGesture();
            try { Doc.Editing.Execute(edit); }
            catch (Exception ex)
            {
                OnXmlCommitted();
                ShowLayoutErrors(new List<string> { ex.GetBaseException().Message });
                return false;
            }
            OnXmlCommitted();
            return true;
        }

        static bool CellHasProtectedRiverLayer(TerrainEdits.Cell cell)
        {
            if (TerrainEdits.HasContent(cell, "decor")
                && IsProtectedRandomTerrain(FrontNav.AttrU8(GetTerrainLayer(cell, PaletteTarget.Decor), 0)))
                return true;
            if (TerrainEdits.HasContent(cell, "main")
                && IsProtectedRandomTerrain(FrontNav.AttrU8(GetTerrainLayer(cell, PaletteTarget.Main), 0)))
                return true;
            if (TerrainEdits.HasContent(cell, "secondary")
                && IsProtectedRandomTerrain(FrontNav.AttrU8(GetTerrainLayer(cell, PaletteTarget.Secondary), 0)))
                return true;
            return false;
        }

        void RandomizeCellVariants(int index, TerrainEdits.Cell cell, Random rng)
        {
            if (!CellHasProtectedRiverLayer(cell))
            {
                int variation = EditorPaletteCatalog.PickRandomClimateVariant(rng);
                TerrainEdits.SetVariant(Doc, index, variation);
            }
            RandomizeLayerVariant(cell, PaletteTarget.Decor, rng);
            RandomizeLayerVariant(cell, PaletteTarget.Main, rng);
            RandomizeLayerVariant(cell, PaletteTarget.Secondary, rng);
        }

        static int RandomizeCellOffsets(TerrainEdits.Cell cell, Random rng)
        {
            int changed = 0;
            if (RandomizeLayerOffset(cell, PaletteTarget.Decor, rng)) changed++;
            if (RandomizeLayerOffset(cell, PaletteTarget.Main, rng)) changed++;
            if (RandomizeLayerOffset(cell, PaletteTarget.Secondary, rng)) changed++;
            return changed;
        }

        static void RandomizeLayerVariant(TerrainEdits.Cell cell, PaletteTarget target, Random rng)
        {
            if (!TerrainEdits.HasContent(cell, TerrainLayerKey(target))) return;
            var attr = GetTerrainLayer(cell, target);
            int id = FrontNav.AttrU8(attr, 0);
            if (IsProtectedRandomTerrain(id)) return;
            FrontNav.SetMember(attr, 1, (byte)EditorPaletteCatalog.PickRandomTerrainVariant(id, rng));
        }

        static bool RandomizeLayerOffset(TerrainEdits.Cell cell, PaletteTarget target, Random rng)
        {
            if (!TerrainEdits.HasContent(cell, TerrainLayerKey(target))) return false;
            var attr = GetTerrainLayer(cell, target);
            int id = FrontNav.AttrU8(attr, 0);
            if (IsProtectedRandomTerrain(id)) return false;
            FrontNav.SetMember(attr, 2, (sbyte)rng.Next(RandomOffsetMin, RandomOffsetMax + 1));
            FrontNav.SetMember(attr, 3, (sbyte)rng.Next(RandomOffsetMin, RandomOffsetMax + 1));
            return true;
        }

    }
}
