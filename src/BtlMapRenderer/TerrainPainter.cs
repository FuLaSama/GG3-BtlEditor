using BtlCore.Front;
using SkiaSharp;

namespace BtlMapRenderer;

/// <summary>Draws one cache miss in HD map coordinates. Chunk borders never change game layer order.</summary>
internal sealed class TerrainPainter(SKCanvas canvas, MapScene scene, SKPath hex, SKRect bounds, MapAssets? resources)
{
    private readonly record struct Cell(int Index, SKPoint Center, MapTile Tile);
    private readonly record struct Sprite(Slice Slice, SKRect Dest, bool Mirror, int Group, int Depth, int Layer, int Slot, int Index);
    private MapAssets Assets => resources!;

    private IEnumerable<Cell> Cells(int margin)
    {
        int col0 = Math.Max(0, (int)MathF.Floor((bounds.Left - margin - MapGeometry.Radius) / MapGeometry.ColumnStep));
        int row0 = Math.Max(0, (int)MathF.Floor((bounds.Top - margin - MapGeometry.RowStep) / MapGeometry.RowStep));
        int col1 = Math.Min(scene.Width - 1, (int)MathF.Ceiling((bounds.Right + margin) / MapGeometry.ColumnStep));
        int row1 = Math.Min(scene.Height - 1, (int)MathF.Ceiling((bounds.Bottom + margin) / MapGeometry.RowStep));
        for (int row = row0; row <= row1; row++)
        for (int col = col0; col <= col1; col++)
        {
            int index = row * scene.Width + col;
            yield return new(index, scene.Center(index), scene[index]);
        }
    }

    public void Draw(MapStyle style, MapLayers layers)
    {
        using var paint = new SKPaint();
        if (style == MapStyle.Hexagons)
        {
            using var grid = new SKPath();
            foreach (var cell in Cells(MapGeometry.Radius + 2))
            {
                canvas.Save();
                canvas.Translate(cell.Center);
                paint.Color = layers.HasFlag(MapLayers.DecorationColors) ? DecorationColor(cell.Tile) : HexColor(cell.Tile);
                canvas.DrawPath(hex, paint);
                canvas.Restore();
                grid.AddPath(hex, cell.Center.X, cell.Center.Y);
            }
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1.6f;
            paint.Color = new(15, 23, 42, 90);
            canvas.DrawPath(grid, paint);
            return;
        }

        var baseMeshes = new List<SKPoint>?[6];
        var shores = new List<(Cell Cell, int Bits)>();
        var blends = new List<Cell>();
        var sprites = new List<Sprite>();
        using var path = new SKPath();
        foreach (var cell in Cells(Assets.Reach))
        {
            var tile = cell.Tile;
            NeighborInfo(cell, out int seaBits, out bool differs);
            bool shore = tile.Sea && seaBits != 63;
            if (Touches(cell.Center, MapGeometry.Radius))
            {
                if (shore) shores.Add((cell, seaBits));
                int type = tile.Sea && !shore ? 5 : Math.Min(4, tile.Climate);
                var mesh = baseMeshes[type] ??= new();
                foreach (var vertex in HexTriangles) mesh.Add(vertex + cell.Center);
            }
            if ((!tile.Sea || shore) && tile.Climate != scene.DefaultClimate && differs) blends.Add(cell);
            CollectSprites(cell, sprites, layers);
        }
        for (int climate = 0; climate < 5; climate++) DrawBase(climate);
        foreach (var cell in blends) DrawClimate(cell, paint);
        DrawBase(5);
        foreach (var shore in shores) DrawCoast(shore.Cell, shore.Bits, path, paint);
        DrawSprites(sprites, paint);

        void DrawBase(int type)
        {
            if (baseMeshes[type] is not { } points) return;
            // Vertices are in world coordinates, so repeating ground textures line up across chunks.
            using var mesh = SKVertices.CreateCopy(SKVertexMode.Triangles, points.ToArray(), null, null);
            paint.Shader = Assets.Base(type);
            canvas.DrawVertices(mesh, SKBlendMode.Modulate, paint);
            paint.Shader = null;
        }
    }

    private static readonly SKPoint[] HexTriangles = MakeHexTriangles();
    private static SKPoint[] MakeHexTriangles()
    {
        var offsets = BattleHexGrid.HexFill;
        var triangles = new List<SKPoint>(12);
        for (int i = 1; i < 5; i++)
        {
            triangles.Add(Vertex(0));
            triangles.Add(Vertex(i));
            triangles.Add(Vertex(i + 1));
        }
        return triangles.ToArray();
        SKPoint Vertex(int i) => new(offsets[2 * i] * BattleHexGrid.Scale, offsets[2 * i + 1] * BattleHexGrid.Scale);
    }

    private bool Touches(SKPoint p, int reach) => bounds.IntersectsWith(new(p.X - reach, p.Y - reach, p.X + reach, p.Y + reach));

    // Unit icons stay separate so switching the overlay does not invalidate terrain.
    public void DrawUnits()
    {
        using var paint = new SKPaint { IsAntialias = true };
        foreach (int index in scene.VisibleUnits(bounds))
        {
            var cell = new Cell(index, scene.Center(index), scene[index]);
            var unit = cell.Tile.Unit;
            if (resources?.UnitIcon(unit) is { } icon)
            {
                float scale = Math.Min(132f / icon.Width, 112f / icon.Height);
                float w = icon.Width * scale, h = icon.Height * scale;
                canvas.Save();
                canvas.Translate(cell.Center);
                if (!cell.Tile.FacesRight) canvas.Scale(-1, 1);
                canvas.DrawImage(icon, SKRect.Create(-w / 2, -h / 2, w, h));
                canvas.Restore();
            }
            else
            {
                paint.Color = unit.Side switch { UnitSide.Enemy => SKColors.Crimson, UnitSide.Neutral => SKColors.SlateGray, _ => SKColors.RoyalBlue };
                canvas.DrawCircle(cell.Center, 20, paint);
            }
        }
    }

    private void NeighborInfo(Cell cell, out int seaBits, out bool differentClimate)
    {
        seaBits = 0;
        differentClimate = false;
        for (int d = 0; d < 6; d++)
        {
            int i = BattleHexGrid.NeighborIndex(scene.Width, scene.Height, cell.Index, d);
            if (i < 0 || scene[i].Sea) seaBits |= 1 << d;
            if (i >= 0 && scene[i].Climate != cell.Tile.Climate) differentClimate = true;
        }
    }

    private static SKColor DecorationColor(MapTile tile)
    {
        static bool IsDecoration(byte id) => id is >= 49 and < 100;
        int id = IsDecoration(tile.Decor.Id) ? tile.Decor.Id : IsDecoration(tile.Main.Id) ? tile.Main.Id :
            IsDecoration(tile.Secondary.Id) ? tile.Secondary.Id : 0;
        return id switch
        {
            0 => new(248,250,252), 49 => new(204,251,241), 50 => new(254,243,199),
            51 => new(217,249,157), 52 => new(254,240,138), 53 => new(254,215,170),
            54 => new(187,247,208), 55 => new(224,242,254), 56 => new(253,230,138), _ => new(233,213,255)
        };
    }

    private SKColor HexColor(MapTile tile)
    {
        int ground = tile.Climate switch { 2 => 3, 3 => 2, _ => 0 };
        int type = tile.Sea ? 1 : resources?.TerrainType(tile.Main.Id) ?? tile.Main.Id switch
        {
            >= 11 and <= 14 => 4, >= 21 and <= 25 => 6, 31 or 34 or 37 or 40 => 7,
            32 or 35 or 38 or 41 => 8, 33 or 36 or 39 or 42 or 44 => 9, _ => ground
        };
        return (type == 10 ? ground : type) switch
        {
            0 => new(220,252,231), 1 => new(191,219,254), 2 => new(248,250,252), 3 => new(254,240,138),
            4 => new(163,230,53), 6 => new(34,197,94), 7 => new(253,186,116), 8 => new(156,163,175),
            9 => new(75,85,99), _ => new(241,245,249)
        };
    }

    // The game stores opacity in red, and the amount of visible sea in green.
    private static readonly SKColorFilter RedAlpha = ChannelAlpha(0);
    private static readonly SKColorFilter GreenAlpha = ChannelAlpha(1);
    private static SKColorFilter ChannelAlpha(int channel)
    {
        var matrix = new float[20];
        matrix[15 + channel] = 1;
        return SKColorFilter.CreateColorMatrix(matrix);
    }

    private SKShader Positioned(Slice slice, float x, float y) => Assets.Image(slice.Sheet).ToShader(
        SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, SKMatrix.CreateTranslation(x - slice.Source.Left, y - slice.Source.Top));

    private void DrawClimate(Cell cell, SKPaint paint)
    {
        int variant = Math.Min((cell.Tile.Terrain & 255) >> 3, 11) + 1;
        if (!Assets.Masks.TryGetValue($"mask{variant:00}.png", out var mask)) return;
        float x = cell.Center.X - mask.AnchorX, y = cell.Center.Y - mask.AnchorY;
        var dst = SKRect.Create(x, y, mask.Source.Width, mask.Source.Height);
        if (!bounds.IntersectsWith(dst)) return;
        using var m = Positioned(mask, x, y);
        using var opacity = m.WithColorFilter(RedAlpha);
        using var shader = SKShader.CreateCompose(Assets.Base(Math.Min(4, cell.Tile.Climate)), opacity, SKBlendMode.DstIn);
        paint.Shader = shader;
        paint.BlendMode = SKBlendMode.SrcATop;
        canvas.DrawRect(dst, paint);
        paint.BlendMode = SKBlendMode.SrcOver;
        paint.Shader = null;
    }

    private void DrawCoast(Cell cell, int bits, SKPath path, SKPaint paint)
    {
        string stem = $"{((cell.Tile.Terrain & 0x2000) != 0 ? "B" : "A")}{bits + 1:000}";
        string key = stem + ".png";
        if ((cell.Tile.Main.Variant & 1) != 0 && Assets.Coasts.ContainsKey(stem + "b.png")) key = stem + "b.png";
        if (!Assets.Coasts.TryGetValue(key, out var coast) || !Assets.CoastMasks.TryGetValue(key, out var mask)) return;
        float x = cell.Center.X - (int)coast.Source.Width / 2, y = cell.Center.Y - (int)coast.Source.Height / 2;
        using var m = Positioned(mask, x, y);
        using var c = Positioned(coast, x, y);
        using var opacity = m.WithColorFilter(RedAlpha);
        using var seaAmount = m.WithColorFilter(GreenAlpha);
        using var sea = SKShader.CreateCompose(Assets.Base(5), seaAmount, SKBlendMode.DstIn);
        using var shore = SKShader.CreateCompose(sea, c, SKBlendMode.Plus);
        using var shader = SKShader.CreateCompose(shore, opacity, SKBlendMode.DstIn);
        paint.Shader = shader;
        path.Rewind();
        path.AddPath(hex, cell.Center.X, cell.Center.Y);
        canvas.Save();
        canvas.ClipRect(SKRect.Create(x, y, coast.Source.Width, coast.Source.Height));
        canvas.DrawPath(path, paint);
        canvas.Restore();
        paint.Shader = null;
    }

    private void CollectSprites(Cell cell, List<Sprite> jobs, MapLayers layers)
    {
        var tile = cell.Tile;
        Feature(tile.Main, 0);
        Feature(tile.Decor, 1);
        Feature(tile.Secondary, 2);
        bool snow = tile.Climate == 3;
        var b = tile.Building;
        if (layers.HasFlag(MapLayers.Buildings) && b.Id != 0 && Assets.FindBuilding(b, snow || b.ClimateOverride == 2) is { } building)
            Anchored(building, b.Dx * 2, b.Dy * 2, 1, 11, 0);
        int fort = layers.HasFlag(MapLayers.Forts) ? tile.Fort : 0;
        if (fort is 1 or 2)
        {
            var sprite = (snow ? Assets.Forts.GetValueOrDefault($"fortification_{fort}s.png") : null)
                ?? Assets.Forts.GetValueOrDefault($"fortification_{fort}.png");
            if (sprite != null) Anchored(sprite, 0, fort == 1 ? -40 : 0, 1, 10, 0);
        }
        if (fort is >= 3 and <= 5)
        {
            var (normal, winter, dy) = fort switch { 3 => (79,88,6), 4 => (91,92,2), _ => (89,90,6) };
            var gun = (snow ? Assets.Guns.GetValueOrDefault($"{winter}.png") : null) ?? Assets.Guns.GetValueOrDefault($"{normal}.png");
            if (gun == null) return;
            int w = (int)(gun.Source.Width * .8f), h = (int)(gun.Source.Height * .8f);
            Add(gun, SKRect.Create(cell.Center.X - w / 2, cell.Center.Y - (int)(h * .72f) + (dy - 27) * 2, w, h),
                tile.FacesRight, 1, 10, 0);
        }

        void Feature(TerrainFeature feature, int order)
        {
            var (sprite, layer) = Assets.FindFeature(feature);
            if (sprite != null) Anchored(sprite, feature.Dx * 2, feature.Dy * 2, 0, layer, order);
        }
        void Anchored(Slice sprite, int dx, int dy, int group, int layer, int order) => Add(sprite,
            SKRect.Create(cell.Center.X - sprite.AnchorX + dx, cell.Center.Y - sprite.AnchorY + dy,
                sprite.Source.Width, sprite.Source.Height), false, group, layer, order);
        void Add(Slice sprite, SKRect dest, bool mirror, int group, int layer, int order)
        {
            if (bounds.IntersectsWith(dest)) jobs.Add(new(sprite, dest, mirror, group, (int)cell.Center.Y, layer, order, cell.Index));
        }
    }

    private void DrawSprites(List<Sprite> jobs, SKPaint paint)
    {
        jobs.Sort(static (a, b) => (a.Group, a.Depth, a.Layer, a.Slot, a.Index).CompareTo((b.Group, b.Depth, b.Layer, b.Slot, b.Index)));
        for (int i = 0; i < jobs.Count;)
        {
            var first = jobs[i];
            var page = Assets.Image(first.Slice.Sheet);
            int end = i + 1;
            if (CanBatch(first))
                while (end < jobs.Count && jobs[end].Slice.Sheet == first.Slice.Sheet && CanBatch(jobs[end])) end++;
            if (end > i + 1)
            {
                var rects = new SKRect[end - i];
                var positions = new SKRotationScaleMatrix[end - i];
                for (int j = i; j < end; j++)
                {
                    rects[j - i] = jobs[j].Slice.Source;
                    positions[j - i] = new(1, 0, jobs[j].Dest.Left, jobs[j].Dest.Top);
                }
                canvas.DrawAtlas(page, rects, positions, paint);
            }
            else
            {
                canvas.Save();
                if (first.Mirror) canvas.Scale(-1, 1, first.Dest.MidX, first.Dest.MidY);
                canvas.DrawImage(page, first.Slice.Source, first.Dest, paint);
                canvas.Restore();
            }
            i = end;
        }
        static bool CanBatch(Sprite sprite) => !sprite.Mirror && sprite.Dest.Width == sprite.Slice.Source.Width
            && sprite.Dest.Height == sprite.Slice.Source.Height;
    }
}
