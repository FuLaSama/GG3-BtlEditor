using BtlCore.Front;

namespace BtlCore.Scripting;

public sealed partial class StrategicMap
{
    void ResizeDraft(int oldWidth, int oldHeight, int left, int top, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > Array.MaxLength)
            throw new FrontEditException("大底图的新尺寸无法保存。");
        var grid = Territory;
        if (grid == null || grid.V.Count != (long)oldWidth * oldHeight)
            throw new FrontEditException("原省份划分长度与地图尺寸不符。");
        int Move(int cell)
        {
            if ((uint)cell >= grid.V.Count) return -1;
            int col = cell % oldWidth, x = col + left;
            int y = cell / oldWidth + top + BattleHexGrid.ResizeRowShift(col, left);
            return x >= 0 && x < width && y >= 0 && y < height ? y * width + x : -1;
        }

        var members = new Dictionary<int, List<int>>();
        for (int cell = 0; cell < grid.V.Count; cell++)
        {
            int anchor = Convert.ToInt32(grid.V[cell]);
            if (anchor < 0) continue;
            int kept = Move(cell);
            if (kept < 0) continue;
            if (!members.TryGetValue(anchor, out var group)) members.Add(anchor, group = []);
            group.Add(kept);
        }
        var mapped = new Dictionary<int, int>();
        var next = Enumerable.Repeat<object>(-1, width * height).ToArray();
        foreach (var (anchor, cells) in members)
        {
            int at = Move(anchor);
            // Only keep the former capital when that actual member cell survived.
            if (at < 0 || Convert.ToInt32(grid.V[anchor]) != anchor)
                at = BattleHexGrid.NearestToCentroid(cells, width);
            mapped.Add(anchor, at);
            object key = at;
            foreach (int cell in cells) next[cell] = key;
        }
        foreach (var path in new[] { "/5/6", "/6/3" })
        {
            if (Vector(path) is not { } records) continue;
            records.V.RemoveAll(row => !mapped.ContainsKey(Key((BtlTable)row)));
            foreach (BtlTable row in records.V)
                FrontEdit.SetScalar(row, 0, IndexType, mapped[Key(row)]);
        }
        if (Vector("/5/3") is { } labels)
        {
            var kept = labels.V.Select(v => Move(Convert.ToInt32(v))).Where(i => i >= 0).Cast<object>().ToArray();
            FrontEdit.Fill(labels, kept);
        }
        FrontEdit.Fill(grid, next);
        if (doc.Editing.CurrentObserver is DeploymentEdit edit)
            edit.Remap(oldWidth, oldHeight, left, top, width, height);
    }
}
