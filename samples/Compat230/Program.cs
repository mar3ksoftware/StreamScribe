using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

// Compatibility check: the frozen golden bytes below are the G1 vector
// (tests/StreamScribe.Tests/WireVectors/G1_Primitives.bin), recorded before
// 2.3.0 and shipped with the published package. Decoding them and
// re-encoding must reproduce the exact same bytes on both the published
// 2.3.0 package and a current local build — the ordered wire format is a
// stability contract (see docs/WIRE-SPEC.md).
//
// Derivation (little-endian unless noted): A=0x01020304 -> 04 03 02 01;
// B=0x0506 big-endian -> 05 06; C=300 VarUInt32 -> AC 02; D=-1 Int24 ->
// FF FF FF; E="Hi" -> 02 48 69; F=true -> 01.
[ScribeSerializable]
public sealed class GoldenShape
{
    [ScribeField(0)] public int A { get; set; }

    [ScribeField(1, Endian = Endian.Big)] public ushort B { get; set; }

    [ScribeField(2, Format = ScribeFormat.VarUInt32)] public uint C { get; set; }

    [ScribeField(3, Format = ScribeFormat.Int24)] public int D { get; set; }

    [ScribeField(4)] public string E { get; set; } = "";

    [ScribeField(5)] public bool F { get; set; }
}

public static class Program
{
    public static int Main()
    {
        var bytes = Convert.FromHexString("040302010506AC02FFFFFF02486901");
        var value = ScribeSerializer.Deserialize<GoldenShape>(bytes);

        Console.WriteLine($"A={value.A} B=0x{value.B:X4} C={value.C} D={value.D} E={value.E} F={value.F}");

        if (value.A != 0x01020304 || value.B != 0x0506 || value.C != 300 || value.D != -1 || value.E != "Hi" || !value.F)
        {
            Console.WriteLine("COMPAT FAILED: decoded values differ");
            return 1;
        }

        var again = ScribeSerializer.Serialize(value);
        if (!again.AsSpan().SequenceEqual(bytes))
        {
            Console.WriteLine("COMPAT FAILED: re-encoded bytes differ");
            return 1;
        }

        Console.WriteLine($"COMPAT OK ({bytes.Length} bytes)");
        return 0;
    }
}
