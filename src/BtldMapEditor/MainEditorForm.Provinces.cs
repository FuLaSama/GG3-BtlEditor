using BtlCore.Scripting;

namespace BtldMapEditor;

public partial class MainEditorForm
{
    int? provinceBrush;

    void SelectProvinceBrush(int? row, bool erase = false)
    {
        if (!HasDoc || !new StrategicMap(Doc).Enabled) throw new InvalidOperationException("请先启用集团军战略区域。");
        if (!erase && row == null) throw new InvalidOperationException("请在省份列表中选择一行。");
        provinceBrush = erase ? -1 : Convert.ToInt32(_stageHost.ReadBind("/5/6", "/0", row, null, "number", null, null));
        mapCanvas.ProvinceInk = provinceBrush.Value;
        chkBrushMode.Checked = true;
        string hint = erase ? "擦除领土" : $"绘制省份 {provinceBrush}";
        _editorPages["strategy"].SetText("province_hint", hint + "。按住左键绘制，按 B 切回选格。");
    }

    void FinishProvinceStroke()
    {
        if (mapCanvas.ProvinceStroke.Count == 0) return;
        var cells = mapCanvas.ProvinceStroke.Select(i => (object)i).ToArray();
        mapCanvas.ClearProvinceStroke();
        if (provinceBrush.HasValue && HasDoc)
        {
            RunEdit("strategy_stroke", new ScriptArgs { Input = EditInput(("cells", cells), ("anchor", provinceBrush.Value)) });
            RefreshActiveEditorPage();
        }
        mapCanvas.Invalidate();
    }
    void ResetProvinceBrush()
    {
        if (provinceBrush == null) return;
        FinishProvinceStroke();
        provinceBrush = null;
        chkBrushMode.Checked = false;
        _editorPages.GetValueOrDefault("strategy")?.SetText("province_hint","选择省份后点「画此省」，在左图按住左键划分领土。按 B 结束绘制。");
    }
}
