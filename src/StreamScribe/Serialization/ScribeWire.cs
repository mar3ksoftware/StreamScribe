using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Serialization;

/// <summary>
/// Member-level read/write primitives for attribute-driven serialization.
/// </summary>
/// <remarks>
/// <para>
/// This is the shared backend for <see cref="ScribeSerializer"/>-style reflection
/// plans and for the Roslyn source generator's emitted
/// <c>ScribeWriteTo</c>/<c>ScribeReadFrom</c> methods: generated code calls these
/// helpers instead of duplicating framing, validation and codec logic, so both
/// paths stay byte-identical by construction.
/// </para>
/// <para>
/// All methods throw <see cref="ScribeSerializationException"/> for model or
/// consistency problems, <see cref="EndOfStreamException"/> for truncated input
/// and <see cref="FormatException"/> for malformed variable-length data, matching
/// <see cref="ScribeSerializer"/>.
/// </para>
/// </remarks>
public static partial class ScribeWire
{
    private static readonly ConcurrentDictionary<Type, IScribeConverter> ConverterCache = new();

    /// <summary>
    /// Enforces the configured maximum deserialization depth.
    /// </summary>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="depth">The current nesting depth.</param>
    /// <param name="label">The member or type being entered, used in the error message.</param>
    /// <exception cref="ScribeSerializationException">The depth exceeds the configured maximum.</exception>
    public static void EnterDepth(ScribeSerializerOptions? options, int depth, string label)
    {
        options ??= ScribeSerializerOptions.Default;
        if (depth > options.MaxDepth)
        {
            throw new ScribeSerializationException(
                $"Maximum deserialization depth {options.MaxDepth} exceeded at '{label}'. The data is nested deeper than allowed.");
        }
    }

    /// <summary>
    /// Enforces the configured maximum for one length-prefixed or fixed-size read.
    /// </summary>
    /// <param name="length">The declared item or byte count.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="label">The member being read, used in the error message.</param>
    /// <exception cref="ScribeSerializationException">The length exceeds the configured maximum.</exception>
    public static void CheckLengthLimit(int length, ScribeSerializerOptions? options, string label)
    {
        options ??= ScribeSerializerOptions.Default;
        if (length > options.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {length} items, which exceeds the configured maximum of {options.MaxArrayLength}. Pass a larger ScribeSerializerOptions.MaxArrayLength to accept it.");
        }
    }

    /// <summary>
    /// Converts a <c>CountFrom</c> source value to an element or byte count.
    /// </summary>
    /// <param name="raw">The source member value (any integral type or enum).</param>
    /// <param name="label">The member using the count, used in error messages.</param>
    /// <returns>The count as an <c>int</c>.</returns>
    /// <exception cref="ScribeSerializationException">The value is null, non-integral, negative, or too large.</exception>
    public static int ToCount(object? raw, string label)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' count source is null.");
        }

        // Type.GetTypeCode unwraps enums to their underlying type.
        switch (Type.GetTypeCode(raw.GetType()))
        {
            case TypeCode.SByte:
            case TypeCode.Int16:
            case TypeCode.Int32:
            case TypeCode.Int64:
                var signed = Convert.ToInt64(raw);
                if (signed < 0 || signed > int.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' count source value {signed} is outside the valid range [0, {int.MaxValue}].");
                }

                return (int)signed;
            case TypeCode.Byte:
            case TypeCode.UInt16:
            case TypeCode.UInt32:
            case TypeCode.UInt64:
                var unsigned = Convert.ToUInt64(raw);
                if (unsigned > int.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' count source value {unsigned} exceeds the maximum of {int.MaxValue}.");
                }

                return (int)unsigned;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' count source has unsupported type '{raw.GetType().FullName}'. It must be an integral member.");
        }
    }

    /// <summary>
    /// Writes a collection element count (or byte length) with the given framing.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="count">The count to frame.</param>
    /// <param name="prefix">The framing style.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The prefix is <c>None</c> or the count exceeds a fixed prefix range.</exception>
    public static void WriteCountPrefix(IWriteContext stream, int count, ScribeLengthPrefix prefix, Endian endian, string label)
    {
        switch (prefix)
        {
            case ScribeLengthPrefix.U8:
                if ((uint)count > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U8 length prefix maximum of {byte.MaxValue}.");
                }

                stream.WriteUInt8((byte)count);
                break;
            case ScribeLengthPrefix.U16:
                if ((uint)count > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U16 length prefix maximum of {ushort.MaxValue}.");
                }

                stream.WriteUInt16((ushort)count, endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)count, endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)count);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' has no length prefix and no fixed size, so its length cannot be framed.");
        }
    }

    /// <summary>
    /// Reads a collection element count (or byte length) with the given framing.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="prefix">The framing style.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The declared count.</returns>
    /// <exception cref="ScribeSerializationException">The count exceeds the configured maximum.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the prefix is complete.</exception>
    /// <exception cref="FormatException">Variable-length prefix data is malformed.</exception>
    public static int ReadCountPrefix(IReadContext stream, ScribeLengthPrefix prefix, Endian endian, ScribeSerializerOptions? options, string label)
    {
        var count = prefix switch
        {
            ScribeLengthPrefix.U8 => (uint)stream.ReadUInt8(),
            ScribeLengthPrefix.U16 => stream.ReadUInt16(endian),
            ScribeLengthPrefix.U32 => stream.ReadUInt32(endian),
            ScribeLengthPrefix.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException(
                $"Member '{label}' has no length prefix and no fixed size, so its length cannot be determined."),
        };

        if (count > int.MaxValue)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {count} items, which exceeds the maximum of {int.MaxValue}.");
        }

        CheckLengthLimit((int)count, options, label);
        return (int)count;
    }
}
