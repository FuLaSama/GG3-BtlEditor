using System.Buffers.Binary;

namespace BtlCore.Fb;

public enum BattleSaveMode
{
    Campaign = 1,
    ArmyGroup = 3,
    Conquest = 4
}

/// <summary>Windows YSAE v4 战局存档的外层数据，BattleData 由 BTL 编解码器处理。</summary>
public sealed class BattleSave
{
    public const int HeaderSize = 0x54;
    const int TailLengthOffset = 0x34;
    const int FinishedOffset = 0x4D;
    const int SaveCodeOffset = 0x50;

    readonly byte[] _header;
    readonly byte[] _tail;

    BattleSave(byte[] header, byte[] tail)
    {
        _header = header;
        _tail = tail;
    }

    public BattleSaveMode Mode => (BattleSaveMode)BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x0C));
    public int ScenarioId => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x08));
    public int PlayerCountryId => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x10));
    public int Round => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x28));
    public int SaveCode => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(SaveCodeOffset));

    public static BattleSave Read(ReadOnlySpan<byte> file, out Range battleData)
    {
        if (file.Length < HeaderSize || !file[..4].SequenceEqual("YSAE"u8))
            throw new InvalidDataException("缺少有效的 YSAE 战局存档头。");
        if (BinaryPrimitives.ReadInt32LittleEndian(file[4..]) != 4)
            throw new InvalidDataException("此文件不是版本 4 的战局存档。请选择战役、集团军或征服的续玩档。");

        ValidateMode((BattleSaveMode)BinaryPrimitives.ReadInt32LittleEndian(file[0x0C..]));
        uint tailLength = BinaryPrimitives.ReadUInt32LittleEndian(file[TailLengthOffset..]);
        if (file.Length < HeaderSize + 8 || tailLength > file.Length - HeaderSize - 8)
            throw new InvalidDataException("存档正文或扩展尾块的长度无效。");
        int bodyEnd = file.Length - (int)tailLength;
        battleData = HeaderSize..bodyEnd;
        return new BattleSave(file[..HeaderSize].ToArray(), file[bodyEnd..].ToArray());
    }

    public static BattleSave Create(BattleSaveMode mode, int scenarioId, int playerCountryId, int round,
        int saveCode, DateTime savedAt)
    {
        ValidateMode(mode);
        if (scenarioId < 1 || playerCountryId < 0 || round < 1)
            throw new InvalidDataException("关卡或剧本 ID 和回合必须大于零，玩家国家 ID 不能为负数。");

        var header = new byte[HeaderSize];
        "YSAE"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x04), 4);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x08), scenarioId);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x0C), (int)mode);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x10), playerCountryId);
        BinaryPrimitives.WriteSingleLittleEndian(header.AsSpan(0x20), 1f);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x28), round);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x38), savedAt.Year);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x3C), savedAt.Month);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x40), savedAt.Day);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x44), savedAt.Hour);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x48), savedAt.Minute);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(SaveCodeOffset), saveCode);
        return new BattleSave(header, []);
    }

    /// <summary>借用存档头给新正文封装，旧战局的结算标志和扩展数据不随模板复制。</summary>
    public BattleSave AsTemplate()
    {
        var header = (byte[])_header.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(TailLengthOffset), 0);
        header[FinishedOffset] = 0;
        return new BattleSave(header, []);
    }

    public void Write(string path, byte[] battleData)
    {
        ArgumentNullException.ThrowIfNull(battleData);
        if (battleData.Length < 8 || WideMapBtl.HasIdentifier(battleData))
            throw new InvalidDataException("战局存档需要原版格式的 BTL 正文，不能使用 LM32 大地图格式。");

        string destination = Path.GetFullPath(path);
        string tempPath = Path.Combine(Path.GetDirectoryName(destination)!, $".gg3-save-{Guid.NewGuid():N}.tmp");
        var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                output.Write(_header);
                output.Write(battleData);
                output.Write(_tail);
                output.Flush(flushToDisk: true);
            }
            File.Move(tempPath, destination, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    static void ValidateMode(BattleSaveMode mode)
    {
        if (mode is not (BattleSaveMode.Campaign or BattleSaveMode.ArmyGroup or BattleSaveMode.Conquest))
            throw new InvalidDataException($"不支持战局模式 {(int)mode}。目前支持战役、集团军和征服。");
    }
}
