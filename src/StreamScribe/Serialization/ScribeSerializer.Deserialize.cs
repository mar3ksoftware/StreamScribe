using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeSerializer
{
    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a byte array using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(byte[] data)
    {
        return Deserialize<T>(data, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a byte array.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(byte[] data, ScribeSerializerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Deserialize<T>(new MemoryReadContext(data), options);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from read-only memory using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(ReadOnlyMemory<byte> data)
    {
        return Deserialize<T>(data, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from read-only memory.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(ReadOnlyMemory<byte> data, ScribeSerializerOptions? options)
    {
        return Deserialize<T>(new MemoryReadContext(data), options);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a span using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>), or the
    /// given <paramref name="options"/>.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static unsafe T Deserialize<T>(ReadOnlySpan<byte> data, ScribeSerializerOptions? options = null)
    {
        fixed (byte* p = data)
        {
            return Deserialize<T>(new MemoryReadContext(p, data.Length), options);
        }
    }

    /// <summary>
    /// Clears the cached type plans. Intended for tests; production code never needs this.
    /// </summary>
    public static void ClearCache()
    {
        PlanCache.Clear();
    }

    /// <summary>
    /// Gets (building and caching on first use) the serialization plan for a type.
    /// </summary>
    /// <param name="type">The annotated type.</param>
    /// <returns>The cached plan.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    internal static ScribeTypePlan GetPlan(Type type)
    {
        return PlanCache.GetOrAdd(type, static t => ScribeTypePlan.Build(t, new HashSet<Type>()));
    }

    private static void WritePlan(IWriteContext stream, object value, ScribeTypePlan plan)
    {
        if (plan.IsUnion)
        {
            WriteUnion(stream, value, plan);
            return;
        }

        for (var i = 0; i < plan.Members.Length; i++)
        {
            var member = plan.Members[i];
            if (member.IsBitField)
            {
                var group = plan.BitGroups[member.Order];
                WriteBitGroup(stream, value, group);
                while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                {
                    i++;
                }
            }
            else if (IsEnabled(value, plan, i))
            {
                WriteMember(stream, value, plan, i);
            }
        }
    }

    private static void WriteUnion(IWriteContext stream, object value, ScribeTypePlan plan)
    {
        // Exact runtime-type match: subclasses of a case are not silently folded
        // into their parent case. Serialize through the case type for those.
        var runtime = value.GetType();
        foreach (var c in plan.UnionCases)
        {
            if (c.CaseType == runtime)
            {
                stream.WriteVarUInt32((uint)c.Tag);
                WritePlan(stream, value, c.CasePlan);
                return;
            }
        }

        throw new ScribeSerializationException(
            $"Cannot serialize '{runtime.FullName}' as union '{plan.Type.FullName}': no [ScribeUnionCase] matches this runtime type. Serialize the exact case type.");
    }

    private static bool IsEnabled(object container, ScribeTypePlan plan, int index)
    {
        var member = plan.Members[index];
        if (member.WhenSourceIndex < 0)
        {
            return true;
        }

        return member.EvaluateWhen(plan.Members[member.WhenSourceIndex].GetValue(container));
    }

    private static object ReadPlan(IReadContext stream, ScribeTypePlan plan, ScribeSerializerOptions options, int depth)
    {
        EnterDepth(options, depth, plan.Type.FullName ?? plan.Type.Name);
        if (plan.IsUnion)
        {
            return ReadUnion(stream, plan, options, depth);
        }

        var instance = CreateInstance(plan.Type);
        var values = new object?[plan.Members.Length];
        for (var i = 0; i < plan.Members.Length; i++)
        {
            var member = plan.Members[i];
            if (member.IsBitField)
            {
                var group = plan.BitGroups[member.Order];
                ReadBitGroup(stream, instance, values, i, group);
                while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                {
                    i++;
                }
            }
            else
            {
                if (member.IsOptional && IsAtEnd(stream))
                {
                    break;
                }

                if (member.WhenSourceIndex >= 0 && !member.EvaluateWhen(values[member.WhenSourceIndex]))
                {
                    // Absent conditional members read as the CLR default, even when
                    // a property initializer ran during construction (mirrors the
                    // `default!` branch the source generator emits).
                    member.SetValue(ref instance, member.MemberType.IsValueType ? Activator.CreateInstance(member.MemberType) : null);
                    continue;
                }

                var value = ReadMember(stream, member, values, options, depth);
                values[i] = value;
                member.SetValue(ref instance, value);
                if (member.PadAfter > 0)
                {
                    stream.SkipBytes(member.PadAfter);
                }
            }
        }

        return instance;
    }

    private static object ReadUnion(IReadContext stream, ScribeTypePlan plan, ScribeSerializerOptions options, int depth)
    {
        var tag = (int)stream.ReadVarUInt32();
        foreach (var c in plan.UnionCases)
        {
            if (c.Tag == tag)
            {
                return ReadPlan(stream, c.CasePlan, options, depth + 1);
            }
        }

        throw new ScribeSerializationException(
            $"Unknown union tag {tag} for '{plan.Type.FullName}'. The peer speaks a newer protocol version; update this end.");
    }

    private static object CreateInstance(Type type)
    {
        if (type.IsValueType)
        {
            return Activator.CreateInstance(type)!;
        }

        try
        {
            return Activator.CreateInstance(type, nonPublic: true)!;
        }
        catch (Exception ex)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' needs a parameterless constructor (it may be private) for deserialization.", ex);
        }
    }
}
