// Cross-language integration adapter (.NET port).
//
// Driven by tools/cross-language/run.py (this folder's parent).
//   dotnet run --project tools/cross-language/StreamScribe.CrossLanguage --
//     encode <corpus.json> <out.json>
//   dotnet run --project tools/cross-language/StreamScribe.CrossLanguage --
//     verify <corpus.json> <exchangeDir> <out.json>
//
// encode: for every corpus case, encode the row and report the hex bytes,
// plus decodeOk (decode corpus hex -> re-encode == corpus hex) and shortOk
// (decode shortHex -> re-encode starts with shortHex; null when no short form).
// verify: for every <exchangeDir>/<sourcePort>/<case>.bin, decode with this
// port and re-encode; ok = re-encoded bytes == the file bytes. This is the
// port-vs-port leg: bytes written by other ports must decode and re-encode
// identically here.

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using StreamScribe.Serialization;

namespace StreamScribe.CrossLanguage;

internal sealed class Program
{
    private const string PortName = "dotnet";

    private static readonly Dictionary<string, Type> ModelTypes = new(StringComparer.Ordinal)
    {
        ["AllScalars"] = typeof(AllScalars),
        ["Formats"] = typeof(Formats),
        ["StringsBytes"] = typeof(StringsBytes),
        ["Collections"] = typeof(Collections),
        ["Point"] = typeof(Point),
        ["Inner"] = typeof(Inner),
        ["Nested"] = typeof(Nested),
        ["BitsWhenOptional"] = typeof(BitsWhenOptional),
        ["EnumModel"] = typeof(EnumModel),
        ["Framing"] = typeof(Framing),
        ["CrcModel"] = typeof(CrcModel),
        ["Circle"] = typeof(Circle),
        ["Label"] = typeof(Label),
        ["UnionField"] = typeof(UnionField),
        ["L3"] = typeof(L3),
        ["L2"] = typeof(L2),
        ["DeepNest"] = typeof(DeepNest),
    };

    private static readonly Dictionary<Type, Dictionary<int, Type>> UnionCaseTypes = new()
    {
        [typeof(ShapeUnion)] = new Dictionary<int, Type>
        {
            [1] = typeof(Circle),
            [2] = typeof(Label),
            [3] = typeof(UnionPoint),
        },
    };

    private readonly List<JsonElement> _cases;

    private Program(JsonElement root)
    {
        _cases = root.GetProperty("cases").EnumerateArray().ToList();
    }

    public static int Main(string[] args)
    {
        if (args.Length < 3 || (args[0] != "encode" && args[0] != "verify"))
        {
            Console.Error.WriteLine(
                "usage: StreamScribe.CrossLanguage encode <corpus.json> <out.json> | verify <corpus.json> <exchangeDir> <out.json>");
            return 2;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(args[1]));
        var program = new Program(document.RootElement);
        return args[0] == "encode" ? program.RunEncode(args[2]) : program.RunVerify(args[2], args[3]);
    }

    private int RunEncode(string outPath)
    {
        var results = new List<Dictionary<string, object?>>();
        foreach (var cs in _cases)
        {
            var entry = new Dictionary<string, object?>
            {
                ["name"] = cs.GetProperty("name").GetString(),
                ["hex"] = null,
                ["decodeOk"] = false,
                ["shortOk"] = null,
                ["error"] = null,
            };
            byte[] encoded;
            try
            {
                var instance = RowForCase(cs);
                encoded = EncodeAs(StaticTypeOf(cs), instance);
            }
            catch (Exception ex)
            {
                entry["error"] = $"encode: {ex.GetBaseException().Message}";
                results.Add(entry);
                continue;
            }

            var staticType = StaticTypeOf(cs);
            var corpusHex = cs.GetProperty("hex").GetString()!;
            entry["hex"] = ToHex(encoded);
            try
            {
                var decoded = DecodeAs(staticType, Convert.FromHexString(corpusHex));
                entry["decodeOk"] = ToHex(EncodeAs(staticType, decoded)) == corpusHex;
            }
            catch
            {
                entry["decodeOk"] = false;
            }

            if (cs.TryGetProperty("shortHex", out var shortHexEl))
            {
                var shortHex = shortHexEl.GetString()!;
                var ok = false;
                try
                {
                    var decoded = DecodeAs(staticType, Convert.FromHexString(shortHex));
                    // Short forms cannot re-encode to the full bytes (trailing
                    // optionals decode to defaults), so the canonical check is:
                    // re-encoded bytes start with the short bytes.
                    ok = ToHex(EncodeAs(staticType, decoded))
                        .StartsWith(shortHex, StringComparison.Ordinal);
                }
                catch
                {
                    ok = false;
                }
                entry["shortOk"] = ok;
            }

            results.Add(entry);
        }

        var outDoc = new Dictionary<string, object?> { ["port"] = PortName, ["cases"] = results };
        File.WriteAllText(outPath, JsonSerializer.Serialize(outDoc) + "\n");
        return 0;
    }

    private int RunVerify(string exchangeDir, string outPath)
    {
        var byName = _cases.ToDictionary(
            cs => cs.GetProperty("name").GetString()!,
            cs => cs.Clone());
        var results = new List<Dictionary<string, object?>>();
        foreach (var sourceDir in Directory.EnumerateDirectories(exchangeDir).OrderBy(p => p, StringComparer.Ordinal))
        {
            var source = Path.GetFileName(sourceDir);
            foreach (var file in Directory.EnumerateFiles(sourceDir, "*.bin").OrderBy(p => p, StringComparer.Ordinal))
            {
                var caseName = Path.GetFileNameWithoutExtension(file);
                var entry = new Dictionary<string, object?>
                {
                    ["case"] = caseName,
                    ["source"] = source,
                    ["ok"] = false,
                    ["rehex"] = null,
                    ["error"] = null,
                };
                if (!byName.TryGetValue(caseName, out var cs))
                {
                    entry["error"] = "unknown case for this corpus";
                    results.Add(entry);
                    continue;
                }

                try
                {
                    var bytes = File.ReadAllBytes(file);
                    var staticType = StaticTypeOf(cs);
                    var decoded = DecodeAs(staticType, bytes);
                    var re = EncodeAs(staticType, decoded);
                    entry["rehex"] = ToHex(re);
                    entry["ok"] = re.AsSpan().SequenceEqual(bytes);
                }
                catch (Exception ex)
                {
                    entry["error"] = ex.GetBaseException().Message;
                }

                results.Add(entry);
            }
        }

        results.Sort((a, b) => string.Compare(
            $"{a["source"]}/{a["case"]}", $"{b["source"]}/{b["case"]}", StringComparison.Ordinal));
        var outDoc = new Dictionary<string, object?> { ["port"] = PortName, ["results"] = results };
        File.WriteAllText(outPath, JsonSerializer.Serialize(outDoc) + "\n");
        return 0;
    }

    private object RowForCase(JsonElement cs)
    {
        if (cs.TryGetProperty("union", out _))
        {
            return ConvertValue(cs.GetProperty("row"), typeof(ShapeUnion))!;
        }

        var modelType = ModelTypes[cs.GetProperty("model").GetString()!];
        return ConvertValue(cs.GetProperty("row"), modelType)!;
    }

    private static Type StaticTypeOf(JsonElement cs) =>
        cs.TryGetProperty("union", out _)
            ? typeof(ShapeUnion)
            : ModelTypes[cs.GetProperty("model").GetString()!];

    private static byte[] EncodeAs(Type staticType, object instance)
    {
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(ScribeSerializer.Serialize) && m.IsGenericMethodDefinition
                && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType.IsGenericParameter);
        return (byte[])method.MakeGenericMethod(staticType).Invoke(null, [instance])!;
    }

    private static object DecodeAs(Type staticType, byte[] bytes)
    {
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(ScribeSerializer.Deserialize) && m.IsGenericMethodDefinition
                && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType == typeof(byte[]));
        return method.MakeGenericMethod(staticType).Invoke(null, [bytes])!;
    }

    private static string ToHex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    private static bool IsIntegral(Type target) =>
        target == typeof(byte) || target == typeof(sbyte)
        || target == typeof(short) || target == typeof(ushort)
        || target == typeof(int) || target == typeof(uint)
        || target == typeof(long) || target == typeof(ulong);

    private static object? ConvertValue(JsonElement el, Type target)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            var props = el.EnumerateObject().ToList();
            if (props.Count == 1 && props[0].Name.StartsWith("$", StringComparison.Ordinal))
            {
                var tag = props[0].Name;
                var val = props[0].Value;
                switch (tag)
                {
                    case "$i64":
                    {
                        var s = val.GetString()!;
                        if (target == typeof(TimeSpan))
                        {
                            return TimeSpan.FromTicks(long.Parse(s, CultureInfo.InvariantCulture));
                        }
                        if (target == typeof(ulong))
                        {
                            return ulong.Parse(s, CultureInfo.InvariantCulture);
                        }
                        if (target == typeof(uint))
                        {
                            return uint.Parse(s, CultureInfo.InvariantCulture);
                        }
                        return Convert.ChangeType(
                            long.Parse(s, CultureInfo.InvariantCulture),
                            target, CultureInfo.InvariantCulture);
                    }
                    case "$bytes":
                    {
                        var bytes = Convert.FromHexString(val.GetString()!);
                        if (target == typeof(byte[]))
                        {
                            return bytes;
                        }

                        // Wrapper-model target (BlobBox): a POCO with a
                        // single writable byte[] property.
                        var dataProp = target.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                            .FirstOrDefault(p => p.PropertyType == typeof(byte[]) && p.CanWrite)
                            ?? throw new InvalidOperationException(
                                $"$bytes cannot convert to {target.Name} (no writable byte[] property).");
                        var wrapper = Activator.CreateInstance(target)!;
                        dataProp.SetValue(wrapper, bytes);
                        return wrapper;
                    }
                    case "$guid":
                        return Guid.Parse(val.GetString()!);
                    case "$decimal":
                        return decimal.Parse(val.GetString()!, CultureInfo.InvariantCulture);
                    case "$datetime":
                        return DateTime.Parse(val.GetString()!, CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
                    case "$dto":
                    {
                        // Wire form is UTC ticks + offset minutes; DateTimeOffset's
                        // ctor takes clock ticks, so add the offset back.
                        var utcTicks = long.Parse(
                            val.GetProperty("ticks").GetString()!, CultureInfo.InvariantCulture);
                        var offsetMinutes = val.GetProperty("offsetMinutes").GetInt32();
                        var offset = TimeSpan.FromMinutes(offsetMinutes);
                        return new DateTimeOffset(utcTicks + offset.Ticks, offset);
                    }
                    case "$float":
                    {
                        var d = val.GetString() switch
                        {
                            // Canonical quiet-NaN bit pattern (0x7FF8...):
                            // double.NaN is sign-bit set (0xFFF8...) and
                            // would not match the corpus bytes (the sign
                            // also propagates into float/Half conversions).
                            "NaN" => BitConverter.Int64BitsToDouble(0x7FF8000000000000L),
                            "Infinity" => double.PositiveInfinity,
                            "-Infinity" => double.NegativeInfinity,
                            "-0" => -0.0,
                            var s => double.Parse(s, CultureInfo.InvariantCulture),
                        };
                        if (target == typeof(float))
                        {
                            return (float)d;
                        }
                        if (target == typeof(Half))
                        {
                            return (Half)d;
                        }
                        return d;
                    }
                    case "$union":
                    {
                        var caseTag = val.GetProperty("tag").GetInt32();
                        var caseType = UnionCaseTypes[target][caseTag];
                        return ConvertValue(val.GetProperty("value"), caseType);
                    }
                    default:
                        throw new InvalidOperationException($"unknown corpus tag {tag}");
                }
            }
        }

        if (target == typeof(string))
        {
            return el.GetString()!;
        }
        if (target == typeof(bool))
        {
            return el.GetBoolean();
        }
        if (target == typeof(char))
        {
            return el.GetString()![0];
        }
        if (target.IsEnum)
        {
            return Enum.ToObject(target, el.GetInt64());
        }
        if (target == typeof(Half))
        {
            return (Half)el.GetDouble();
        }
        if (target == typeof(float) || target == typeof(double))
        {
            return Convert.ChangeType(el.GetDouble(), target, CultureInfo.InvariantCulture)!;
        }
        if (target == typeof(Guid))
        {
            return Guid.Parse(el.GetString()!);
        }
        if (target == typeof(decimal))
        {
            return el.GetDecimal();
        }
        if (target == typeof(DateTime))
        {
            return DateTime.Parse(el.GetString()!, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        }
        if (target == typeof(TimeSpan))
        {
            return TimeSpan.FromTicks(el.GetInt64());
        }
        if (target.IsArray)
        {
            var elementType = target.GetElementType()!;
            var items = el.EnumerateArray().ToList();
            var array = Array.CreateInstance(elementType, items.Count);
            for (var i = 0; i < items.Count; i++)
            {
                array.SetValue(ConvertValue(items[i], elementType), i);
            }
            return array;
        }
        if (IsIntegral(target))
        {
            var raw = el.TryGetInt64(out var signed)
                ? (object)signed
                : el.GetUInt64();
            return Convert.ChangeType(raw, target, CultureInfo.InvariantCulture)!;
        }

        // POCO model: set public properties by (case-sensitive) corpus field name.
        var instance = Activator.CreateInstance(target)!;
        foreach (var jsonProp in el.EnumerateObject())
        {
            var property = target.GetProperty(jsonProp.Name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new InvalidOperationException($"{target.Name} has no property {jsonProp.Name}");
            property.SetValue(instance, ConvertValue(jsonProp.Value, property.PropertyType));
        }
        return instance;
    }
}
