using System.Buffers.Binary;
using BtlCore.Fb;
using Xunit;

namespace FrontEdit.Tests;

public sealed class BattleSaveTests
{
    static readonly byte[] Body = [8, 0, 0, 0, 4, 0, 4, 0, 4, 0, 0, 0];

    [Theory]
    [InlineData(BattleSaveMode.Campaign, 10101)]
    [InlineData(BattleSaveMode.ArmyGroup, 5)]
    [InlineData(BattleSaveMode.Conquest, 1)]
    public void NewHeaderCanWrapBareBattleData(BattleSaveMode mode, int scenario)
    {
        string path = Path.GetTempFileName();
        try
        {
            BattleSave.Create(mode, scenario, 9, 2, 5230, new DateTime(2026, 12, 10, 16, 59, 0)).Write(path, Body);
            var file = File.ReadAllBytes(path);
            var loaded = BattleSave.Read(file, out var body);
            Assert.Equal(Body, file[body]);
            Assert.Equal(BattleSave.HeaderSize + Body.Length, file.Length);
            Assert.Equal(mode, loaded.Mode);
            Assert.Equal(scenario, loaded.ScenarioId);
            Assert.Equal(9, loaded.PlayerCountryId);
            Assert.Equal(2, loaded.Round);
            Assert.Equal(5230, loaded.SaveCode);
            Assert.Equal(12, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x3C)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RebuildingKeepsOpaqueHeaderAndTailButTemplateUsesOnlyHeader()
    {
        string path = Path.GetTempFileName();
        try
        {
            BattleSave.Create(BattleSaveMode.ArmyGroup, 5, 9, 2, 5230, default).Write(path, Body);
            byte[] tail = [.."OFF1"u8, 0, 9, 4];
            byte[] original = [..File.ReadAllBytes(path), ..tail];
            original[0x2C] = 0xA7;
            original[0x4D] = 1;
            BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(0x34), (uint)tail.Length);
            var save = BattleSave.Read(original, out var body);
            Assert.Equal(Body, original[body]);

            byte[] revised = [..Body, 0, 0, 0, 0];
            save.Write(path, revised);
            var rebuilt = File.ReadAllBytes(path);
            Assert.Equal(original[..0x54], rebuilt[..0x54]);
            Assert.Equal(revised, rebuilt[0x54..^tail.Length]);
            Assert.Equal(tail, rebuilt[^tail.Length..]);

            save.AsTemplate().Write(path, Body);
            var wrapped = File.ReadAllBytes(path);
            var template = BattleSave.Read(wrapped, out body);
            Assert.Equal(Body, wrapped[body]);
            Assert.Equal(BattleSave.HeaderSize + Body.Length, wrapped.Length);
            Assert.Equal(0, wrapped[0x4D]);
            Assert.Equal(0xA7, wrapped[0x2C]);
            Assert.Equal(save.SaveCode, template.SaveCode);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0x00, 0)]
    [InlineData(0x04, 3)]
    [InlineData(0x0C, 2)]
    [InlineData(0x34, 5)]
    [InlineData(0x34, -1)]
    public void RejectsOtherFilesAndInvalidLengths(int offset, int value)
    {
        byte[] file = new byte[BattleSave.HeaderSize + Body.Length];
        "YSAE"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x04), 4);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(offset), value);
        Assert.Throws<InvalidDataException>(() => BattleSave.Read(file, out _));
    }
}
