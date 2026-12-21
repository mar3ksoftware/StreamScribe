using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Robustness: every truncation and single-byte corruption of a serialized
// payload must either decode, or fail with one of the controlled exception
// types the library documents (ScribeSerializationException for malformed
// data, EndOfStreamException for truncated input, InvalidDataException /
// ArgumentException from converters and bounds checks). Anything else
// (IndexOutOfRangeException, NullReferenceException, ...) is a bug.
public sealed class ScribeRobustnessTests
{
    private enum RobustKind : byte
    {
        Alpha = 0,
        Beta = 1,
    }

    [ScribeSerializable]
    private sealed class RobustInner
    {
        [ScribeField(0)] public int X { get; set; }

        [ScribeField(1)] public string S { get; set; } = "";
    }

    [ScribeSerializable]
    private sealed class RobustPacket
    {
        [ScribeField(0)] public int Id { get; set; }

        [ScribeField(1)] public string Name { get; set; } = "";

        [ScribeField(2)] public byte[] Data { get; set; } = [];

        [ScribeField(3)] public List<int> Scores { get; set; } = new();

        [ScribeField(4)] public RobustInner Inner { get; set; } = new();

        [ScribeField(5)] public RobustKind Kind { get; set; }

        [ScribeField(6)] public bool HasTrailer { get; set; }

        [ScribeField(7, When = nameof(HasTrailer))] public string Trailer { get; set; } = "";

        [ScribeField(8, Optional = true)] public double Tail { get; set; }
    }

    [ScribeSerializable]
    private sealed class RobustBits
    {
        [ScribeField(0, BitOffset = 0, BitWidth = 2)] public uint Kind { get; set; }

        [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

        [ScribeField(1)] public byte Tag { get; set; }
    }

    private static bool IsControlled(Exception ex) =>
        ex is ScribeSerializationException
            or EndOfStreamException
            or InvalidDataException
            or ArgumentException;

    private static void AssertControlled<T>(T value)
    {
        var bytes = ScribeSerializer.Serialize(value);

        for (var len = 0; len < bytes.Length; len++)
        {
            try
            {
                _ = ScribeSerializer.Deserialize<T>(bytes[..len]);
            }
            catch (Exception ex) when (IsControlled(ex))
            {
                // Expected controlled failure for this truncation.
            }
        }

        for (var i = 0; i < bytes.Length; i++)
        {
            var copy = (byte[])bytes.Clone();
            copy[i] ^= 0xFF;
            try
            {
                _ = ScribeSerializer.Deserialize<T>(copy);
            }
            catch (Exception ex) when (IsControlled(ex))
            {
                // Expected controlled failure for this corruption.
            }
        }
    }

    [Fact]
    public void RobustPacket_Truncations_And_Corruptions_Stay_Controlled()
    {
        AssertControlled(new RobustPacket
        {
            Id = -7,
            Name = "robust",
            Data = [1, 2, 3, 4],
            Scores = [5, -6, 7],
            Inner = new RobustInner { X = 42, S = "nested" },
            Kind = RobustKind.Beta,
            HasTrailer = true,
            Trailer = "tail",
            Tail = 2.5,
        });
    }

    [Fact]
    public void SchemaOrder_Truncations_And_Corruptions_Stay_Controlled()
    {
        AssertControlled(new SchemaOrder
        {
            Id = 3,
            Customer = new SchemaCustomer { Name = "Ada", Level = 9 },
            Raw = [0xAA, 0xBB, 0xCC], // CountFrom = Id (3): write validation requires the declared count
            HasNote = true,
            Note = "hello",
        });
    }

    [Fact]
    public void RobustBits_Truncations_And_Corruptions_Stay_Controlled()
    {
        AssertControlled(new RobustBits { Kind = 3, Flags = 5, Tag = 0x7F });
    }
}
