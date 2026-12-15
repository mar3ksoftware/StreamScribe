using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Non-generic serialization hook implemented by custom member converters.
/// </summary>
/// <remarks>
/// <para>
/// Implement <see cref="ScribeConverter{T}"/> instead of this interface directly;
/// the generic base handles the casts. Reference it from a member with
/// <see cref="ScribeConverterAttribute"/>. The converter owns the member's bytes
/// completely: framing options (<c>Format</c>, <c>LengthPrefix</c>,
/// <c>FixedLength</c>, <c>BitWidth</c>, <c>CountFrom</c>) are rejected for
/// converted members, while <c>Endian</c>, <c>Optional</c> and <c>PadAfter</c>
/// keep working and are passed in for the converter to honor.
/// </para>
/// </remarks>
public interface IScribeConverter
{
    /// <summary>
    /// Gets the exact member type this converter handles.
    /// </summary>
    Type ValueType { get; }

    /// <summary>
    /// Writes a member value to the stream.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value (never <c>null</c> for value types).</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    void Write(IWriteContext stream, object? value, ScribeFieldAttribute field, Endian endian);

    /// <summary>
    /// Reads a member value from the stream.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The decoded member value.</returns>
    object? Read(IReadContext stream, ScribeFieldAttribute field, Endian endian);
}

/// <summary>
/// Base class for custom member converters handling values of type <c>T</c>.
/// </summary>
/// <typeparam name="T">The exact member type this converter handles.</typeparam>
public abstract class ScribeConverter<T> : IScribeConverter
{
    /// <summary>
    /// Gets the exact member type this converter handles (always <c>typeof(T)</c>).
    /// </summary>
    public Type ValueType => typeof(T);

    /// <summary>
    /// Writes a member value to the stream. Forwards to <see cref="WriteTyped"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    public void Write(IWriteContext stream, object? value, ScribeFieldAttribute field, Endian endian)
    {
        WriteTyped(stream, (T?)value, field, endian);
    }

    /// <summary>
    /// Reads a member value from the stream. Forwards to <see cref="ReadTyped"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The decoded member value.</returns>
    public object? Read(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        return ReadTyped(stream, field, endian);
    }

    /// <summary>
    /// Writes a member value to the stream.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    protected abstract void WriteTyped(IWriteContext stream, T? value, ScribeFieldAttribute field, Endian endian);

    /// <summary>
    /// Reads a member value from the stream.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The decoded member value.</returns>
    protected abstract T? ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian);
}

/// <summary>
/// Attaches a custom <see cref="IScribeConverter"/> to a field or property.
/// </summary>
/// <example>
/// <code>
/// [ScribeField(4)]
/// [ScribeConverter(typeof(ScribeCrc32Converter))]
/// public uint Checksum { get; set; }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class ScribeConverterAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeConverterAttribute"/> class.
    /// </summary>
    /// <param name="converterType">
    /// A concrete type implementing <see cref="IScribeConverter"/> with a parameterless
    /// constructor (it may be private). Its <see cref="IScribeConverter.ValueType"/>
    /// must equal the member type.
    /// </param>
    public ScribeConverterAttribute(Type converterType)
    {
        ArgumentNullException.ThrowIfNull(converterType);
        ConverterType = converterType;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeConverterAttribute"/> class
    /// for a named inline converter.
    /// </summary>
    /// <remarks>
    /// Attribute arguments cannot carry lambdas, so inline converters are registered
    /// in code with <see cref="ScribeConverters.Register{T}"/> and referenced here by
    /// name. The name is resolved from the registry at serialization time, so the
    /// registration must run before the first serialize/deserialize call (e.g. in a
    /// static constructor or startup path). Inline converters are backed by delegates
    /// and are not trim-safe: AOT builds should keep using converter classes.
    /// </remarks>
    /// <param name="converterName">
    /// The name passed to <see cref="ScribeConverters.Register{T}"/>. Resolution is
    /// case-sensitive; an unregistered name throws at serialization time.
    /// </param>
    public ScribeConverterAttribute(string converterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(converterName);
        ConverterName = converterName;
    }

    /// <summary>
    /// Gets the converter type. Must implement <see cref="IScribeConverter"/> and
    /// expose a parameterless constructor. <c>null</c> for named inline converters.
    /// </summary>
    public Type? ConverterType { get; }

    /// <summary>
    /// Gets the registered inline converter name. <c>null</c> for class converters.
    /// </summary>
    public string? ConverterName { get; }
}
