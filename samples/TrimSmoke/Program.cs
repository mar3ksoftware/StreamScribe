using StreamScribe.Serialization;
using StreamScribe.Stream;

// Trim smoke sample: exercises ONLY the source-generated path
// (ScribeWriteTo/ScribeReadFrom), which must survive PublishTrimmed.
// CI publishes this trimmed and runs the round-trip.
[ScribeSerializable]
public sealed partial class SmokePacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2, BitWidth = 2)] public uint Kind { get; set; }

    [ScribeField(2, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

    [ScribeField(3)] public bool HasTrailer { get; set; }

    [ScribeField(4, When = nameof(HasTrailer))] public int Trailer { get; set; }
}

public static class Program
{
    public static int Main()
    {
        var packet = new SmokePacket { Id = 42, Name = "trim", Kind = 3, Flags = 5, HasTrailer = true, Trailer = -7 };
        using var stream = StreamBuilder.CreateMutable();
        packet.ScribeWriteTo(stream);
        var bytes = stream.ToArraySafe();

        using var read = StreamBuilder.CreateImmutable(bytes);
        var back = SmokePacket.ScribeReadFrom(read);
        if (back.Id != 42 || back.Name != "trim" || back.Kind != 3 || back.Flags != 5 || !back.HasTrailer || back.Trailer != -7)
        {
            Console.WriteLine("TRIM SMOKE FAILED");
            return 1;
        }

        Console.WriteLine($"TRIM SMOKE OK ({bytes.Length} bytes)");
        return 0;
    }
}
