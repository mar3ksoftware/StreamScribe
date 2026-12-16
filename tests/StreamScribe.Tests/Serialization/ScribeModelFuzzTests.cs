using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using System.Text;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Model fuzzer: builds random [ScribeSerializable] types at runtime with
// Reflection.Emit (fields only — no IL needed), then round-trips random values
// through the reflection backend. Seeded, so failures reproduce exactly.
// Invalid models must throw ScribeSerializationException at plan time.
public sealed class ScribeModelFuzzTests
{
    internal enum FuzzColor : byte
    {
        None = 0,
        Red = 1,
        Green = 2,
    }

    private static readonly Type[] IntegralTypes =
    {
        typeof(int), typeof(uint), typeof(short), typeof(ushort),
        typeof(byte), typeof(sbyte), typeof(long), typeof(ulong),
    };

    private static ModuleBuilder? module;
    private static Type? nestedType;
    private static int typeCounter;

    private static ModuleBuilder Module()
    {
        if (module is null)
        {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("ScribeFuzzModels"), AssemblyBuilderAccess.Run);
            module = assembly.DefineDynamicModule("Main");
        }

        return module;
    }

    private static Type NestedType()
    {
        lock (BuildLock)
        {
            if (nestedType is null)
            {
                var builder = Module().DefineType(
                    "FuzzNested", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
                builder.SetCustomAttribute(new CustomAttributeBuilder(
                    typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!,
                    Array.Empty<object>()));
                AddField(builder, "X", typeof(int), 0, null);
                AddField(builder, "Y", typeof(string), 1, null);
                nestedType = builder.CreateType()!;
            }

            return nestedType;
        }
    }

    private static void AddField(
        TypeBuilder builder,
        string name,
        Type type,
        int order,
        Action<List<PropertyInfo>, List<object>>? options)
    {
        var field = builder.DefineField(name, type, FieldAttributes.Public);
        var names = new List<PropertyInfo>();
        var values = new List<object>();
        options?.Invoke(names, values);
        field.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(ScribeFieldAttribute).GetConstructor(new[] { typeof(int) })!,
            new object[] { order },
            names.ToArray(),
            values.ToArray()));
    }

    private static void Seal(TypeBuilder builder)
    {
        builder.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!,
            Array.Empty<object>()));
    }

    private static readonly object BuildLock = new();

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

        if (type == typeof(short))
        {
            return (short)rng.Next(short.MinValue, short.MaxValue);
        }

        if (type == typeof(ushort))
        {
            return (ushort)rng.Next(ushort.MaxValue + 1);
        }

        if (type == typeof(byte))
        {
            return (byte)rng.Next(256);
        }

        if (type == typeof(sbyte))
        {
            return (sbyte)rng.Next(sbyte.MinValue, sbyte.MaxValue);
        }

        if (type == typeof(long))
        {
            return (long)rng.Next(-100000, 100000) * 1000L;
        }

        if (type == typeof(ulong))
        {
            return (ulong)rng.Next(0, 100000);
        }

        if (type == typeof(bool))
        {
            return rng.Next(2) == 0;
        }

        if (type == typeof(float))
        {
            return (float)rng.Next(-100000, 100000);
        }

        if (type == typeof(double))
        {
            return (double)rng.Next(-100000, 100000);
        }

        if (type == typeof(decimal))
        {
            return (decimal)rng.Next(-100000, 100000);
        }

        if (type == typeof(string))
        {
            return rng.Next(4) == 0 ? "" : "s" + rng.Next(10000);
        }

        if (type == typeof(byte[]))
        {
            var bytes = new byte[rng.Next(0, 9)];
            rng.NextBytes(bytes);
            return bytes;
        }

        if (type == typeof(int[]))
        {
            var items = new int[rng.Next(0, 6)];
            for (var i = 0; i < items.Length; i++)
            {
                items[i] = rng.Next(-500, 500);
            }

            return items;
        }

        if (type == typeof(List<string>))
        {
            var list = new List<string>();
            var count = rng.Next(0, 4);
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

        if (type.Name == "FuzzNested")
        {
            var nested = Activator.CreateInstance(type)!;
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                field.SetValue(nested, RandomValue(field.FieldType, rng));
            }

            return nested;
        }

        throw new NotSupportedException("No random value for " + type.FullName);
    }

    private static void AssertValueEqual(object? expected, object? actual, Type type, string path)
    {
        if (type.IsArray)
        {
            var a = ((Array)expected!).Cast<object?>().ToArray();
            var b = ((Array)actual!).Cast<object?>().ToArray();
            Assert.Equal(a, b);
            return;
        }

        if (type == typeof(List<string>))
        {
            Assert.Equal((List<string>)expected!, (List<string>)actual!);
            return;
        }

        if (type.Name == "FuzzNested")
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                AssertValueEqual(
                    field.GetValue(expected), field.GetValue(actual), field.FieldType, path + "." + field.Name);
            }

            return;
        }

        Assert.Equal(expected, actual);
    }

    private static byte[] ReflectionSerialize(object value)
    {
        // GetMethod(name, types) does not match open generic methods, so find
        // Serialize<T>(T) by shape instead (same pattern as the differential tests).
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(ScribeSerializer.Serialize) && m.GetParameters().Length == 1)
            .MakeGenericMethod(value.GetType());
        try
        {
            return (byte[])method.Invoke(null, new[] { value })!;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            // MethodInfo.Invoke wraps the real failure; rethrow it unwrapped so
            // Assert.Throws sees the ScribeSerializationException the library threw.
            ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            throw;
        }
    }

    private static object ReflectionDeserialize(Type type, byte[] bytes)
    {
        // Three single-parameter Deserialize<T> overloads exist (IReadContext,
        // byte[], ReadOnlyMemory<byte>), so match the byte[] one exactly.
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(ScribeSerializer.Deserialize) &&
                m.GetParameters().Length == 1 &&
                m.GetParameters()[0].ParameterType == typeof(byte[]))
            .MakeGenericMethod(type);
        try
        {
            return method.Invoke(null, new object[] { bytes })!;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            throw;
        }
    }

    // Bit fields only hold BitWidth bits; mask random integral values into
    // range so the fuzzer tests round-trips, not the (correct) overflow guard.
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

    private sealed class ModelPlan
    {
        public TypeBuilder Builder = null!;
        public int NextOrder;
        public readonly List<string> BoolFields = new();
        public readonly List<string> CountEligible = new();
    }

    private static string? AddRandomMember(ModelPlan plan, Random rng, bool allowFraming, bool allowBits, bool allowWhen)
    {
        var choice = rng.Next(allowBits && allowWhen ? 9 : 7);
        var order = plan.NextOrder;
        switch (choice)
        {
            case 0 when allowBits:
            {
                // Bit group of 2-3 fields sharing one order.
                var group = 2 + rng.Next(2);
                var offset = 0;
                for (var k = 0; k < group; k++)
                {
                    var width = 1 + rng.Next(4);
                    var bitType = rng.Next(2) == 0 ? typeof(uint) : typeof(bool);
                    var bitWidth = bitType == typeof(bool) ? 1 : width;
                    var index = plan.NextOrder * 10 + k;
                    AddField(plan.Builder, "G" + index, bitType, order, (names, values) =>
                    {
                        if (offset > 0)
                        {
                            names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.BitOffset))!);
                            values.Add(offset);
                        }

                        names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.BitWidth))!);
                        values.Add(bitWidth);
                    });
                    offset += bitWidth;
                }

                plan.NextOrder++;
                return null;
            }

            case 1 when allowFraming:
            {
                var lengthName = "L" + order;
                AddField(plan.Builder, lengthName, typeof(uint), order, null);
                var payloadKind = rng.Next(3);
                var payloadType = payloadKind == 0 ? typeof(byte[]) : payloadKind == 1 ? typeof(string) : typeof(int[]);
                var payloadName = "P" + order;
                AddField(plan.Builder, payloadName, payloadType, order + 1, (names, values) =>
                {
                    names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.CountFrom))!);
                    values.Add(lengthName);
                });
                plan.NextOrder += 2;
                return null;
            }

            case 2 when allowWhen:
            {
                var flagName = "F" + order;
                AddField(plan.Builder, flagName, typeof(bool), order, null);
                plan.BoolFields.Add(flagName);
                var gatedType = rng.Next(2) == 0 ? typeof(int) : typeof(string);
                AddField(plan.Builder, "W" + order, gatedType, order + 1, (names, values) =>
                {
                    names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.When))!);
                    values.Add(flagName);
                });
                plan.NextOrder += 2;
                return null;
            }

            case 3:
            {
                var nested = NestedType();
                AddField(plan.Builder, "N" + order, nested, order, null);
                plan.NextOrder++;
                return null;
            }

            case 4:
            {
                AddField(plan.Builder, "E" + order, typeof(FuzzColor), order, null);
                plan.NextOrder++;
                return null;
            }

            case 5:
            {
                if (rng.Next(2) == 0)
                {
                    var fixedCount = rng.Next(3) == 0;
                    AddField(plan.Builder, "C" + order, typeof(int[]), order, fixedCount ? (names, values) =>
                    {
                        names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.FixedLength))!);
                        values.Add(3);
                    } : null);
                }
                else
                {
                    AddField(plan.Builder, "C" + order, typeof(List<string>), order, null);
                }

                plan.NextOrder++;
                return null;
            }

            default:
            {
                var type = IntegralTypes[rng.Next(IntegralTypes.Length)];
                var name = "I" + order;
                AddField(plan.Builder, name, type, order, null);
                plan.CountEligible.Add(name);
                plan.NextOrder++;
                return null;
            }
        }
    }

    private static Type BuildValidModel(int index)
    {
        var rng = new Random(7000 + index);
        var builder = Module().DefineType(
            "FuzzModel" + System.Threading.Interlocked.Increment(ref typeCounter), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
        var plan = new ModelPlan { Builder = builder, NextOrder = 0 };
        var members = 3 + rng.Next(4);
        for (var m = 0; m < members; m++)
        {
            AddRandomMember(plan, rng, allowFraming: true, allowBits: true, allowWhen: true);
        }

        lock (BuildLock)
        {
            Seal(builder);
            return builder.CreateType()!;
        }
    }

    private static void FillAndFixCounts(object model, Random rng)
    {
        var type = model.GetType();
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            field.SetValue(model, MaskToBitWidth(field, RandomValue(field.FieldType, rng)));
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = field.GetCustomAttributes(typeof(ScribeFieldAttribute), inherit: false)
                .Cast<ScribeFieldAttribute>()
                .First();
            if (attr.CountFrom is null)
            {
                continue;
            }

            var source = type.GetField(attr.CountFrom)!;
            var payload = field.GetValue(model);
            var count = payload is byte[] bytes ? bytes.Length
                : payload is string text ? Encoding.UTF8.GetByteCount(text)
                : payload is int[] ints ? ints.Length : 0;
            source.SetValue(model, Convert.ChangeType(count, source.FieldType));
        }

        // Fixed-size int[] collections always hold exactly 3 elements.
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = field.GetCustomAttributes(typeof(ScribeFieldAttribute), inherit: false)
                .Cast<ScribeFieldAttribute>()
                .FirstOrDefault();
            if (attr?.FixedLength == 3 && field.FieldType == typeof(int[]))
            {
                var items = new int[3];
                for (var i = 0; i < 3; i++)
                {
                    items[i] = rng.Next(-500, 500);
                }

                field.SetValue(model, items);
            }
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
    public void Random_Model_Roundtrips(int index)
    {
        var type = BuildValidModel(index);
        var model = Activator.CreateInstance(type)!;
        FillAndFixCounts(model, new Random(9000 + index));

        var bytes = ReflectionSerialize(model);
        var back = ReflectionDeserialize(type, bytes);

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = field.GetCustomAttributes(typeof(ScribeFieldAttribute), inherit: false)
                .Cast<ScribeFieldAttribute>()
                .First();
            if (attr.When is not null)
            {
                var flag = (bool)type.GetField(attr.When)!.GetValue(model)!;
                if (!flag)
                {
                    continue;
                }
            }

            AssertValueEqual(field.GetValue(model), field.GetValue(back), field.FieldType, field.Name);
        }
    }

    [Fact]
    public void Duplicate_Order_Throws()
    {
        Type type;
        lock (BuildLock)
        {
            var builder = Module().DefineType(
                "FuzzBadDup" + System.Threading.Interlocked.Increment(ref typeCounter), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
            AddField(builder, "A", typeof(int), 0, null);
            AddField(builder, "B", typeof(int), 0, null);
            builder.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!,
                Array.Empty<object>()));
            type = builder.CreateType()!;
        }

        Assert.Throws<ScribeSerializationException>(() => ReflectionSerialize(Activator.CreateInstance(type)!));
    }

    [Fact]
    public void When_On_Non_Bool_Uses_Nonzero()
    {
        Type type;
        lock (BuildLock)
        {
            var builder = Module().DefineType(
                "FuzzBadWhen" + System.Threading.Interlocked.Increment(ref typeCounter), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
            AddField(builder, "Flag", typeof(int), 0, null);
            AddField(builder, "Value", typeof(int), 1, (names, values) =>
            {
                names.Add(typeof(ScribeFieldAttribute).GetProperty(nameof(ScribeFieldAttribute.When))!);
                values.Add("Flag");
            });
            builder.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!,
                Array.Empty<object>()));
            type = builder.CreateType()!;
        }

        // Bare non-bool When is valid (2.4.0): the member is present when the
        // integral source is non-zero and absent (CLR default) when it is 0.
        var flag = type.GetField("Flag")!;
        var value = type.GetField("Value")!;

        var absent = Activator.CreateInstance(type)!;
        flag.SetValue(absent, 0);
        value.SetValue(absent, 123);
        var absentBack = ReflectionDeserialize(type, ReflectionSerialize(absent));
        Assert.Equal(0, flag.GetValue(absentBack));
        Assert.Equal(0, value.GetValue(absentBack));

        var present = Activator.CreateInstance(type)!;
        flag.SetValue(present, 2);
        value.SetValue(present, 123);
        var presentBack = ReflectionDeserialize(type, ReflectionSerialize(present));
        Assert.Equal(2, flag.GetValue(presentBack));
        Assert.Equal(123, value.GetValue(presentBack));
    }

    [Fact]
    public void Unsupported_Member_Type_Throws()
    {
        Type type;
        lock (BuildLock)
        {
            var builder = Module().DefineType(
                "FuzzBadType" + System.Threading.Interlocked.Increment(ref typeCounter), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);
            AddField(builder, "Lookup", typeof(Dictionary<string, int>), 0, null);
            builder.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!,
                Array.Empty<object>()));
            type = builder.CreateType()!;
        }

        Assert.Throws<ScribeSerializationException>(() => ReflectionSerialize(Activator.CreateInstance(type)!));
    }
}
