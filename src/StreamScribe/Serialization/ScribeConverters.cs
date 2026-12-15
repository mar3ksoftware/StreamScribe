using StreamScribe.Stream.Generic;

using System.Collections.Concurrent;

namespace StreamScribe.Serialization;

/// <summary>
/// Process-wide registry of named inline converters: serialization lambdas
/// attached to members with <c>[ScribeConverter("name")]</c>.
/// </summary>
/// <remarks>
/// <para>
/// C# attribute arguments are limited to constants and <c>typeof</c>, so a
/// converter expressed as lambdas cannot live on the attribute itself. Register
/// the lambdas once in code (static constructor, startup path) and reference
/// the name from the member — the same split the Entity Framework
/// <c>ValueConverter</c> configuration API uses. Converter classes attached
/// with <c>[ScribeConverter(typeof(...))]</c> keep working and remain the
/// choice for trimming and NativeAOT: registry lambdas compile to delegates,
/// which the trimmer cannot see through.
/// </para>
/// <para>
/// Names are case-sensitive and process-wide (duplicates throw); the plan
/// stores only the name and resolves the lambdas at serialization time, so
/// registration must happen before the first serialize/deserialize call, in
/// any order relative to model use. There is no unregister: deterministic
/// teardown would break in-flight serialization.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// ScribeConverters.Register&lt;DateTime&gt;("unix-seconds",
///     (s, value, field, endian) => s.WriteInt64((long)(value - DateTime.UnixEpoch).TotalSeconds, endian),
///     (s, field, endian) => DateTime.UnixEpoch.AddSeconds(s.ReadInt64(endian)));
///
/// [ScribeField(0)]
/// [ScribeConverter("unix-seconds")]
/// public DateTime At { get; set; }
/// </code>
/// </example>
public static class ScribeConverters
{
    private sealed class Entry
    {
        internal readonly Type ValueType;
        internal readonly IScribeConverter Converter;

        internal Entry(Type valueType, IScribeConverter converter)
        {
            ValueType = valueType;
            Converter = converter;
        }
    }

    private static readonly ConcurrentDictionary<string, Entry> Registry = new(StringComparer.Ordinal);

    /// <summary>
    /// Registers the read/write lambdas for a named inline converter.
    /// </summary>
    /// <typeparam name="T">The exact member type the lambdas handle.</typeparam>
    /// <param name="name">The case-sensitive name referenced by <c>[ScribeConverter(name)]</c>.</param>
    /// <param name="write">Writes a member value; receives the stream, the value, the member's attribute options and the resolved endianness.</param>
    /// <param name="read">Reads a member value; receives the stream, the member's attribute options and the resolved endianness.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c>, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> or <paramref name="read"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The name is already registered.</exception>
    public static void Register<T>(
        string name,
        Action<IWriteContext, T?, ScribeFieldAttribute, Endian> write,
        Func<IReadContext, ScribeFieldAttribute, Endian, T?> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        var entry = new Entry(typeof(T), new LambdaConverter<T>(write, read));
        if (!Registry.TryAdd(name, entry))
        {
            throw new ScribeSerializationException(
                $"Inline converter '{name}' is already registered. Converter names are process-wide; use a unique name (e.g. with a type prefix).");
        }
    }

    /// <summary>
    /// Resolves a registered inline converter, checking the member type.
    /// </summary>
    /// <param name="name">The registered converter name.</param>
    /// <param name="memberType">The exact member type; must equal the registered <c>T</c>.</param>
    /// <param name="label">The member being serialized, used in error messages.</param>
    /// <returns>The converter behind the name.</returns>
    /// <exception cref="ScribeSerializationException">The name is unknown or the member type mismatches.</exception>
    internal static IScribeConverter Resolve(string name, Type memberType, string label)
    {
        if (!Registry.TryGetValue(name, out var entry))
        {
            throw new ScribeSerializationException(
                $"Member '{label}' names unknown inline converter '{name}'. Register it with ScribeConverters.Register before serializing.");
        }

        if (entry.ValueType != memberType)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has type '{memberType.FullName}' but inline converter '{name}' handles '{entry.ValueType.FullName}'. They must match exactly.");
        }

        return entry.Converter;
    }

    private sealed class LambdaConverter<T> : ScribeConverter<T>
    {
        private readonly Action<IWriteContext, T?, ScribeFieldAttribute, Endian> write;
        private readonly Func<IReadContext, ScribeFieldAttribute, Endian, T?> read;

        internal LambdaConverter(
            Action<IWriteContext, T?, ScribeFieldAttribute, Endian> write,
            Func<IReadContext, ScribeFieldAttribute, Endian, T?> read)
        {
            this.write = write;
            this.read = read;
        }

        protected override void WriteTyped(IWriteContext stream, T? value, ScribeFieldAttribute field, Endian endian)
        {
            write(stream, value, field, endian);
        }

        protected override T? ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
        {
            return read(stream, field, endian);
        }
    }
}
