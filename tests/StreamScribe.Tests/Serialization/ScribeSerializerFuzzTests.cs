using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

/// <summary>
/// Deterministic seeded roundtrips across codecs, endianness and bit fields.
/// No external fuzzing packages; System.Random with a fixed seed.
/// </summary>
public sealed class ScribeSerializerFuzzTests
{
    [ScribeSerializable]
    private sealed class FuzzPacket
    {
        [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }

        [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

        [ScribeField(0, BitOffset = 5, BitWidth = 27)] public uint Length { get; set; }

        [ScribeField(1, Format = ScribeFormat.VarInt32)] public int Delta { get; set; }

        [ScribeField(2)] public string Name { get; set; } = "";

        [ScribeField(3)] public List<int> Values { get; set; } = new();
    }

    [Fact]
    public void Seeded_Random_Packets_Roundtrip()
    {
        var rng = new Random(12345);
        for (var i = 0; i < 1000; i++)
        {
            var original = new FuzzPacket
            {
                Kind = (uint)rng.Next(4),
                Flags = (uint)rng.Next(8),
                Length = (uint)rng.Next(1 << 27),
                Delta = NextInt32(rng),
                Name = RandomAscii(rng, rng.Next(40)),
                Values = RandomInts(rng, rng.Next(20)),
            };

            var copy = ScribeSerializer.Deserialize<FuzzPacket>(ScribeSerializer.Serialize(original));

            Assert.Equal(original.Kind, copy.Kind);
            Assert.Equal(original.Flags, copy.Flags);
            Assert.Equal(original.Length, copy.Length);
            Assert.Equal(original.Delta, copy.Delta);
            Assert.Equal(original.Name, copy.Name);
            Assert.Equal(original.Values, copy.Values);
        }
    }

    private static string RandomAscii(Random rng, int length)
    {
        var chars = new char[length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)rng.Next(32, 127);
        }

        return new string(chars);
    }

    private static List<int> RandomInts(Random rng, int count)
    {
        var values = new List<int>(count);
        var buffer = new byte[4];
        for (var i = 0; i < count; i++)
        {
            rng.NextBytes(buffer);
            values.Add(BitConverter.ToInt32(buffer, 0));
        }

        return values;
    }

    private static int NextInt32(Random rng)
    {
        var buffer = new byte[4];
        rng.NextBytes(buffer);
        return BitConverter.ToInt32(buffer, 0);
    }
}
