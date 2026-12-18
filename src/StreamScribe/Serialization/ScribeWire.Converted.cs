using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeWire
{
    /// <summary>
    /// Writes a member through a custom <see cref="IScribeConverter"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterType">The concrete converter type.</param>
    /// <param name="memberType">The exact member type; must match the converter's <see cref="IScribeConverter.ValueType"/>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The converter is unusable or its value type mismatches.</exception>
    public static void WriteConverted(
        IWriteContext stream,
        object? value,
        Endian endian,
        Type converterType,
        Type memberType,
        string label)
    {
        GetConverter(converterType, memberType, label).Write(stream, value, new ScribeFieldAttribute(), endian);
    }

    /// <summary>
    /// Reads a member through a custom <see cref="IScribeConverter"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterType">The concrete converter type.</param>
    /// <param name="memberType">The exact member type; must match the converter's <see cref="IScribeConverter.ValueType"/>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The converter is unusable or its value type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConverted(
        IReadContext stream,
        Endian endian,
        Type converterType,
        Type memberType,
        string label)
    {
        return GetConverter(converterType, memberType, label).Read(stream, new ScribeFieldAttribute(), endian);
    }

    /// <summary>
    /// Writes a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    public static void WriteConvertedNamed(
        IWriteContext stream,
        object? value,
        Endian endian,
        string converterName,
        Type memberType,
        string label)
    {
        WriteConvertedNamed(stream, value, endian, converterName, memberType, label, new ScribeFieldAttribute());
    }

    /// <summary>
    /// Writes a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <param name="field">The declared field options passed to the converter.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    public static void WriteConvertedNamed(
        IWriteContext stream,
        object? value,
        Endian endian,
        string converterName,
        Type memberType,
        string label,
        ScribeFieldAttribute field)
    {
        ScribeConverters.Resolve(converterName, memberType, label).Write(stream, value, field, endian);
    }

    /// <summary>
    /// Reads a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConvertedNamed(
        IReadContext stream,
        Endian endian,
        string converterName,
        Type memberType,
        string label)
    {
        return ReadConvertedNamed(stream, endian, converterName, memberType, label, new ScribeFieldAttribute());
    }

    /// <summary>
    /// Reads a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <param name="field">The declared field options passed to the converter.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConvertedNamed(
        IReadContext stream,
        Endian endian,
        string converterName,
        Type memberType,
        string label,
        ScribeFieldAttribute field)
    {
        return ScribeConverters.Resolve(converterName, memberType, label).Read(stream, field, endian);
    }

    /// <summary>
    /// Packs one bit field value for OR-ing into its storage unit at the caller's offset.
    /// </summary>
    /// <param name="value">The member value (integral, <c>bool</c> or enum).</param>
    /// <param name="codecType">The underlying codec type.</param>
    /// <param name="isEnum">Whether the member is an enum.</param>
    /// <param name="bitWidth">The field width in bits.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <returns>The masked, right-aligned field bits.</returns>
    /// <exception cref="ScribeSerializationException">The value does not fit the field.</exception>
    public static ulong EncodeBits(object? value, Type codecType, bool isEnum, int bitWidth, string label)
    {
        if (value is null)
        {
            throw new ScribeSerializationException($"Member '{label}' is null.");
        }

        if (isEnum)
        {
            value = Convert.ChangeType(value, codecType);
        }

        var mask = BitPack.MaskUInt64(bitWidth);

        if (codecType == typeof(bool))
        {
            return (bool)value ? 1UL : 0UL;
        }

        if (IsSignedIntegral(codecType))
        {
            var signed = Convert.ToInt64(value);
            if (bitWidth < 64)
            {
                var min = -(1L << (bitWidth - 1));
                var max = (1L << (bitWidth - 1)) - 1;
                if (signed < min || signed > max)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' value {signed} does not fit in the signed {bitWidth}-bit field range [{min}, {max}].");
                }
            }

            return ((ulong)signed) & mask;
        }
        else
        {
            var unsigned = Convert.ToUInt64(value);
            if ((unsigned & ~mask) != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' value {unsigned} does not fit in the {bitWidth}-bit field.");
            }

            return unsigned;
        }
    }

    /// <summary>
    /// Extracts one bit field value from its packed storage unit.
    /// </summary>
    /// <param name="packed">The packed storage unit.</param>
    /// <param name="bitOffset">The field offset from the least significant bit.</param>
    /// <param name="bitWidth">The field width in bits.</param>
    /// <param name="codecType">The underlying codec type.</param>
    /// <param name="isEnum">Whether the member is an enum.</param>
    /// <param name="memberType">The member type to convert to.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The codec type is unsupported.</exception>
    public static object DecodeBits(
        ulong packed,
        int bitOffset,
        int bitWidth,
        Type codecType,
        bool isEnum,
        Type memberType,
        string label)
    {
        var mask = BitPack.MaskUInt64(bitWidth);
        var field = (packed >> bitOffset) & mask;

        if (codecType == typeof(bool))
        {
            return field != 0;
        }

        if (IsSignedIntegral(codecType))
        {
            long value;
            if (bitWidth < 64 && (field & ((ulong)1 << (bitWidth - 1))) != 0)
            {
                value = (long)(field | ~mask);
            }
            else
            {
                value = (long)field;
            }

            if (isEnum)
            {
                return EnumFromSigned(memberType, codecType, value);
            }

            return Convert.ChangeType(value, memberType);
        }
        else
        {
            if (isEnum)
            {
                return EnumFromUnsigned(memberType, codecType, field);
            }

            return Convert.ChangeType(field, memberType);
        }
    }

    /// <summary>
    /// Reads one packed bit group storage unit.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="storageBits">The unit size: 8, 16, 32 or 64.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The packed unit.</returns>
    /// <exception cref="ScribeSerializationException">The storage size is unknown.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the unit is complete.</exception>
    public static ulong ReadBitUnit(IReadContext stream, int storageBits, Endian endian)
    {
        return storageBits switch
        {
            8 => stream.ReadUInt8(),
            16 => stream.ReadUInt16(endian),
            32 => stream.ReadUInt32(endian),
            64 => stream.ReadUInt64(endian),
            _ => throw new ScribeSerializationException($"Unknown bit storage size {storageBits}."),
        };
    }

    /// <summary>
    /// Writes one packed bit group storage unit.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The packed unit.</param>
    /// <param name="storageBits">The unit size: 8, 16, 32 or 64.</param>
    /// <param name="endian">The byte order.</param>
    /// <exception cref="ScribeSerializationException">The storage size is unknown.</exception>
    public static void WriteBitUnit(IWriteContext stream, ulong value, int storageBits, Endian endian)
    {
        switch (storageBits)
        {
            case 8:
                stream.WriteUInt8((byte)value);
                break;
            case 16:
                stream.WriteUInt16((ushort)value, endian);
                break;
            case 32:
                stream.WriteUInt32((uint)value, endian);
                break;
            case 64:
                stream.WriteUInt64(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Unknown bit storage size {storageBits}.");
        }
    }
}
