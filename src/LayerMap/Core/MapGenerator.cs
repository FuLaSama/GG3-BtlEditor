using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;

namespace LayerMap.Core;

public sealed record GeneratedMap(BtlFrontDocument Document, int Columns, int Rows,
    IReadOnlyDictionary<int, int> ProvinceAnchors, IReadOnlyDictionary<string, int> Counts);

public static class MapGenerator
{
    sealed class Tile
    {
        public bool Water, River, RiverWater;
        public int Ground, Feature, Province = -1;
        public CoverFeature CoverFeature;
        public double Elevation = double.NaN, LandMedian = double.NaN, Relief;
    }

    public static int SuggestedRows(int columns, double aspect)
    {
        double worldWidth = (double)BattleHexGrid.ColW * (columns - 1) + 2 * BattleHexGrid.OriginX;
        double rows = (worldWidth / aspect - (columns > 1 ? BattleHexGrid.OddRowShift : 0)) / BattleHexGrid.RowH;
        return (int)Math.Clamp(Math.Round(rows), 1, int.MaxValue);
    }

    public static (int Columns, int Rows) GridSize(MapProject project, double aspect)
    {
        int Scaled(int size) => (int)Math.Clamp(((long)size * project.ScalePercent + 50) / 100, 1, int.MaxValue);
        int columns = Scaled(project.Columns);
        // Use the physical hex footprint at the new size, including the stagger on odd columns.
        int rows = project.Rows is int manualRows ? Scaled(manualRows) : SuggestedRows(columns, aspect);
        return (columns, rows);
    }

    public static GeneratedMap Generate(MapProject project, IProgress<string>? progress = null,
        CancellationToken cancel = default)
    {
        project.Validate();
        cancel.ThrowIfCancellationRequested();
        var frame = RasterFrame.Inspect(project);
        var (cols, rows) = GridSize(project, frame.Crop(project.Area).Aspect);
        if (cols > ushort.MaxValue || rows > ushort.MaxValue)
            throw new ArgumentException($"当前输出为 {cols} × {rows} 格，BTL 的宽、高字段各能保存到 {ushort.MaxValue:N0}。");
        if ((long)cols * rows > Array.MaxLength)
            throw new ArgumentException($"当前输出为 {cols} × {rows} 格，超出可寻址的地块数组长度。");
        int worldWidth = BattleHexGrid.ColW * (cols - 1) + 2 * BattleHexGrid.OriginX;
        int worldHeight = BattleHexGrid.RowH * rows + (cols > 1 ? BattleHexGrid.OddRowShift : 0);
        double scale = Math.Min(8d / BattleHexGrid.ColW, 2400d / Math.Max(worldWidth, worldHeight));
        int width = Math.Max(1, (int)Math.Ceiling(worldWidth * scale));
        int height = Math.Max(1, (int)Math.Ceiling(worldHeight * scale));
        var layers = new Dictionary<Layer, RasterPixels>();
        foreach (var role in Enum.GetValues<Layer>())
        {
            cancel.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(project.PathFor(role))) continue;
            progress?.Report("裁切并读取" + Palette.Title(role));
            var pixels = RasterSource.Read(project, role, frame, project.Area, width, height, cancel);
            if (role is not (Layer.Elevation or Layer.Provinces)) DecodeClasses(role, pixels);
            layers.Add(role, pixels);
        }
        if (!layers.Any(entry => entry.Value.Values.Any(v => entry.Key == Layer.Elevation ? v > 0 : v >= 0)))
            throw new InvalidDataException("所有图层在选区内均无有效数据。");

        var cells = new Tile[cols * rows];
        var reaches = new double[]?[cells.Length];
        var indices = new List<int>(120);
        var votes = new Dictionary<int, int>();
        var landHeights = new List<double>(120);
        var elevation = layers.GetValueOrDefault(Layer.Elevation);
        var hydro = layers.GetValueOrDefault(Layer.Water);
        var features = layers.GetValueOrDefault(Layer.Features);
        var landCover = layers.GetValueOrDefault(Layer.Cover);
        var settings = project.Terrain;
        var priority = settings.Priority.InOrder();
        var riverPixels = new List<int>(120);
        var riverCoverCodes = Palette.CoverCodes.Where(code => settings.Mapping.For(code).Feature == CoverFeature.River).ToHashSet();
        int Vote(Layer role, out int rivers, bool landSamplesOnly = false)
        {
            rivers = 0;
            if (!layers.TryGetValue(role, out var raster)) return -1;
            votes.Clear();
            var waterMask = landSamplesOnly ? layers.GetValueOrDefault(Layer.Water) : null;
            foreach (int i in indices)
            {
                if (waterMask?.Values[i] is 1 or 2) continue;
                int v = raster.Values[i];
                if (v < 0) continue;
                if (role == Layer.Features && v is >= 46 and <= 48) { rivers++; continue; }
                votes[v] = votes.GetValueOrDefault(v) + 1;
                if ((role == Layer.Water && v == 3) || (role == Layer.Cover && riverCoverCodes.Contains(v))) rivers++;
            }
            if (votes.Count == 0) return -1;
            if (role == Layer.Water)
            {
                int marine = votes.GetValueOrDefault(1), lake = votes.GetValueOrDefault(2);
                return settings.IsWater(marine + lake, votes.Values.Sum()) ? (marine >= lake ? 1 : 2) : 0;
            }
            int best = -1, maximum = 0;
            foreach (var (v, n) in votes)
                if (n > maximum || (n == maximum && v < best)) { best = v; maximum = n; }
            return best;
        }
        double sx = (double)width / worldWidth, sy = (double)height / worldHeight;
        progress?.Report("采样目标六角格");
        for (int i = 0; i < cells.Length; i++)
        {
            if (i % cols == 0) cancel.ThrowIfCancellationRequested();
            BattleHexGrid.CellCenter(i % cols, i / cols, out int cx, out int cy);
            indices.Clear();
            int top = Math.Max(0, (int)Math.Floor((cy - 40) * sy)), bottom = Math.Min(height - 1, (int)((cy + 40) * sy));
            for (int y = top; y <= bottom; y++)
            {
                double dy = Math.Abs((y + .5) / sy - cy);
                if (dy > 40) continue;
                double xspan = 46 - 23 * dy / 40;
                int left = Math.Max(0, (int)Math.Ceiling((cx - xspan) * sx - .5));
                int right = Math.Min(width - 1, (int)Math.Floor((cx + xspan) * sx - .5));
                for (int x = left; x <= right; x++) indices.Add(y * width + x);
            }
            if (indices.Count == 0) indices.Add(Math.Clamp((int)(cy * sy), 0, height - 1) * width + Math.Clamp((int)(cx * sx), 0, width - 1));
            var c = cells[i] = new Tile();
            landHeights.Clear();
            if (elevation != null)
            {
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity, sum = 0;
                int n = 0;
                foreach (int idx in indices)
                {
                    double h = elevation.Metres(idx);
                    if (!double.IsFinite(h)) continue;
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h); sum += h; n++;
                    if (settings.UseLocalRelief && IsLandSample(hydro?.Values[idx] ?? -1, landCover?.Values[idx] ?? -1, h, settings.SeaLevelMetres))
                        landHeights.Add(h);
                }
                if (n > 0) { c.Elevation = sum / n; c.Relief = hi - lo; }
            }
            int water = Vote(Layer.Water, out int riverVotes);
            int cover = Vote(Layer.Cover, out int coverRivers);
            var coverRule = settings.Mapping.For(cover);
            // Consume this layer's histogram before Vote reuses it for the next layer.
            c.CoverFeature = cover >= 0 && settings.ForestPercent is decimal forestPercent
                ? ForestByCoverage(votes, settings.Mapping, forestPercent) : coverRule.Feature;
            int ground = Vote(Layer.Ground, out _);
            int feature = Vote(Layer.Features, out int riverFeatures);
            c.Water = water >= 0 ? water is 1 or 2 : cover == 80 || (cover < 0 && c.Elevation < settings.SeaLevelMetres);
            if (!c.Water && landHeights.Count > 0)
            {
                landHeights.Sort();
                c.LandMedian = Percentile(landHeights, .5);
                c.Relief = Percentile(landHeights, .9) - Percentile(landHeights, .1);
            }
            int threshold = settings.RiverThreshold(indices.Count);
            c.River = !c.Water && (riverVotes >= threshold || riverFeatures >= threshold || coverRivers >= threshold);
            if (c.River)
            {
                // Measure the original channel even through cells that become water.
                // Its neighbouring land sprites will keep their openings towards it.
                riverPixels.Clear();
                foreach (int idx in indices)
                    if (hydro?.Values[idx] == 3 || features?.Values[idx] is >= 46 and <= 48 ||
                        (coverRivers > 0 && riverCoverCodes.Contains(landCover!.Values[idx])))
                        riverPixels.Add(idx);
                reaches[i] = RiverNetwork.Measure(riverPixels, width, sx, sy, cx, cy);
                c.RiverWater = settings.ConvertRiver(riverPixels.Count, indices.Count);
                c.Water = c.RiverWater;
            }
            if (!project.LandProvincesOnly || !c.Water)
                c.Province = Vote(Layer.Provinces, out _, project.LandProvincesOnly);
            c.Ground = ground >= 0 ? ground : coverRule.Ground;
            if (c.Water) continue;
            if (ground < 0 && settings.SnowLineMetres is int snowLine && c.Elevation >= snowLine) c.Ground = 3;
            c.Feature = feature;
        }
        for (int i = 0; i < cells.Length; i++)
        {
            if (i % cols == 0) cancel.ThrowIfCancellationRequested();
            var c = cells[i];
            if (c.Water) continue;
            int tier = settings.UseLocalRelief ? LocalTier(cells, i, cols, rows, settings)
                : settings.ElevationTier(c.Elevation, c.Relief);
            c.Feature = SelectFeature(c, tier, priority);
            if (c.Feature < 0) c.Feature = c.Ground == 2 ? settings.DesertFeature(i % cols, i / cols) : 0;
            c.River = c.Feature == 46;
            if (!c.River) reaches[i] = null;
        }
        progress?.Report("生成 BTL 文档和省份锚点");
        var doc = EmptyBattle(cols, rows);
        var banks = RiverNetwork.Connect(cols, rows, reaches, i => cells[i].Water && !cells[i].RiverWater);
        var (mouths, unplaced) = RiverMouths.Place(cols, rows, banks, i => cells[i].Water, cancel);
        var terrain = new List<TerrainEdits.Cell>(cells.Length);
        var counts = new Dictionary<string, int> { ["land"] = 0, ["water"] = 0, ["river"] = 0, ["riverWater"] = 0,
            ["riverMouth"] = 0, ["riverMouthUnplaced"] = unplaced,
            ["forest"] = 0, ["mountainHill"] = 0, ["hill"] = 0, ["lowMountain"] = 0, ["highMountain"] = 0,
            ["desert"] = 0, ["snow"] = 0, ["dune"] = 0, ["cactus"] = 0 };
        for (int i = 0; i < cells.Length; i++)
        {
            var c = cells[i];
            if (i % cols == 0) cancel.ThrowIfCancellationRequested();
            var cell = new TerrainEdits.Cell { Terrain = (ushort)(c.Ground | (c.Water ? 0x0200 : 0)) };
            counts[c.Water ? "water" : "land"]++;
            if (c.RiverWater) counts["riverWater"]++;
            if (!c.Water && c.Ground == 2) counts["desert"]++;
            if (!c.Water && c.Ground == 3) counts["snow"]++;
            if (mouths[i] is { } mouth)
            {
                cell.Decor = FrontEdit.StructFromFbs(doc.Context, "TerrainLayer", RiverMouths.TerrainId,
                    mouth.Variant, mouth.Dx, mouth.Dy);
                cell.Terrain |= 0x0400;
                counts["riverMouth"]++;
            }
            if (c.Feature != 0)
            {
                int id = c.Feature, variant = 0;
                if (c.River)
                {
                    counts["river"]++;
                    (id, variant) = RiverNetwork.Sprite(banks[i]);
                }
                else if (id is >= 21 and <= 25) { counts[id == 25 ? "cactus" : "forest"]++; variant = id is 22 or 25 ? 2 : 3; }
                else if (id == 52) counts["dune"]++;
                else if (id is >= 31 and <= 42 or 44)
                {
                    counts["mountainHill"]++;
                    counts[id is 31 or 34 or 37 or 40 ? "hill" : id is 32 or 35 or 38 or 41 ? "lowMountain" : "highMountain"]++;
                }
                var attr = FrontEdit.StructFromFbs(doc.Context, "TerrainLayer", (byte)id, (byte)variant, (sbyte)0, (sbyte)0);
                cell.Terrain |= 0x0800;
                cell.Main = attr;
            }
            terrain.Add(cell);
        }
        TerrainEdits.Store(doc, terrain);
        var anchors = new Dictionary<int, int>();
        if (layers.ContainsKey(Layer.Provinces))
        {
            var regions = new StrategicMap(doc);
            regions.Enable(true);
            var partition = new Dictionary<int, int[]>();
            foreach (var group in Enumerable.Range(0, cells.Length).Where(i => cells[i].Province > 0).GroupBy(i => cells[i].Province))
            {
                cancel.ThrowIfCancellationRequested();
                var ids = group.ToArray();
                int anchor = BattleHexGrid.NearestToCentroid(ids, cols);
                partition.Add(anchor, ids);
                anchors.Add(group.Key, anchor);
            }
            regions.InitializePartition(partition);
        }
        counts["provinces"] = anchors.Count;
        return new(doc, cols, rows, anchors, counts);
    }

    static int SelectFeature(Tile c, int tier, FeatureSource[] priority)
    {
        foreach (var source in priority)
        {
            switch (source)
            {
                case FeatureSource.River when c.River: return 46;
                case FeatureSource.Painted when c.Feature >= 0: return c.Feature;
                case FeatureSource.Mountains when tier >= 2:
                case FeatureSource.Hills when tier == 1: return CoverMapping.Mountain(c.Ground, tier);
                case FeatureSource.LandCover:
                    int id = CoverMapping.TerrainId(c.CoverFeature, c.Ground);
                    if (id != 0) return id;
                    break;
            }
        }
        return -1;
    }

    static CoverFeature ForestByCoverage(Dictionary<int, int> votes, CoverMapping mapping, decimal percent)
    {
        Span<int> forestVotes = stackalloc int[4];
        forestVotes.Clear();
        int total = 0, trees = 0, otherCode = -1, otherCount = 0;
        foreach (var (code, count) in votes)
        {
            total += count;
            var feature = mapping.For(code).Feature;
            if (CoverMapping.IsForest(feature))
            {
                trees += count;
                forestVotes[(int)feature - (int)CoverFeature.Forest] += count;
            }
            else if (count > otherCount || (count == otherCount && code < otherCode))
            {
                otherCode = code;
                otherCount = count;
            }
        }
        if (trees == 0 || trees * 100 < total * percent) return mapping.For(otherCode).Feature;
        int best = 0;
        for (int i = 1; i < forestVotes.Length; i++)
            if (forestVotes[i] > forestVotes[best]) best = i;
        return (CoverFeature)((int)CoverFeature.Forest + best);
    }

    static bool IsLandSample(int water, int cover, double height, int seaLevel)
    {
        if (water >= 0) return water is not (1 or 2);
        return cover >= 0 ? cover != 80 : height >= seaLevel;
    }

    static double Percentile(List<double> sorted, double fraction)
    {
        double position = (sorted.Count - 1) * fraction;
        int lower = (int)position;
        return sorted[lower] + (position - lower) * (sorted[(int)Math.Ceiling(position)] - sorted[lower]);
    }

    static int LocalTier(Tile[] cells, int index, int cols, int rows, TerrainSettings settings)
    {
        var tile = cells[index];
        if (!double.IsFinite(tile.LandMedian)) return 0;
        double sum = 0;
        int count = 0;
        for (int d = 0; d < 6; d++)
        {
            int n = BattleHexGrid.NeighborIndex(cols, rows, index, d);
            if (n < 0 || !double.IsFinite(cells[n].LandMedian)) continue;
            sum += cells[n].LandMedian;
            count++;
        }
        // Along a tight crop or on a small island the available neighbours may
        // all lie on one side. Use the within-cell measurement on its own there.
        double relativeHeight = count >= 3 ? tile.LandMedian - sum / count : 0;
        return settings.LocalTier(tile.Relief, relativeHeight);
    }

    static void DecodeClasses(Layer role, RasterPixels layer)
    {
        var cache = new Dictionary<int, int>();
        for (int i = 0; i < layer.Values.Length; i++)
        {
            int color = layer.Values[i];
            if (!cache.TryGetValue(color, out int mapped))
            {
                mapped = role switch
                {
                    Layer.Water => Palette.WaterClass(color),
                    Layer.Ground => Palette.GroundClass(color),
                    Layer.Features => Palette.FeatureClass(color),
                    Layer.Cover => Palette.CoverClass(color),
                    _ => color
                };
                if (mapped == -2) throw new InvalidDataException($"{Palette.Title(role)} 存在未定义颜色 #{color:X6}。请按窗口图例使用纯色或灰度分类值。");
                cache.Add(color, mapped);
            }
            layer.Values[i] = mapped;
        }
    }

    // Same empty battle tables and empty FlexBuffers as the desktop NewMap factory.
    // The generator is loadable without a reference to the editor executable.
    static BtlFrontDocument EmptyBattle(int cols, int rows)
    {
        var root = BtlFrontJson.NewTable();
        var context = SoftSchema.DefaultContext;
        if (WideMapBtl.Needed(cols, rows)) context = context.WithWideProvinceIndices();
        var doc = new BtlFrontDocument { Root = root, Context = context };
        FrontEdit.SetScalar(root, 0, "u16", (ushort)1);
        var map = FrontEdit.EnsureTable(root, 1);
        map.F[0] = FrontEdit.StructFromFbs(doc.Context, "MapBounds", (ushort)cols, (ushort)rows, (ushort)0, (ushort)0, (ushort)cols, (ushort)rows);
        FrontEdit.SetScalar(map, 1, "u8", (byte)0);
        foreach (var (slot, field, type) in new[] { (2, 0, "table"), (3, 1, "table"), (4, 0, "table"), (5, 0, "table"), (6, 0, "table"), (7, 1, "table"), (8, 7, "u16"), (9, 0, "table") })
            FrontEdit.EnsureVec(FrontEdit.EnsureTable(root, slot), field, type);
        var region = FrontEdit.EnsureTable(root, 7);
        FrontEdit.SetScalar(region, 0, "string", "NewMap");
        foreach (int field in new[] { 2, 3 })
        {
            var vector = FrontEdit.EnsureVec(region, field, "u8");
            foreach (byte item in new byte[] { 0, 0, 40, 1 }) vector.V.Add(item);
        }
        FrontEdit.EnsureTable(root, 11);
        return doc;
    }

    public static void Save(GeneratedMap map, string path)
    {
        string absolute = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(absolute)!, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            FrontToBtl.ToFile(map.Document, temporary);
            var check = BtlToFront.FromFile(temporary);
            if (!check.Ok || check.HasUnresolvedData)
                throw new InvalidDataException("生成的 BTL 未通过回读校验：" + string.Join(" / ", check.Issues));
            File.Move(temporary, absolute, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
