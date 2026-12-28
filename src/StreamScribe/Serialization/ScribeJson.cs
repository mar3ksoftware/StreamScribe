using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace StreamScribe.Serialization;

/// <summary>
/// JSON projection of annotated models: serializes a model to JSON text and
/// back, for gateways and tooling that speak JSON while the wire format
/// stays binary.
/// </summary>
/// <remarks>
/// <para>
/// Mapping rules (identical in the TypeScript, Python and Go ports):
/// member names become property names (in declaration order); <c>When</c>-gated
/// members are omitted when their condition is false; <c>Optional</c> members
/// are omitted when equal to the CLR default and default when absent; unknown
/// JSON properties are ignored on read and missing properties keep defaults
/// (JSON is self-describing, so reads are lenient where the binary reader is
/// strict). Bit-field members appear as ordinary numeric properties.
/// <c>CountFrom</c>, formats, prefixes, encodings and padding do not apply —
/// arrays are JSON arrays of their length.
/// </para>
/// <para>
/// Value shapes: integers and decimals as JSON numbers; <see cref="float"/>/
/// <see cref="double"/> as numbers (non-finite values cannot be represented
/// and throw <see cref="ScribeSerializationException"/>); <see cref="char"/>,
/// <see cref="string"/>, <see cref="Guid"/> (<c>"D"</c> format),
/// <see cref="DateTime"/>/<see cref="DateTimeOffset"/> (ISO 8601 round-trip
/// format) and <see cref="TimeSpan"/> (invariant <c>"c"</c> format) as JSON
/// strings; <c>byte[]</c> members and byte-array elements as base64 strings;
/// enums as their underlying numbers; unions as
/// <c>{"tag": "&lt;CaseTypeName&gt;", "value": {...}}</c>.
/// </para>
/// <para>
/// Members using a converter (type or inline) are not supported and throw
/// <see cref="ScribeSerializationException"/>; null nested members throw on
/// write, mirroring the binary serializer. JSON <c>null</c> on read sets
/// reference-type members to <c>null</c> and throws for value-type members.
/// </para>
/// </remarks>
public static class ScribeJson
{
    // Strict UTF-8 (throws on invalid bytes) used to validate byte-span
    // input up front: JsonDocument parses lazily and only transcodes
    // string tokens on access (GetString / property names), where
    // invalid UTF-8 would escape as InvalidOperationException instead
    // of the documented ScribeSerializationException.
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Serializes a model to JSON text.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="value">The model instance. Must not be <c>null</c>.</param>
    /// <param name="indented">Pretty-print with indentation when <c>true</c>.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not annotated, a converter member is present, a nested member is null, or a floating-point member is non-finite.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static string Serialize<T>(T value, bool indented = false)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = indented }))
        {
            WriteValue(writer, ScribeSerializer.GetPlan(typeof(T)), value, typeof(T).Name);
            writer.Flush();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Serializes a model as JSON directly to a stream.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="value">The model instance. Must not be <c>null</c>.</param>
    /// <param name="destination">The stream to write JSON to.</param>
    /// <param name="indented">Pretty-print with indentation when <c>true</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="destination"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not annotated or a member value cannot be represented in JSON.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static void SerializeTo<T>(T value, global::System.IO.Stream destination, bool indented = false)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        ArgumentNullException.ThrowIfNull(destination);
        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = indented });
        WriteValue(writer, ScribeSerializer.GetPlan(typeof(T)), value, typeof(T).Name);
        writer.Flush();
    }

    /// <summary>Deserializes a model from JSON text.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="json">The JSON text.</param>
    /// <returns>The decoded model, or <c>default</c> when the JSON is the literal <c>null</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The JSON is malformed or a value does not fit its member type.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        // A leading U+FEFF (BOM) is not valid JSON to the parser; strip it.
        if (json.Length > 0 && json[0] == '\uFEFF')
        {
            json = json.Substring(1);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadRoot<T>(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new ScribeSerializationException($"Invalid JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Deserializes a model from UTF-8 JSON bytes.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="json">The JSON bytes.</param>
    /// <returns>The decoded model, or <c>default</c> when the JSON is the literal <c>null</c>.</returns>
    /// <exception cref="ScribeSerializationException">The JSON is malformed or a value does not fit its member type.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(ReadOnlySpan<byte> json)
    {
        try
        {
            _ = StrictUtf8.GetString(json);
        }
        catch (DecoderFallbackException ex)
        {
            throw new ScribeSerializationException($"Invalid JSON: {ex.Message}", ex);
        }

        // Utf8JsonReader does not skip a UTF-8 BOM (EF BB BF is an invalid
        // value start to it), so strip the preamble before parsing. The
        // strict validation above already decoded it as U+FEFF.
        if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF)
        {
            json = json.Slice(3);
        }

        try
        {
            using var document = JsonDocument.Parse(new ReadOnlyMemory<byte>(json.ToArray()));
            return ReadRoot<T>(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new ScribeSerializationException($"Invalid JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Deserializes a model from a JSON stream (read to the end).</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The stream to read JSON from.</param>
    /// <returns>The decoded model, or <c>default</c> when the JSON is the literal <c>null</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The JSON is malformed or a value does not fit its member type.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(global::System.IO.Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return Deserialize<T>(buffer.ToArray().AsSpan());
    }

    private static T ReadRoot<T>(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Null)
        {
            return default!;
        }

        var plan = ScribeSerializer.GetPlan(typeof(T));
        return (T)ReadPlannedValue(root, plan, typeof(T).Name)!;
    }

    private static void WriteValue(Utf8JsonWriter writer, ScribeTypePlan plan, object value, string label)
    {
        if (plan.IsUnion)
        {
            WriteUnion(writer, plan, value, label);
            return;
        }

        writer.WriteStartObject();
        foreach (var member in plan.Members)
        {
            ThrowIfConverterMember(member);
            if (member.WhenSourceIndex >= 0)
            {
                var source = plan.Members[member.WhenSourceIndex].GetValue(value);
                if (!member.EvaluateWhen(source))
                {
                    continue;
                }
            }

            var raw = member.GetValue(value);
            if (member.IsOptional && IsDefaultValue(raw, member.MemberType))
            {
                continue;
            }

            writer.WritePropertyName(member.Name);
            WriteMemberValue(writer, member, raw, plan.Type.Name + "." + member.Name);
        }

        writer.WriteEndObject();
    }

    private static void WriteUnion(Utf8JsonWriter writer, ScribeTypePlan plan, object value, string label)
    {
        ScribeUnionCasePlan? match = null;
        foreach (var unionCase in plan.UnionCases)
        {
            if (unionCase.CaseType == value.GetType())
            {
                match = unionCase;
                break;
            }
        }

        if (match is null)
        {
            throw new ScribeSerializationException(
                $"Runtime type '{value.GetType().FullName}' is not a known case of union '{plan.Type.Name}'.");
        }

        writer.WriteStartObject();
        writer.WriteString("tag", match.CaseType.Name);
        writer.WritePropertyName("value");
        WriteValue(writer, match.CasePlan, value, label);
        writer.WriteEndObject();
    }

    private static void WriteMemberValue(Utf8JsonWriter writer, ScribeMemberPlan member, object? raw, string label)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.Primitive:
                WritePrimitive(writer, member.CodecType, member.IsEnum, raw, label);
                break;
            case ScribeMemberKind.String:
                writer.WriteStringValue(RequireString(raw, label));
                break;
            case ScribeMemberKind.Bytes:
                if (raw is null)
                {
                    throw NullMember(label);
                }

                writer.WriteStringValue(Convert.ToBase64String((byte[])raw));
                break;
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                if (raw is null)
                {
                    throw NullMember(label);
                }

                writer.WriteStartArray();
                foreach (var item in (IEnumerable)raw)
                {
                    WriteElementValue(writer, member, item, label);
                }

                writer.WriteEndArray();
                break;
            case ScribeMemberKind.Nested:
                if (raw is null)
                {
                    throw new ScribeSerializationException($"Member '{label}' is null. Nested [ScribeSerializable] members must be non-null when serializing.");
                }

                WriteValue(writer, member.NestedPlan!, raw, label);
                break;
            default:
                throw new ScribeSerializationException($"Member '{member.Name}' has an unknown member kind.");
        }
    }

    private static void WriteElementValue(Utf8JsonWriter writer, ScribeMemberPlan member, object? item, string label)
    {
        if (member.ElementNestedPlan != null)
        {
            if (item is null)
            {
                throw NullMember(label);
            }

            WriteValue(writer, member.ElementNestedPlan, item, label);
            return;
        }

        if (member.ElementType == typeof(string))
        {
            writer.WriteStringValue(RequireString(item, label));
            return;
        }

        if (member.ElementType == typeof(byte[]))
        {
            if (item is null)
            {
                throw NullMember(label);
            }

            writer.WriteStringValue(Convert.ToBase64String((byte[])item));
            return;
        }

        WritePrimitive(writer, member.ElementCodecType, member.ElementIsEnum, item, label);
    }

    private static void WritePrimitive(Utf8JsonWriter writer, Type codecType, bool isEnum, object? raw, string label)
    {
        if (raw is null)
        {
            throw NullMember(label);
        }

        if (isEnum)
        {
            raw = Convert.ChangeType(raw, codecType);
        }

        if (codecType == typeof(bool)) writer.WriteBooleanValue((bool)raw);
        else if (codecType == typeof(byte)) writer.WriteNumberValue((int)(byte)raw);
        else if (codecType == typeof(sbyte)) writer.WriteNumberValue((int)(sbyte)raw);
        else if (codecType == typeof(short)) writer.WriteNumberValue((int)(short)raw);
        else if (codecType == typeof(ushort)) writer.WriteNumberValue((int)(ushort)raw);
        else if (codecType == typeof(int)) writer.WriteNumberValue((int)raw);
        else if (codecType == typeof(uint)) writer.WriteNumberValue((uint)raw);
        else if (codecType == typeof(long)) writer.WriteNumberValue((long)raw);
        else if (codecType == typeof(ulong)) writer.WriteNumberValue((ulong)raw);
        else if (codecType == typeof(float))
        {
            var f = (float)raw;
            if (float.IsNaN(f) || float.IsInfinity(f)) throw NonFinite(label);
            writer.WriteNumberValue(f);
        }
        else if (codecType == typeof(double))
        {
            var d = (double)raw;
            if (double.IsNaN(d) || double.IsInfinity(d)) throw NonFinite(label);
            writer.WriteNumberValue(d);
        }
#if !STREAMSCRIBE_NETSTANDARD21
        else if (codecType == typeof(Half))
        {
            var f = (float)(Half)raw;
            if (float.IsNaN(f) || float.IsInfinity(f)) throw NonFinite(label);
            writer.WriteNumberValue(f);
        }
#endif
        else if (codecType == typeof(Guid)) writer.WriteStringValue(((Guid)raw).ToString("D", CultureInfo.InvariantCulture));
        else if (codecType == typeof(DateTime)) writer.WriteStringValue(((DateTime)raw).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
        else if (codecType == typeof(DateTimeOffset)) writer.WriteStringValue(((DateTimeOffset)raw).ToString("o", CultureInfo.InvariantCulture));
        else if (codecType == typeof(TimeSpan)) writer.WriteStringValue(((TimeSpan)raw).ToString("c", CultureInfo.InvariantCulture));
        else if (codecType == typeof(decimal)) writer.WriteNumberValue((decimal)raw);
        else if (codecType == typeof(char)) writer.WriteStringValue(((char)raw).ToString());
        else
        {
            throw new ScribeSerializationException($"Member '{label}' has unsupported type '{codecType.FullName}'.");
        }
    }

    private static object? ReadPlannedValue(JsonElement element, ScribeTypePlan plan, string label)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return plan.IsUnion
            ? ReadUnion(element, plan, label)
            : ReadModelObject(element, plan, label);
    }

    private static object ReadUnion(JsonElement element, ScribeTypePlan plan, string label)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ScribeSerializationException($"Member '{label}' must be a JSON object.");
        }

        if (!element.TryGetProperty("tag", out var tagElement) || tagElement.ValueKind != JsonValueKind.String)
        {
            throw new ScribeSerializationException($"Union '{label}' is missing its \"tag\" property.");
        }

        var tag = tagElement.GetString()!;
        ScribeUnionCasePlan? match = null;
        foreach (var unionCase in plan.UnionCases)
        {
            if (unionCase.CaseType.Name == tag)
            {
                match = unionCase;
                break;
            }
        }

        if (match is null)
        {
            throw new ScribeSerializationException($"Unknown union case '{tag}' for '{plan.Type.Name}'.");
        }

        if (!element.TryGetProperty("value", out var valueElement))
        {
            throw new ScribeSerializationException($"Union case '{tag}' is missing its \"value\" property.");
        }

        return ReadModelObject(valueElement, match.CasePlan, label);
    }

    private static object ReadModelObject(JsonElement element, ScribeTypePlan plan, string label)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ScribeSerializationException($"Member '{label}' must be a JSON object.");
        }

        object instance = Activator.CreateInstance(plan.Type)!;
        foreach (var member in plan.Members)
        {
            ThrowIfConverterMember(member);
            if (!element.TryGetProperty(member.Name, out var property))
            {
                continue;
            }

            var value = ReadMemberValue(property, member, plan.Type.Name + "." + member.Name);
            member.SetValue(ref instance, value);
        }

        return instance;
    }

    private static object? ReadMemberValue(JsonElement element, ScribeMemberPlan member, string label)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            if (member.MemberType.IsValueType && Nullable.GetUnderlyingType(member.MemberType) is null)
            {
                throw new ScribeSerializationException($"Member '{label}' must not be null.");
            }

            return null;
        }

        switch (member.Kind)
        {
            case ScribeMemberKind.Primitive:
                return ReadPrimitive(element, member.CodecType, member.IsEnum, member.MemberType, label);
            case ScribeMemberKind.String:
                return RequireJsonString(element, label);
            case ScribeMemberKind.Bytes:
                return ReadBase64(element, label);
            case ScribeMemberKind.Array:
            {
                if (element.ValueKind != JsonValueKind.Array)
                {
                    throw new ScribeSerializationException($"Member '{label}' must be a JSON array.");
                }

                var array = Array.CreateInstance(member.ElementType, element.GetArrayLength());
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    array.SetValue(ReadElementValue(item, member, label), index++);
                }

                return array;
            }

            case ScribeMemberKind.List:
            {
                if (element.ValueKind != JsonValueKind.Array)
                {
                    throw new ScribeSerializationException($"Member '{label}' must be a JSON array.");
                }

                var list = (IList)Activator.CreateInstance(member.MemberType)!;
                foreach (var item in element.EnumerateArray())
                {
                    list.Add(ReadElementValue(item, member, label));
                }

                return list;
            }

            case ScribeMemberKind.Nested:
                return ReadPlannedValue(element, member.NestedPlan!, label);
            default:
                throw new ScribeSerializationException($"Member '{member.Name}' has an unknown member kind.");
        }
    }

    private static object? ReadElementValue(JsonElement element, ScribeMemberPlan member, string label)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            var elementType = member.ElementNestedPlan?.Type ?? member.ElementType;
            if (elementType.IsValueType && Nullable.GetUnderlyingType(elementType) is null)
            {
                throw new ScribeSerializationException($"Member '{label}' must not be null.");
            }

            return null;
        }

        if (member.ElementNestedPlan != null)
        {
            return ReadPlannedValue(element, member.ElementNestedPlan, label);
        }

        if (member.ElementType == typeof(string))
        {
            return RequireJsonString(element, label);
        }

        if (member.ElementType == typeof(byte[]))
        {
            return ReadBase64(element, label);
        }

        return ReadPrimitive(element, member.ElementCodecType, member.ElementIsEnum, member.ElementType, label);
    }

    private static object ReadPrimitive(JsonElement element, Type codecType, bool isEnum, Type memberType, string label)
    {
        object result;
        if (codecType == typeof(bool))
        {
            if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new ScribeSerializationException($"Member '{label}' must be a JSON boolean.");
            }

            result = element.GetBoolean();
        }
        else if (codecType == typeof(byte)) result = ConvertChecked(() => Convert.ToByte(ReadUInt64(element, label)), label);
        else if (codecType == typeof(sbyte)) result = ConvertChecked(() => Convert.ToSByte(ReadInt64(element, label)), label);
        else if (codecType == typeof(short)) result = ConvertChecked(() => Convert.ToInt16(ReadInt64(element, label)), label);
        else if (codecType == typeof(ushort)) result = ConvertChecked(() => Convert.ToUInt16(ReadUInt64(element, label)), label);
        else if (codecType == typeof(int)) result = ConvertChecked(() => Convert.ToInt32(ReadInt64(element, label)), label);
        else if (codecType == typeof(uint)) result = ConvertChecked(() => Convert.ToUInt32(ReadUInt64(element, label)), label);
        else if (codecType == typeof(long)) result = ReadInt64(element, label);
        else if (codecType == typeof(ulong)) result = ReadUInt64(element, label);
        else if (codecType == typeof(float)) result = (float)ReadDouble(element, label);
        else if (codecType == typeof(double)) result = ReadDouble(element, label);
#if !STREAMSCRIBE_NETSTANDARD21
        else if (codecType == typeof(Half)) result = (Half)(float)ReadDouble(element, label);
#endif
        else if (codecType == typeof(Guid))
        {
            try
            {
                result = element.GetGuid();
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException)
            {
                throw new ScribeSerializationException($"Member '{label}' must be a GUID string.", ex);
            }
        }
        else if (codecType == typeof(DateTime))
        {
            result = ParseDateTime(RequireJsonString(element, label), label);
        }
        else if (codecType == typeof(DateTimeOffset))
        {
            result = ParseDateTimeOffset(RequireJsonString(element, label), label);
        }
        else if (codecType == typeof(TimeSpan))
        {
            result = ParseTimeSpan(RequireJsonString(element, label), label);
        }
        else if (codecType == typeof(decimal))
        {
            if (!element.TryGetDecimal(out var dec))
            {
                throw new ScribeSerializationException($"Member '{label}' must be a JSON number in decimal range.");
            }

            result = dec;
        }
        else if (codecType == typeof(char))
        {
            var s = RequireJsonString(element, label);
            if (s.Length != 1)
            {
                throw new ScribeSerializationException($"Member '{label}' must be a single-character string.");
            }

            result = s[0];
        }
        else
        {
            throw new ScribeSerializationException($"Member '{label}' has unsupported type '{codecType.FullName}'.");
        }

        return isEnum ? Enum.ToObject(memberType, result) : result;
    }

    private static long ReadInt64(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var value))
        {
            throw new ScribeSerializationException($"Member '{label}' must be an integer.");
        }

        return value;
    }

    private static ulong ReadUInt64(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetUInt64(out var value))
        {
            throw new ScribeSerializationException($"Member '{label}' must be an unsigned integer.");
        }

        return value;
    }

    private static double ReadDouble(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out var value))
        {
            throw new ScribeSerializationException($"Member '{label}' must be a JSON number.");
        }

        return value;
    }

    private static object ConvertChecked(Func<object> convert, string label)
    {
        try
        {
            return convert();
        }
        catch (OverflowException ex)
        {
            throw new ScribeSerializationException($"Member '{label}' is out of range for its type.", ex);
        }
    }

    private static DateTime ParseDateTime(string text, string label)
    {
        try
        {
            return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        }
        catch (FormatException ex)
        {
            throw new ScribeSerializationException($"Member '{label}' must be an ISO 8601 date-time string.", ex);
        }
    }

    private static DateTimeOffset ParseDateTimeOffset(string text, string label)
    {
        try
        {
            return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        }
        catch (FormatException ex)
        {
            throw new ScribeSerializationException($"Member '{label}' must be an ISO 8601 date-time string.", ex);
        }
    }

    private static TimeSpan ParseTimeSpan(string text, string label)
    {
        try
        {
            return TimeSpan.Parse(text, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            throw new ScribeSerializationException($"Member '{label}' must be a TimeSpan string.", ex);
        }
    }

    private static string RequireString(object? raw, string label)
        => raw as string ?? throw NullMember(label);

    private static string RequireJsonString(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new ScribeSerializationException($"Member '{label}' must be a string.");
        }

        return element.GetString()!;
    }

    private static byte[] ReadBase64(JsonElement element, string label)
    {
        var text = RequireJsonString(element, label);
        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException ex)
        {
            throw new ScribeSerializationException($"Member '{label}' must be a base64 string.", ex);
        }
    }

    private static void ThrowIfConverterMember(ScribeMemberPlan member)
    {
        if (member.Converter != null || member.ConverterName != null)
        {
            throw new ScribeSerializationException($"Member '{member.Name}' uses a converter, which JSON serialization does not support.");
        }
    }

    private static bool IsDefaultValue(object? raw, Type memberType)
    {
        if (raw is null)
        {
            return true;
        }

        var fallback = Activator.CreateInstance(memberType);
        return raw.Equals(fallback);
    }

    private static ScribeSerializationException NullMember(string label)
        => new ScribeSerializationException($"Member '{label}' is null.");

    private static ScribeSerializationException NonFinite(string label)
        => new ScribeSerializationException($"Member '{label}' has a non-finite floating-point value, which JSON cannot represent.");
}
