namespace BtlCore.Front;

/// <summary>工作 JSON 仍使用可读路径；这些路径只是序列化定位信息，不是载荷身份。</summary>
internal static class PayloadCodecMetadata
{
    public static IReadOnlyList<PayloadCodecUse> Collect(BtlNode root)
    {
        var uses = new List<PayloadCodecUse>();
        Visit(root, "", (path, vector) =>
        {
            if (vector.PayloadCodec is { } source)
                uses.Add(new(path, source.CodecId, source.Revision, source.SourceSha256));
        });
        return uses.AsReadOnly();
    }

    public static void Apply(BtlNode root, IReadOnlyList<PayloadCodecUse> uses)
    {
        var vectors = new Dictionary<string, BtlVector>(StringComparer.Ordinal);
        Visit(root, "", (path, vector) => vectors.Add(path, vector));
        var assignments = new Dictionary<BtlVector, PayloadCodecDefinition>(ReferenceEqualityComparer.Instance);
        foreach (var use in uses)
        {
            if (use == null || use.Path == null || !vectors.TryGetValue(use.Path, out var vector)
                || vector.Elem != "u8" || !string.IsNullOrEmpty(vector.Enc)
                || string.IsNullOrWhiteSpace(use.CodecId) || string.IsNullOrWhiteSpace(use.Revision)
                || string.IsNullOrWhiteSpace(use.SourceSha256))
                throw new InvalidDataException("载荷来源不能绑定到当前普通 u8 向量：" + use?.Path);
            var source = new PayloadCodecDefinition(use.CodecId, use.Revision, use.SourceSha256);
            if (assignments.TryGetValue(vector, out var existing) && existing != source)
                throw new InvalidDataException("同一载荷存在冲突的编解码器来源：" + use.Path);
            assignments[vector] = source;
        }
        // 完整验证后再替换，避免导入错误的旧元数据时部分修改当前文档。
        foreach (var vector in vectors.Values)
            vector.PayloadCodec = assignments.GetValueOrDefault(vector);
    }

    static void Visit(BtlNode node, string path, Action<string, BtlVector> visit)
    {
        if (node is BtlTable table)
        {
            foreach (var field in table.F.OrderBy(pair => pair.Key))
                Visit(field.Value, path + "/" + field.Key, visit);
        }
        else if (node is BtlVector vector)
        {
            visit(path, vector);
            for (int i = 0; i < vector.V.Count; i++)
                if (vector.V[i] is BtlNode child) Visit(child, path + "[" + i + "]", visit);
        }
        else if (node is BtlStruct structure)
        {
            for (int i = 0; i < structure.V.Count; i++)
                if (structure.V[i] is BtlNode child) Visit(child, path + "." + i, visit);
        }
    }
}
