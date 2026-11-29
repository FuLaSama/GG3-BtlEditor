using System.Diagnostics;
using BtlCore.Fb;
using BtlMapRenderer;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using SkiaSharp;

internal static class Program
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Main(string[] args)
    {
        bool useGpu = args.Contains("--gpu");
        using var window = useGpu ? new NativeWindow(new NativeWindowSettings
        {
            StartVisible = false, StartFocused = false, ClientSize = new(32, 32),
            API = ContextAPI.OpenGL, APIVersion = new Version(3, 3)
        }) : null;
        window?.MakeCurrent();
        using var gl = useGpu ? GRGlInterface.Create() : null;
        using var gpu = useGpu ? GRContext.CreateGl(gl) ?? throw new Exception("Skia GPU initialization failed") : null;
        if (useGpu) Console.WriteLine("GPU: " + OpenTK.Graphics.OpenGL4.GL.GetString(OpenTK.Graphics.OpenGL4.StringName.Renderer));
        string[] paths = args.Where(s => s != "--gpu").ToArray();
        if (paths.Length is not (0 or 2 or 3)) throw new ArgumentException("[--gpu] [GameData map.btl [output-directory]]");
        using (var assets = Fixtures.Assets())
        {
            var scene = Fixtures.Scene();
            Verify(scene, assets, gpu);
            ExactPixels(scene, assets, gpu);
            InvalidateAcrossBoundary(scene, assets, gpu);
        }
        if (paths.Length >= 2)
        {
            var converted = BtlToFront.FromFile(paths[1]);
            Check(converted.Ok, string.Join(Environment.NewLine, converted.Issues));
            var scene = MapScene.FromDocument(converted.Document);
            using var assets = new MapAssets(key => File.Exists(Path.Combine(paths[0], key)) ? File.OpenRead(Path.Combine(paths[0], key)) : null);
            Console.WriteLine($"{Path.GetFileName(paths[1])}: {scene.Width} x {scene.Height}");
            Verify(scene, assets, gpu);
            Benchmark(scene, assets, gpu, paths.ElementAtOrDefault(2));
        }
        Console.WriteLine("PASS");
    }

    private static SKSurface Surface(SKSizeI size, GRContext? gpu)
    {
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var surface = gpu == null ? SKSurface.Create(info) : SKSurface.Create(gpu, true, info);
        return surface ?? throw new Exception("Surface allocation failed");
    }

    private static SKBitmap Read(SKSurface surface)
    {
        using var image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    private static MapCamera Centered(MapScene scene, int index, SKSizeI size, float zoom)
    {
        var p = scene.Center(index);
        return new(zoom, new(size.Width / 2f - p.X * zoom, size.Height / 2f - p.Y * zoom));
    }

    private static void Verify(MapScene scene, MapAssets assets, GRContext? gpu)
    {
        var size = new SKSizeI(880, 560);
        int center = scene.Height / 2 * scene.Width + scene.Width / 2;
        var camera = Centered(scene, center, size, .75f);
        var anchor = new SKPoint(137, 225);
        Check((camera.ToWorld(anchor) - camera.ZoomAt(anchor, .19f).ToWorld(anchor)).Length < .01, "zoom anchor moved");
        for (int i = 0; i < scene.Width * scene.Height; i++)
            Check(scene.HitTest(camera.ToWorld(camera.ToScreen(scene.Center(i)))) == i, $"pick cell {i}");
        Check(scene.HitTest(new(-1, 40)) == -1 && scene.HitTest(new(1, 1)) == -1, "picked outside hexagon");
        Check(scene.HitTest(new(184, 80)) == 0 && scene.HitTest(new(185, 81)) == 1, "shared sloped edge");
        using var surface = Surface(size, gpu);
        using var renderer = new MapRenderer(scene, assets);
        using var target = surface.Snapshot();
        Check(target.IsTextureBacked == (gpu != null), "unexpected target backend");
        foreach (var mode in new[] { MapStyle.Hexagons, MapStyle.Textures })
        {
            var initial = Frame(camera);
            Check(initial.BuiltChunks > 0, "empty first draw");
            var warm = Frame(camera);
            Check(warm.BuiltChunks == 0 && warm.DrawnChunks == initial.DrawnChunks, "warm frame rebuilt");
            using var before = Read(surface);
            Check(Frame(camera, center, true).BuiltChunks == 0, "overlay rebuilt terrain");
            using var selected = Read(surface);
            Check(!before.GetPixelSpan().SequenceEqual(selected.GetPixelSpan()), "selection invisible");
            var tile = scene[center];
            scene.ReplaceTile(center, tile with { Terrain = (ushort)(tile.Terrain ^ 0x0200), Main = default, Building = default });
            Check(Frame(camera).BuiltChunks > 0, "edit did not invalidate");
            using var edited = Read(surface);
            Check(!before.GetPixelSpan().SequenceEqual(edited.GetPixelSpan()), "edited tile invisible");
            using (var fresh = new MapRenderer(scene, assets))
            {
                surface.Canvas.Clear(SKColors.Black);
                fresh.Draw(surface.Canvas, size, camera, mode, gpu: gpu);
                using var expected = Read(surface);
                Check(edited.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()), "stale pixels after edit");
            }
            scene.ReplaceTile(center, tile);
            Frame(camera);
            using var restored = Read(surface);
            Check(before.GetPixelSpan().SequenceEqual(restored.GetPixelSpan()), "undo pixels differ");
            var moved = camera.Pan(117, -83).ZoomAt(anchor, .32f);
            Frame(moved);
            using var afterPan = Read(surface);
            renderer.ReleaseCache();
            int prepared = 0;
            int added;
            while ((added = renderer.Prepare(size, moved, mode, 1, gpu)) != 0)
            {
                Check(added == 1 && ++prepared <= 48, "idle preparation exceeded budget or failed to converge");
            }
            Check(prepared > 0 && Frame(moved).BuiltChunks == 0, "prewarmed zoom missed cache");
            using var cold = Read(surface);
            Check(afterPan.GetPixelSpan().SequenceEqual(cold.GetPixelSpan()), "pan/zoom differs after resetting cache");
            var off = Frame(new(1, new(100000, 100000)));
            Check(off.DrawnChunks == 0, "offscreen map still drew chunks");

            FrameStats Frame(MapCamera cam, int pick = -1, bool units = false)
            {
                surface.Canvas.Clear(SKColors.Black);
                return renderer.Draw(surface.Canvas, size, cam, mode, pick, gpu, units);
            }
        }
        using var tiny = new MapRenderer(scene, assets, maxChunks: 2);
        var bounded = tiny.Draw(surface.Canvas, size, camera, MapStyle.Hexagons, gpu: gpu);
        Check(bounded.DrawnChunks > 2 && bounded.ResidentChunks == 2, "cache capacity ignored");
        Console.WriteLine("  geometry, culling, cache limits, overlays, edits/undo and cold redraw: OK");
    }

    private static void ExactPixels(MapScene scene, MapAssets assets, GRContext? gpu)
    {
        var size = new SKSizeI(730, 450);
        using var renderer = new MapRenderer(scene, assets);
        using var surface = Surface(size, gpu);
        var camera = new MapCamera();
        surface.Canvas.Clear(SKColors.Black);
        renderer.Draw(surface.Canvas, size, camera, MapStyle.Textures, gpu: gpu);
        using var pixels = Read(surface);
        Check(pixels.GetPixel(92, 80) == Fixtures.Land, "base color");
        Check(pixels.GetPixel(230, 160) == Fixtures.Tree, "feature anchor and atlas coordinates");
        Check(pixels.GetPixel(368, 80) == Fixtures.Town, "building should cover terrain");
        Check(pixels.GetPixel(506, 160) == Fixtures.Sea, "coast green channel should reveal sea");
        Check(pixels.GetPixel(82, 240) == Fixtures.Snow, "different climate");
        Check(pixels.GetPixel(208, 241) == Fixtures.Snow, "red mask extends over the adjacent hex");
        Check(pixels.GetPixel(420, 80) == Fixtures.Rock, "atlas batch order and signed offset");
        renderer.Draw(surface.Canvas, size, camera, MapStyle.Textures, gpu: gpu, showUnits: true);
        using var units = Read(surface);
        Check(units.GetPixel(92, 80) == Fixtures.Unit, "unit overlay");
        renderer.Draw(surface.Canvas, size, camera, MapStyle.Textures, gpu: gpu, layers: MapLayers.Forts);
        using var hiddenTown = Read(surface);
        Check(hiddenTown.GetPixel(368, 80) == Fixtures.Tree, "forts-only view still draws buildings");
        renderer.Draw(surface.Canvas, size, camera, MapStyle.Textures, gpu: gpu, layers: MapLayers.Buildings);
        using var townAgain = Read(surface);
        Check(townAgain.GetPixel(368, 80) == Fixtures.Town, "switching site layers reused the wrong cache");
        Console.WriteLine("  independent color, atlas, blend, depth and overlay samples: OK");
    }

    private static void Benchmark(MapScene scene, MapAssets assets, GRContext? gpu, string? output)
    {
        var size = new SKSizeI(1024, 640);
        using var surface = Surface(size, gpu);
        using var renderer = new MapRenderer(scene, assets);
        var camera = Centered(scene, scene.Height / 2 * scene.Width + scene.Width / 2, size, .55f);
        foreach (var mode in new[] { MapStyle.Hexagons, MapStyle.Textures })
        {
            var times = new List<double>();
            int built = 0;
            for (int i = 0; i < 100; i++)
            {
                var cam = camera.Pan(i * 4, i * 2).ZoomAt(new(512, 320), .55f + .06f * MathF.Sin(i * .08f));
                var timer = Stopwatch.StartNew();
                surface.Canvas.Clear(new SKColor(32,34,30));
                var stats = renderer.Draw(surface.Canvas, size, cam, mode, gpu: gpu, showUnits: true);
                gpu?.Flush(true, true);
                timer.Stop();
                if (i == 0) Console.WriteLine($"  {mode} empty chunk cache, warm assets: {timer.Elapsed.TotalMilliseconds:F2} ms ({stats.BuiltChunks} chunks)");
                else { times.Add(timer.Elapsed.TotalMilliseconds); built += stats.BuiltChunks; }
            }
            times.Sort();
            Console.WriteLine($"  {mode} 99 moving frames: median {times[49]:F2} ms, p95 {times[94]:F2} ms, max {times[^1]:F2} ms; {built} chunks built");
            if (output != null)
            {
                Directory.CreateDirectory(output);
                using var snapshot = surface.Snapshot();
                using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
                using var file = File.Create(Path.Combine(output, mode + ".png"));
                png.SaveTo(file);
            }
            foreach (float zoom in new[] { .45f, .23f, .12f })
            {
                var timer = Stopwatch.StartNew();
                var next = camera.ZoomAt(new(512, 320), zoom);
                surface.Canvas.Clear(SKColors.Black);
                var stats = renderer.Draw(surface.Canvas, size, next, mode, gpu: gpu, showUnits: true);
                gpu?.Flush(true, true);
                Console.WriteLine($"  {mode} jump to {zoom:F2}x: {timer.Elapsed.TotalMilliseconds:F2} ms, {stats.BuiltChunks} new chunks");
                Check(renderer.Draw(surface.Canvas, size, next, mode, gpu: gpu).BuiltChunks == 0, "zoom level was not cached");
            }
        }
    }

    private static void InvalidateAcrossBoundary(MapScene scene, MapAssets assets, GRContext? gpu)
    {
        var size = new SKSizeI(1024, 420);
        using var surface = Surface(size, gpu);
        using var renderer = new MapRenderer(scene, assets);
        var cam = new MapCamera();
        Frame(cam);
        var distant = cam.Pan(-4096, 0);
        Frame(distant);
        var old = scene[3]; // center x=506; a positive sprite offset spills into the next 512px chunk
        scene.ReplaceTile(3, old with { Decor = new(31, 0, 20, 0) });
        Check(Frame(distant).BuiltChunks == 0, "editing rebuilt a distant chunk");
        Check(Frame(cam).BuiltChunks > 0, "boundary edit not redrawn");
        using var border = Read(surface);
        Check(border.GetPixel(546, 160) == Fixtures.Rock, "cross-chunk sprite missing");
        scene.ReplaceTile(3, old);
        Frame(cam);
        using var removed = Read(surface);
        Check(removed.GetPixel(546, 160) == Fixtures.Sea, "deleted sprite left stale pixels in adjacent chunk");
        var unit = scene[0];
        scene.ReplaceTile(0, unit with { Unit = default });
        Check(Frame(cam, true).BuiltChunks == 0, "unit edit rebuilt terrain");
        using var noUnit = Read(surface);
        Check(noUnit.GetPixel(92, 80) == Fixtures.Land, "removed unit still in overlay index");
        scene.ReplaceTile(0, unit);
        Check(Frame(cam, true).BuiltChunks == 0, "unit insertion rebuilt terrain");
        using var withUnit = Read(surface);
        Check(withUnit.GetPixel(92, 80) == Fixtures.Unit, "inserted unit missing");
        Console.WriteLine("  cross-chunk edits, distant cache retention and independent unit overlay: OK");
        FrameStats Frame(MapCamera c, bool units = false)
        {
            surface.Canvas.Clear(SKColors.Black);
            return renderer.Draw(surface.Canvas, size, c, MapStyle.Textures, gpu: gpu, showUnits: units);
        }
    }
}
