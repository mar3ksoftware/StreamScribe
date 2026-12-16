using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using StreamScribe.Generators;
using StreamScribe.Serialization;
using StreamScribe.Stream;

namespace StreamScribe.Tests.Serialization;

// Differential backend tests: generate random models, compile them in memory
// WITH the real ScribeGenerator, then require reflection bytes == generated
// bytes (and a stable re-serialization round-trip). For deliberately invalid
// models both engines must agree the other way: no generated methods AND a
// ScribeSerializationException from reflection.
public sealed class ScribeDifferentialTests
{
    private const string InternalsVisibleTo = "[assembly:System.Runtime.CompilerServices.InternalsVisibleTo(\"StreamScribe.Tests\")]";

    private static readonly MetadataReference[] References = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator);
        var refs = new MetadataReference[paths.Length + 1];
        for (var i = 0; i < paths.Length; i++)
        {
            refs[i] = MetadataReference.CreateFromFile(paths[i]);
        }

        refs[paths.Length] = MetadataReference.CreateFromFile(typeof(ScribeSerializer).Assembly.Location);
        return refs;
    }

    private static Assembly CompileWithGenerator(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            "ScribeDiffAsm",
            new[] { tree },
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));
        ISourceGenerator generator = new ScribeGenerator().AsSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(
            new[] { generator },
            parseOptions: (CSharpParseOptions)tree.Options);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        using var stream = new MemoryStream();
        var result = output.Emit(stream);
        Assert.True(result.Success, "Compile failed: " + string.Join("\n", result.Diagnostics.Select(d => d.ToString())));
        return Assembly.Load(stream.ToArray());
    }

    private static byte[] ReflectionSerialize(object value)
    {
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(ScribeSerializer.Serialize) && m.GetParameters().Length == 1)
            .MakeGenericMethod(value.GetType());
        return (byte[])method.Invoke(null, new[] { value })!;
    }

    private static byte[] GeneratedSerialize(object value)
    {
        using var stream = StreamBuilder.CreateMutable();
        value.GetType().GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(value, new object[] { stream });
        return stream.ToArraySafe();
    }

    private static object GeneratedDeserialize(Type model, byte[] bytes)
    {
        using var stream = StreamBuilder.CreateImmutable(bytes);
        var method = model.GetMethod("ScribeReadFrom", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var parameters = method.GetParameters();
        var args = parameters.Length == 1 ? new object[] { stream } : new object?[] { stream, null };
        return method.Invoke(null, args)!;
    }

    private static string BuildModelSource(int seed)
    {
        var rng = new Random(1000 + seed);
        var body = new StringBuilder();
        body.AppendLine("using StreamScribe.Serialization;");
        body.AppendLine(InternalsVisibleTo);
        body.AppendLine("namespace ScribeDiff;");
        body.AppendLine("public enum DiffColor : byte { None = 0, Red = 1, Green = 2 }");
        body.AppendLine("[ScribeSerializable]");
        body.AppendLine("public sealed partial class DiffNested");
        body.AppendLine("{");
        body.AppendLine("    [ScribeField(0)] public int X { get; set; }");
        body.AppendLine("    [ScribeField(1)] public string Y { get; set; } = \"\";");
        body.AppendLine("}");
        body.AppendLine("[ScribeSerializable]");
        body.AppendLine($"public sealed partial class DiffModel{seed}");
        body.AppendLine("{");
        body.AppendLine("    [ScribeField(0)] public int A { get; set; }");
        body.AppendLine("    [ScribeField(1)] public string B { get; set; } = \"\";");
        var order = 2;
        var blocks = 2 + rng.Next(3);
        for (var b = 0; b < blocks; b++)
        {
            switch (rng.Next(7))
            {
                case 0:
                    body.AppendLine($"    [ScribeField({order}, BitWidth = 2)] public uint Kind{b} {{ get; set; }}");
                    body.AppendLine($"    [ScribeField({order}, BitOffset = 2, BitWidth = 3)] public uint Flags{b} {{ get; set; }}");
                    order++;
                    break;
                case 1:
                    body.AppendLine($"    [ScribeField({order})] public uint Len{b} {{ get; set; }}");
                    body.AppendLine($"    [ScribeField({order + 1}, CountFrom = nameof(Len{b}))] public byte[] Data{b} {{ get; set; }} = System.Array.Empty<byte>();");
                    order += 2;
                    break;
                case 2:
                    body.AppendLine($"    [ScribeField({order})] public bool Flag{b} {{ get; set; }}");
                    body.AppendLine($"    [ScribeField({order + 1}, When = nameof(Flag{b}))] public int Gated{b} {{ get; set; }}");
                    order += 2;
                    break;
                case 3:
                    body.AppendLine($"    [ScribeField({order})] public DiffColor Color{b} {{ get; set; }}");
                    order++;
                    break;
                case 4:
                    body.AppendLine($"    [ScribeField({order})] public int[] Nums{b} {{ get; set; }} = System.Array.Empty<int>();");
                    order++;
                    break;
                case 5:
                    body.AppendLine($"    [ScribeField({order})] public System.Collections.Generic.List<string> Words{b} {{ get; set; }} = new();");
                    order++;
                    break;
                default:
                    body.AppendLine($"    [ScribeField({order})] public uint U{b} {{ get; set; }}");
                    order++;
                    break;
            }
        }

        body.AppendLine($"    [ScribeField({order}, Optional = true)] public string Tail {{ get; set; }} = \"\";");
        body.AppendLine("}");
        return body.ToString();
    }

    private static void FillRandomValues(object model, Random rng)
    {
        var type = model.GetType();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanWrite)
            {
                continue;
            }

            property.SetValue(model, MaskToBitWidth(property, RandomValue(property.PropertyType, rng)));
        }
    }

    // Bit fields only hold BitWidth bits; mask random values into range so the
    // differential test compares backends on valid inputs (the overflow guard
    // itself is covered by the library's own behavior, not by random data).
    private static object? MaskToBitWidth(MemberInfo member, object? value)
    {
        if (value is uint u)
        {
            var width = member.GetCustomAttributes(typeof(ScribeFieldAttribute), inherit: false)
                .Cast<ScribeFieldAttribute>()
                .FirstOrDefault()?.BitWidth ?? 0;
            if (width > 0 && width < 32)
            {
                return u & ((1u << width) - 1);
            }
        }

        return value;
    }

    private static object? RandomValue(Type type, Random rng)
    {
        if (type == typeof(int))
        {
            return rng.Next(-100000, 100000);
        }

        if (type == typeof(uint))
        {
            return (uint)rng.Next(0, 100000);
        }

        if (type == typeof(bool))
        {
            return rng.Next(2) == 0;
        }

        if (type == typeof(string))
        {
            return rng.Next(3) == 0 ? "" : "v" + rng.Next(1000);
        }

        if (type == typeof(byte[]))
        {
            var bytes = new byte[rng.Next(0, 8)];
            rng.NextBytes(bytes);
            return bytes;
        }

        if (type == typeof(int[]))
        {
            var count = rng.Next(0, 5);
            var items = new int[count];
            for (var i = 0; i < count; i++)
            {
                items[i] = rng.Next(-500, 500);
            }

            return items;
        }

        if (type == typeof(List<string>))
        {
            var count = rng.Next(0, 4);
            var list = new List<string>(count);
            for (var i = 0; i < count; i++)
            {
                list.Add("w" + rng.Next(100));
            }

            return list;
        }

        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return values.GetValue(rng.Next(values.Length));
        }

        if (type.Name.StartsWith("DiffNested", StringComparison.Ordinal))
        {
            var nested = Activator.CreateInstance(type)!;
            FillRandomValues(nested, rng);
            return nested;
        }

        throw new NotSupportedException("No random value for " + type.FullName);
    }

    private static void FixCountSources(object model)
    {
        // CountFrom payloads must match their length source for serialization.
        var type = model.GetType();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = property.GetCustomAttributes(typeof(ScribeFieldAttribute), inherit: false)
                .Cast<ScribeFieldAttribute>()
                .FirstOrDefault();
            if (attr?.CountFrom is null)
            {
                continue;
            }

            var source = type.GetProperty(attr.CountFrom)!;
            var payload = property.GetValue(model);
            var count = payload is byte[] bytes ? bytes.Length : 0;
            source.SetValue(model, Convert.ChangeType(count, source.PropertyType));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Random_Model_Reflection_Matches_Generated(int seed)
    {
        var assembly = CompileWithGenerator(BuildModelSource(seed));
        var modelType = assembly.GetType($"ScribeDiff.DiffModel{seed}")!;
        Assert.NotNull(modelType.GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.NotNull(modelType.GetMethod("ScribeReadFrom", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));

        var model = Activator.CreateInstance(modelType)!;
        FillRandomValues(model, new Random(5000 + seed));
        FixCountSources(model);

        var reflection = ReflectionSerialize(model);
        var generated = GeneratedSerialize(model);
        Assert.Equal(reflection, generated);

        // Round-trip through the generated reader, back through reflection.
        var back = GeneratedDeserialize(modelType, generated);
        Assert.Equal(generated, ReflectionSerialize(back));
    }

    public static IEnumerable<object[]> InvalidSources()
    {
        // NOTE: the using goes first — an assembly attribute before any using
        // is CS1529 and would fail the compile before the generator runs.
        yield return new object[]
        {
            "using StreamScribe.Serialization;" + InternalsVisibleTo + "namespace ScribeDiff; [ScribeSerializable] public sealed partial class BadDup { [ScribeField(0)] public int A { get; set; } [ScribeField(0)] public int B { get; set; } }",
        };
        yield return new object[]
        {
            "using StreamScribe.Serialization;" + InternalsVisibleTo + "namespace ScribeDiff; [ScribeSerializable] public sealed partial class BadWhenSelf { [ScribeField(0)] public int Flag { get; set; } [ScribeField(1, When = nameof(Value))] public int Value { get; set; } }",
        };
        yield return new object[]
        {
            "using StreamScribe.Serialization;" + InternalsVisibleTo + "namespace ScribeDiff; [ScribeSerializable] public sealed partial class BadWhenMissing { [ScribeField(0)] public bool Flag { get; set; } [ScribeField(1, When = \"Nope\")] public int Value { get; set; } }",
        };
        yield return new object[]
        {
            "using StreamScribe.Serialization;" + InternalsVisibleTo + "namespace ScribeDiff; [ScribeSerializable] [ScribeUnionCase(1, typeof(BadUnionCase))] public partial class BadUnionShape { [ScribeField(0)] public int Id { get; set; } } [ScribeSerializable] public sealed partial class BadUnionCase : BadUnionShape { [ScribeField(0)] public int A { get; set; } }",
        };
    }

    [Theory]
    [MemberData(nameof(InvalidSources))]
    public void Invalid_Model_No_Generated_Code_And_Reflection_Throws(string source)
    {
        var assembly = CompileWithGenerator(source);
        var modelType = assembly.GetTypes().Single(t => t.Namespace == "ScribeDiff" &&
            t.Name.StartsWith("Bad", StringComparison.Ordinal) && t.BaseType == typeof(object));
        // Full flags: a public-only lookup would pass vacuously even if the
        // generator wrongly emitted an internal method.
        Assert.Null(modelType.GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        var instance = Activator.CreateInstance(modelType)!;
        var exception = Assert.ThrowsAny<Exception>(() => ReflectionSerialize(instance));
        var current = exception;
        var found = false;
        while (current is not null)
        {
            if (current is ScribeSerializationException)
            {
                found = true;
                break;
            }

            current = current.InnerException;
        }

        Assert.True(found, "Expected ScribeSerializationException, got " + exception.GetType().FullName);
    }
}
