using LayerMap.Core;

namespace LayerMap.Desktop;

internal sealed partial class ImportForm
{
    readonly SemaphoreSlim previewGate = new(1, 1);
    CancellationTokenSource? pendingPreview;
    GeneratedMap? previewMap;

    void RequestPreview(bool reloadSource = false, bool immediate = false)
    {
        pendingPreview?.Cancel();
        pendingPreview = null;
        previewMap = null;
        export.Enabled = false;
        terrainCounts.Visible = false;
        if (reloadSource)
        {
            frame = null;
            canvas.SetSource(null, project.Area);
            SetResultImage(null);
        }
        UpdateDimensions();
        if (!Enum.GetValues<Layer>().Any(k => !string.IsNullOrWhiteSpace(project.PathFor(k))))
        {
            SetResultImage(null);
            ShowPreviewHint("导入图层或打开北美示例即可预览");
            status.Text = "请选择图层";
            return;
        }

        status.Text = "正在更新 BTL 预览…";
        ShowPreviewHint(status.Text);
        var request = new CancellationTokenSource();
        pendingPreview = request;
        _ = BuildPreviewAsync(project, request, immediate);
    }

    async Task BuildPreviewAsync(MapProject snapshot, CancellationTokenSource request, bool immediate)
    {
        var token = request.Token;
        bool Current() => pendingPreview == request && !token.IsCancellationRequested && !IsDisposed && !Disposing;
        try
        {
            // Wait for the latest edit and keep at most one raster/generation job running.
            if (!immediate) await Task.Delay(200, token);
            await previewGate.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                if (frame == null)
                {
                    var source = await Task.Run(() => MapPreview.Source(snapshot, token), token);
                    if (!Current()) { source.Image.Dispose(); return; }
                    frame = source.Frame;
                    canvas.SetSource(source.Image, snapshot.Area);
                    UpdateDimensions();
                }

                var progress = new Progress<string>(message =>
                {
                    if (Current()) status.Text = "正在生成预览 · " + message;
                });
                var map = await Task.Run(() => MapGenerator.Generate(snapshot, progress, token), token);
                token.ThrowIfCancellationRequested();
                var image = await Task.Run(() => MapPreview.Render(map.Document, token), token);
                if (!Current()) { image.Dispose(); return; }

                SetResultImage(image);
                previewHint.Visible = false;
                string mouths = $"入海口 {map.Counts["riverMouth"]} 处";
                if (map.Counts["riverMouthUnplaced"] > 0) mouths += $"（另有 {map.Counts["riverMouthUnplaced"]} 处无空装饰位）";
                terrainCounts.Text = $"宽河转水面 {map.Counts["riverWater"]} 格　{mouths}　丘陵 {map.Counts["hill"]}　矮山 {map.Counts["lowMountain"]}　高山 {map.Counts["highMountain"]}\n" +
                    $"森林 {map.Counts["forest"]}　雪地 {map.Counts["snow"]}　沙丘 {map.Counts["dune"]}　仙人掌 {map.Counts["cactus"]}";
                terrainCounts.Visible = true;
                string format = map.Document.Context.WideProvinceIndices ? "编辑器大底图（32 位省份）" : "原版 BTL";
                status.Text = $"{format}   {map.Columns} × {map.Rows} 格   陆地 {map.Counts["land"]}   水面 {map.Counts["water"]}   河流 {map.Counts["river"]}   省份 {map.Counts["provinces"]}";
                previewMap = map;
                export.Enabled = true;
            }
            finally { previewGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (Current())
            {
                SetResultImage(null);
                ShowPreviewHint(ex.Message);
                status.Text = "无法生成预览 · " + ex.Message;
            }
        }
        finally
        {
            if (pendingPreview == request) pendingPreview = null;
            request.Dispose();
        }
    }

    void SetResultImage(Bitmap? image)
    {
        var old = result.Image;
        result.Image = image;
        old?.Dispose();
    }

    void ShowPreviewHint(string text)
    {
        previewHint.Text = text;
        previewHint.Dock = result.Image == null ? DockStyle.Fill : DockStyle.Top;
        if (previewHint.Dock == DockStyle.Top) previewHint.Height = previewHint.PreferredHeight + 10;
        previewHint.Visible = true;
    }

    async Task ExportMap()
    {
        if (previewMap is not { } map) return;
        using var dlg = new SaveFileDialog { Filter = "BTL 地图 (*.btl)|*.btl", FileName = "map.btl" };
        if (dlg.ShowDialog(this) != DialogResult.OK || !ReferenceEquals(previewMap, map)) return;
        string path = dlg.FileName;
        settingsTabs.Enabled = commands.Enabled = canvas.Enabled = false;
        status.Text = "正在写入预览中的 BTL 地图…";
        try
        {
            await Task.Run(() => MapGenerator.Save(map, path));
            if (!IsDisposed) status.Text = $"已保存 {Path.GetFileName(path)}   {map.Columns} × {map.Rows} 格";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) { status.Text = ex.Message; MessageBox.Show(this, ex.Message, "无法导出 BTL"); }
        }
        finally
        {
            if (!IsDisposed) settingsTabs.Enabled = commands.Enabled = canvas.Enabled = true;
        }
    }
}
