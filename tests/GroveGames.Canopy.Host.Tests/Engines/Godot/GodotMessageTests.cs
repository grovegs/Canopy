using System.Buffers;
using GroveGames.Canopy.Host.Engines.Godot;

namespace GroveGames.Canopy.Host.Tests.Engines.Godot;

public sealed class GodotMessageTests
{
    private const string ProcessId = "1C000000030000000400000007000000" + "7365745F70696400" + "0200000001000000" + "1C00000001000000" + "0200000001630000";

    [Fact]
    public void Parse_MessageOfGodot_HasTheName()
    {
        var message = GodotMessage.Parse(Convert.FromHexString(ProcessId));

        Assert.True(message.Name.SequenceEqual("set_pid"u8));
    }

    [Fact]
    public void Parse_CutOff_NeverThrows()
    {
        var content = Convert.FromHexString(ProcessId);

        for (var length = 0; length < 32; length++)
        {
            Assert.True(GodotMessage.Parse(content.AsSpan(0, length)).Name.IsEmpty);
        }
    }

    [Fact]
    public void Parse_NegativeLength_HasNoName()
    {
        var content = Convert.FromHexString(ProcessId);
        content.AsSpan(12, 4).Fill(0xFF);

        Assert.True(GodotMessage.Parse(content).Name.IsEmpty);
    }

    [Fact]
    public void Write_Values_AreAsGodotWritesThem()
    {
        var writer = new ArrayBufferWriter<byte>();

        GodotMessage.Write(writer, "set_pid", null, GodotValue.Integer(25345));

        Assert.Equal("30000000" + ProcessId, Convert.ToHexString(writer.WrittenSpan));
    }

    [Fact]
    public void Write_Number_IsTheFirstValue()
    {
        var writer = new ArrayBufferWriter<byte>();

        GodotMessage.Write(writer, "set_pid", 25345);

        Assert.Equal("30000000" + ProcessId, Convert.ToHexString(writer.WrittenSpan));
    }

    [Fact]
    public void Write_EveryKind_CanBeParsed()
    {
        var writer = new ArrayBufferWriter<byte>();

        GodotMessage.Write(writer, "canopy:frame", null, GodotValue.Data([1, 2, 3, 4, 5]), GodotValue.Size(1, 2), GodotValue.Boolean(true), GodotValue.Number(0.5));

        var message = GodotMessage.Parse(writer.WrittenSpan[GodotMessage.HeaderSize..]);
        Assert.True(message.Name.SequenceEqual("canopy:frame"u8));
        Assert.Equal(92, writer.WrittenCount);
    }

    [Fact]
    public void WriteAndParse_ManyMessages_DoNotAllocate()
    {
        var writer = new ArrayBufferWriter<byte>(1024);
        Exchange(writer);
        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 1000; i++)
            {
                Exchange(writer);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
    }

    private static void Exchange(ArrayBufferWriter<byte> writer)
    {
        writer.ResetWrittenCount();
        GodotMessage.Write(writer, "canopy:pointer", 7, GodotValue.Integer(1), GodotValue.Number(0.5), GodotValue.Number(0.5));
        _ = GodotMessage.Parse(writer.WrittenSpan[GodotMessage.HeaderSize..]).Name.Length;
    }
}
