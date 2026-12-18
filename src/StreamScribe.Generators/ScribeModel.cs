// Shared structural reading for the source generator and the analyzer.
// Everything here works on symbols only and never throws: invalid or incomplete
// models yield Unsupported kinds and the callers fall back to runtime diagnostics.
using Microsoft.CodeAnalysis;

namespace StreamScribe.Generators;

/// <summary>
/// Symbol reading shared by the generator and the analyzer.
/// </summary>
internal static partial class ScribeModel
{
    internal const string SerializableName = "StreamScribe.Serialization.ScribeSerializableAttribute";

    internal const string FieldName = "StreamScribe.Serialization.ScribeFieldAttribute";

    internal const string IgnoreName = "StreamScribe.Serialization.ScribeIgnoreAttribute";

    internal const string ConverterName = "StreamScribe.Serialization.ScribeConverterAttribute";

    internal const string UnionCaseName = "StreamScribe.Serialization.ScribeUnionCaseAttribute";

    internal static bool HasAttribute(ISymbol symbol, string fullName)
    {
        return FindAttribute(symbol, fullName) is not null;
    }

    internal static AttributeData? FindAttribute(ISymbol symbol, string fullName)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            var cls = attr.AttributeClass;
            if (cls is null)
            {
                continue;
            }

            if (cls.ToDisplayString() == fullName)
            {
                return attr;
            }
        }

        return null;
    }

    internal static int NamedInt(AttributeData attr, string name, int defaultValue)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is int value)
            {
                return value;
            }
        }

        return defaultValue;
    }

    internal static bool NamedBool(AttributeData attr, string name, bool defaultValue)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is bool value)
            {
                return value;
            }
        }

        return defaultValue;
    }

    internal static string? NamedString(AttributeData attr, string name)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name)
            {
                return pair.Value.Value as string;
            }
        }

        return null;
    }

    internal static FieldOptions ReadFieldOptions(AttributeData attr)
    {
        var options = new FieldOptions();
        if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is int order)
        {
            options.Order = order;
        }

        options.Order = NamedInt(attr, "Order", options.Order);
        options.Endian = NamedInt(attr, "Endian", 0);
        options.Format = NamedInt(attr, "Format", 0);
        options.Prefix = NamedInt(attr, "LengthPrefix", 0);
        options.FixedLength = NamedInt(attr, "FixedLength", 0);
        options.BitOffset = NamedInt(attr, "BitOffset", 0);
        options.BitWidth = NamedInt(attr, "BitWidth", 0);
        options.CountFrom = NamedString(attr, "CountFrom");
        options.When = NamedString(attr, "When");
        options.Optional = NamedBool(attr, "Optional", false);
        options.PadAfter = NamedInt(attr, "PadAfter", 0);
        options.Encoding = NamedInt(attr, "TextEncoding", 0);

        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == "Endian")
            {
                options.HasEndian = true;
                break;
            }
        }

        return options;
    }

    internal static ClassOptions ReadClassOptions(AttributeData attr)
    {
        return new ClassOptions
        {
            DefaultEndian = NamedInt(attr, "DefaultEndian", 0),
            DefaultPrefix = NamedInt(attr, "DefaultLengthPrefix", 0),
        };
    }

    internal static string? ConverterTypeDisplay(AttributeData attr)
    {
        if (attr.ConstructorArguments.Length > 0 &&
            attr.ConstructorArguments[0].Value is ITypeSymbol type)
        {
            return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        return null;
    }

    /// <summary>
    /// Reads the inline converter name from a <c>[ScribeConverter("name")]</c>
    /// attribute, or <c>null</c> for class converters.
    /// </summary>
    internal static string? ConverterNameDisplay(AttributeData attr)
    {
        if (attr.ConstructorArguments.Length > 0 &&
            attr.ConstructorArguments[0].Value is string name)
        {
            return name;
        }

        return null;
    }
}
