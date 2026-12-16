using System.Buffers;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Reserved tags: writers refuse retired tags before emitting any bytes;
// readers skip reserved tags like unknown ones but reject a tag set that is
// both known and reserved.
public sealed class ScribeTaggedReservedTests
{
    private static Dictionary<uint, ReadOnlyMemory<byte>> Fields(params uint[] tags)
    {
        var fields = new Dictionary<uint, ReadOnlyMemory<byte>>();
        foreach (var tag in tags)
        {
            fields[tag] = new byte[] { (byte)tag, 0xAB };
        }

        return fields;
    }

    [Fact]
    public void Write_Throws_For_Reserved_Tag_And_Writes_Nothing()
    {
        var writer = new ArrayBufferWriter<byte>();
        Assert.Throws<ArgumentException>(
            () => ScribeTagged.Write(writer, Fields(1, 5, 9), new HashSet<uint> { 5 }));
        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void Write_With_Unused_Reserved_Tags_Matches_Plain_Write()
    {
        var plain = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(plain, Fields(1, 3));

        var reserved = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(reserved, Fields(1, 3), new HashSet<uint> { 2, 99 });

        Assert.Equal(plain.WrittenMemory.ToArray(), reserved.WrittenMemory.ToArray());
    }

    [Fact]
    public void Read_Throws_When_Tag_Is_Both_Known_And_Reserved()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(writer, Fields(1, 2));

        Assert.Throws<ArgumentException>(
            () => ScribeTagged.Read(writer.WrittenMemory, new HashSet<uint> { 1, 2 }, new HashSet<uint> { 2 }));
    }

    [Fact]
    public void Read_Skips_Reserved_Tags_And_Returns_Known_Ones()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(writer, Fields(1, 2, 3));

        var read = ScribeTagged.Read(
            writer.WrittenMemory, new HashSet<uint> { 1, 3 }, new HashSet<uint> { 2 });

        Assert.Equal(2, read.Count);
        Assert.Equal(new byte[] { 1, 0xAB }, read[1].ToArray());
        Assert.Equal(new byte[] { 3, 0xAB }, read[3].ToArray());
    }
}
