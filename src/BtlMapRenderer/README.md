# BtlMapRenderer

项目引用 `BtlMapRenderer.csproj` 即可使用。库面向 .NET 8，依赖 BtlCore 和 SkiaSharp 3.119.2。窗口、触摸手势、GPU 上下文与呈现循环由宿主提供。两种显示模式使用同一相机、地图坐标和选格规则。

## 接入画布

以下示例中，`document` 是编辑器打开的 `BtlFrontDocument`，`openAsset` 的类型为 `Func<string, Stream?>`。桌面可从 GameData 目录读取，手机可从应用资产或用户导入的资源包读取。每次调用返回一个从头开始的新流；缺失返回 `null`。

```csharp
var scene = MapScene.FromDocument(document);
using var assets = new MapAssets(openAsset);
using var renderer = new MapRenderer(scene, assets, maxChunks: 48);
var camera = new MapCamera(0.5f);

// 宿主持有以上对象，在绘制回调中使用当前的 SKCanvas、视口像素尺寸和 GRContext。
var stats = renderer.Draw(canvas, viewportPixels, camera, MapStyle.Textures,
    selectedIndex: selected, gpu: grContext, showUnits: true);

// 滚轮和双指手势都传入锚点的视口像素坐标。
camera = camera.ZoomAt(pointerPixels, camera.Zoom * 1.2f);
camera = camera.Pan(deltaX, deltaY);
selected = scene.HitTest(camera.ToWorld(pointerPixels));
```

在 GPU 回调中传入与目标画布相同且当前有效的 `GRContext`。传入 `null` 会用软件表面建立缓存，适合图片导出和无窗口测试。宿主应在每帧清背景后调用 `Draw`，并使输入和绘制使用同一套单位，尤其要处理手机屏幕密度。纯六边形模式可省略 `MapAssets`。使用已有 Avalonia 控件时，其 Skia 后端与本库需要使用兼容的 SkiaSharp 主版本。仓库内旧手机原型还需要对接现行 BTL 模型。

## 资源和更新

- 贴图模式读取 `def_mapterrain.xml`、`Terrain` 下的游戏图集 XML 和编辑器资源包的 PNG 图页。支持地表、气候过渡、海岸、三层地物、建筑及工事。可选的 `Buildings`、`Units` 和 `BuildingSettings.json` 提供实体图像和变种。图页首次使用时解码。原始 PKM 资源需要由宿主转换，库使用已解码为标准图片格式的资源包。
- `MapScene` 是供显示使用的文档投影。编辑器完成事务或撤销后，调用 `scene.ReplaceTile(index, tile)`。地形变化使受影响的缓存块失效，包括邻格海岸和跨界贴图。部队和选框独立绘制。整图替换或改变地图尺寸时创建新的场景和渲染器。
- 一个缓存块是 512 × 512 的 RGBA 图像。缩小时每块覆盖更大的地图范围。默认最多保留 48 个块，约 48 MiB 像素，图集、目标画布和驱动开销另计。`FrameStats` 给出本帧显示和新建的块数。
- 首次访问新缩放级别时需要绘制新块。宿主可以在渲染线程空闲时调用 `renderer.Prepare(viewportPixels, nextCamera, style, maxNewChunks: 1, gpu: grContext)`，逐块预热预计视野。预算按块数计算。缓存比视野小时，宿主需要在内存占用与重复绘制之间取舍。
- 绘制、更新、预热及释放在同一渲染线程上完成。释放旧图形上下文前调用 `renderer.ReleaseCache()`。内存紧张时也可调用此方法释放地图块。关闭地图时先释放渲染器，再释放图集。

## 验收

从仓库根目录执行。第一条使用程序生成的图集，第二条使用本地原版地图和 GPU 离屏画布，可选的末尾目录用于保存两种模式的 PNG。

```powershell
dotnet run --project tests/BtlMapRenderer.Smoke -c Release
dotnet run --project tests/BtlMapRenderer.Smoke -c Release -- --gpu dist/GameData "战役相关文件/BTL/分析用原版样本/conquest1.btl" artifacts/map-renderer/gpu
```

在 Windows 上执行 `dotnet run --project tests/Performance.Smoke -c Release -- --renderer-reference` 可分别比较地图中央与海岸视口和原桌面贴图代码的 RGB 像素。

验收覆盖坐标回算、边界选格、图集锚点与叠放顺序、海岸与气候遮罩、跨块增删、建筑和工事筛选、独立部队层、缓存上限、预热和重绘的像素一致性。真实地图另测连续移动帧及首次跳到新缩放级别的耗时。Windows 编辑器已接入本库，运行 `dotnet run --project tests/XmlUi.Smoke -c Release -- --canvas-navigation-only --render --require-gpu` 可测窗口绘制和交换缓冲的耗时，并回读窗口的 GPU 画面。
