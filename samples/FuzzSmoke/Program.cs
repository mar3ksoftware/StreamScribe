using System.Text;
using System.Text.Json;
using StreamScribe.Serialization;

// Deterministic fuzz-smoke harness (see FuzzSmoke.csproj). Usage:
//   FuzzSmoke [--seed N] [--count N] [--corpus DIR]
// Defaults: seed 1234, count 20000, corpus tests/StreamScribe.Tests/WireVectors.
// Exit 0 = no unexpected exceptions; exit 1 = failure (input preserved next
// to the working directory as fuzz-failure-<seed>-<iteration>.bin).

[ScribeSerializable]
internal sealed class FuzzInner
{
    [ScribeField(0)] public short X { get; set; }

    [ScribeField(1)] public string Y { get; set; } = "";
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(FuzzPing))]
[ScribeUnionCase(2, typeof(FuzzReading))]
internal abstract class FuzzSignal
{
}

[ScribeSerializable]
internal sealed class FuzzPing : FuzzSignal
{
    [ScribeField(0)] public long Ticks { get; set; }
}

[ScribeSerializable]
internal sealed class FuzzReading : FuzzSignal
{
    [ScribeField(0)] public double Value { get; set; }

    [ScribeField(1)] public string Text { get; set; } = "";
}

[ScribeSerializable]
internal sealed class FuzzPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public byte[] Blob { get; set; } = [];

    [ScribeField(3)] public double[] Values { get; set; } = [];

    [ScribeField(4)] public FuzzInner Inner { get; set; } = new FuzzInner();

    [ScribeField(5)] public FuzzSignal Signal { get; set; } = new FuzzPing();

    [ScribeField(6, Optional = true)] public int Tail { get; set; }
}

internal static class Program
{
    private static int Main(string[] args)
    {
        var seed = 1234L;
        var count = 20000;
        string? corpusDir = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--seed" && i + 1 < args.Length && long.TryParse(args[i + 1], out var parsedSeed))
            {
                seed = parsedSeed;
                i++;
            }
            else if (args[i] == "--count" && i + 1 < args.Length && int.TryParse(args[i + 1], out var parsedCount))
            {
                count = parsedCount;
                i++;
            }
            else if (args[i] == "--corpus" && i + 1 < args.Length)
            {
                corpusDir = args[++i];
            }
        }

        corpusDir ??= Path.Combine("tests", "StreamScribe.Tests", "WireVectors");
        var corpus = new List<byte[]>();
        if (Directory.Exists(corpusDir))
        {
            foreach (var file in Directory.GetFiles(corpusDir, "*.bin").OrderBy(f => f, StringComparer.Ordinal))
            {
                corpus.Add(File.ReadAllBytes(file));
            }
        }

        corpus.Add(ScribeSerializer.Serialize(new FuzzPacket
        {
            Id = 42,
            Name = "fuzz",
            Blob = new byte[64],
            Values = [1.5, -2.5],
            Inner = new FuzzInner { X = 3, Y = "y" },
            Signal = new FuzzPing { Ticks = 99 },
            Tail = 7,
        }));
        corpus.Add(ScribeSerializer.Serialize(new FuzzPacket
        {
            Id = -1,
            Signal = new FuzzReading { Value = 0.5, Text = "r" },
        }));
        corpus.Add(Encoding.UTF8.GetBytes("{\"Id\":1,\"Name\":\"x\",\"Blob\":\"AQID\"}"));

        var rng = new Random((int)seed);
        for (var iteration = 0; iteration < count; iteration++)
        {
            var data = Mutate(corpus[rng.Next(corpus.Count)], rng);
            try
            {
                RunTargets(data);
            }
            catch (FuzzBugException bug)
            {
                return Fail(seed, iteration, data, bug.InnerException);
            }
            catch (Exception ex) when (IsAllowed(ex))
            {
                // Documented decode-error surface: keep fuzzing.
            }
            catch (Exception ex)
            {
                return Fail(seed, iteration, data, ex);
            }
        }

        Console.WriteLine($"Fuzz smoke OK: {count} iterations, corpus {corpus.Count} seeds, seed {seed}.");
        return 0;
    }

    private static int Fail(long seed, int iteration, byte[] data, Exception ex)
    {
        Console.Error.WriteLine($"FUZZ FAILURE at iteration {iteration} (seed {seed}): unexpected {ex.GetType().FullName}: {ex.Message}");
        var path = $"fuzz-failure-{seed}-{iteration}.bin";
        File.WriteAllBytes(path, data);
        Console.Error.WriteLine($"Mutated input written to {path} (reproduce with --seed {seed} if deterministic).");
        return 1;
    }

    private static bool IsAllowed(Exception ex)
        => ex is ScribeSerializationException
            or EndOfStreamException
            or InvalidDataException
            or FormatException
            or ArgumentException
            or OverflowException
            or JsonException;

    private static void RunGuarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (IsAllowed(ex))
        {
        }
    }

    private static void RunScan(Action action)
    {
        // Scanners contractually never throw: any escape is a bug, even a
        // nominally "allowed" exception type.
        try
        {
            action();
        }
        catch (Exception ex)
        {
            throw new FuzzBugException(ex);
        }
    }

    private static void RunTargets(byte[] data)
    {
        RunGuarded(() => ScribeSerializer.Deserialize<FuzzPacket>(data));
        RunGuarded(() => ScribeSerializer.Deserialize<FuzzPacket>(data.AsMemory()));
        RunGuarded(() => ScribeSerializer.Deserialize<FuzzSignal>(data));
        RunGuarded(() => ScribeJson.Deserialize<FuzzPacket>(data.AsSpan()));
        RunGuarded(() => ScribeTagged.ReadAllFields(data));
        RunGuarded(() => ScribeTagged.Read(data, new HashSet<uint> { 1, 2 }));
        RunGuarded(() => ScribeDebug.InspectEntries(typeof(FuzzPacket), data));
        RunScan(() => ScribeFraming.ScanFrames(data));
        RunScan(() => ScribeTagged.ScanFields(data));
    }

    private static byte[] Mutate(byte[] seedBytes, Random rng)
    {
        var data = new List<byte>(seedBytes);
        if (data.Count == 0)
        {
            data.Add((byte)rng.Next(256));
        }

        var mutations = 1 + rng.Next(4);
        for (var m = 0; m < mutations; m++)
        {
            switch (rng.Next(6))
            {
                case 0: // truncate
                    if (data.Count > 1)
                    {
                        var keep = rng.Next(data.Count);
                        data.RemoveRange(keep, data.Count - keep);
                    }

                    break;
                case 1: // bit flip
                {
                    var pos = rng.Next(data.Count);
                    data[pos] ^= (byte)(1 << rng.Next(8));
                    break;
                }

                case 2: // replace byte
                    data[rng.Next(data.Count)] = (byte)rng.Next(256);
                    break;
                case 3: // insert byte
                    data.Insert(rng.Next(data.Count + 1), (byte)rng.Next(256));
                    break;
                case 4: // delete slice
                    if (data.Count > 2)
                    {
                        var start = rng.Next(data.Count - 1);
                        var length = Math.Min(1 + rng.Next(8), data.Count - start);
                        data.RemoveRange(start, length);
                    }

                    break;
                default: // append garbage
                {
                    var extra = 1 + rng.Next(16);
                    for (var k = 0; k < extra; k++)
                    {
                        data.Add((byte)rng.Next(256));
                    }

                    break;
                }
            }

            if (data.Count == 0)
            {
                data.Add((byte)rng.Next(256));
            }
        }

        return data.ToArray();
    }

    private sealed class FuzzBugException(Exception inner)
        : Exception("Scanner threw (contract: never throws).", inner)
    {
        internal Exception InnerException { get; } = inner;
    }
}
