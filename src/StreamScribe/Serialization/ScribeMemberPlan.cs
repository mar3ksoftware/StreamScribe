using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

// Setter for one member. The container is by-ref so the setter can mutate
// struct members through their box in place (dynamic IL loads the box
// address, never needs to re-box).
internal delegate void ScribeMemberSetter(ref object container, object? value);

// One validated [ScribeField] member: how to get/set it and how to encode it.
internal sealed class ScribeMemberPlan
{
    internal int Order;
    internal string Name = string.Empty;
    internal FieldInfo? Field;
    internal PropertyInfo? Property;
    internal Type MemberType = typeof(object);
    internal Type CodecType = typeof(object);
    internal bool IsEnum;
    internal ScribeMemberKind Kind;
    internal Type ElementType = typeof(object);
    internal Type ElementCodecType = typeof(object);
    internal bool ElementIsEnum;
    internal ScribeTypePlan? NestedPlan;
    internal ScribeTypePlan? ElementNestedPlan;
    internal Endian Endian;
    internal ScribeFormat Format;
    // Resolved never-Default framing: None or a concrete prefix.
    internal ScribeLengthPrefix Prefix = ScribeLengthPrefix.VarUInt32;
    internal int FixedLength;
    internal bool IsBitField;
    internal int BitOffset;
    internal int BitWidth;
    internal string? WhenSourceName;
    internal int WhenSourceIndex = -1;
    // Parsed When condition ([[member][ ==|!= literal]]). Op: 0 = bare
    // (truthy: bool true, or enum/integral != 0 normalized to Op 2 with
    // literal 0), 1 = ==, 2 = !=. SourceKind: 0 = bool, 1 = enum/integral.
    internal int WhenOp;
    internal int WhenSourceKind;
    internal bool WhenHasLiteral;
    internal bool WhenBoolLiteral;
    internal long WhenLongLiteral;
    internal ulong WhenULongLiteral;
    internal bool WhenLiteralIsULong;
    // Compiled accessors (dynamic IL); null falls back to reflection.
    internal Func<object, object?>? Getter;
    internal ScribeMemberSetter? Setter;
    internal string? CountFromName;
    internal int CountFromIndex = -1;
    internal Type CountFromCodecType = typeof(int);
    internal bool CountFromIsEnum;
    internal bool IsOptional;
    internal int PadAfter;
    internal ScribeTextEncoding TextEncoding = ScribeTextEncoding.Utf8;
    internal ScribeFieldAttribute? Attr;
    internal IScribeConverter? Converter;
    internal string? ConverterName;

    internal object? GetValue(object container)
    {
        if (Getter != null)
        {
            return Getter(container);
        }

        return Field != null ? Field.GetValue(container) : Property!.GetValue(container);
    }

    internal void SetValue(ref object container, object? value)
    {
        if (Setter != null)
        {
            Setter(ref container, value);
            return;
        }

        if (Field != null)
        {
            Field.SetValue(container, value);
        }
        else
        {
            Property!.SetValue(container, value);
        }
    }

    // Evaluates this member's When condition against an already decoded/written
    // source member value. Members without a condition are always enabled.
    internal bool EvaluateWhen(object? sourceValue)
    {
        if (WhenSourceIndex < 0)
        {
            return true;
        }

        if (WhenSourceKind == 0)
        {
            var flag = sourceValue is true;
            if (WhenOp == 1)
            {
                return flag == WhenBoolLiteral;
            }

            if (WhenOp == 2)
            {
                return flag != WhenBoolLiteral;
            }

            return flag;
        }

        if (WhenLiteralIsULong)
        {
            bool equal;
            try
            {
                equal = Convert.ToUInt64(sourceValue, CultureInfo.InvariantCulture) == WhenULongLiteral;
            }
            catch (OverflowException)
            {
                equal = false;
            }

            return WhenOp == 1 ? equal : !equal;
        }

        var numeric = Convert.ToInt64(sourceValue, CultureInfo.InvariantCulture);
        return WhenOp == 1 ? numeric == WhenLongLiteral : numeric != WhenLongLiteral;
    }
}
