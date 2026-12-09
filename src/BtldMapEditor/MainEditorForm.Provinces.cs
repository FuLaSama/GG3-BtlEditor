using BtlCore.Scripting;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class MainEditorForm
{
    void SelectProvinceBrush(int? row, bool erase = false)
    {
        if (!HasDoc || !new StrategicMap(Doc).Enabled) throw new InvalidOperationException("请先启用集团军战略区域。");
        if (!erase && row == null) throw new InvalidOperationException("请在省份列表中选择一行。");
        if (_paletteWindow?.CommitSampleInputs() == false) return;
        int anchor = erase ? -1 : Convert.ToInt32(_stageHost.ReadBind("/5/6", "/0", row, null, "number", null, null));
        _sample ??= CellSample.Empty(Doc.Context);
        _sample.SetProvince(anchor, false);
        _brushParts = CellParts.Province;
        _maskChosen = true;
        DisplayBrushSample();
        chkBrushMode.Checked = true;
        mapCanvas.ShowProvinces = true;
        string hint = erase ? "擦除领土" : $"绘制省份 {anchor}";
        statusLabel.Text = hint + "。按住左键绘制，按 B 切回选格。";
    }

}
