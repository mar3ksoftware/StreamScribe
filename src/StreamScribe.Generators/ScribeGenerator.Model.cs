using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;
namespace StreamScribe.Generators;

public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private static GenType? TryCreateUnionModel(
        INamedTypeSymbol type,
        System.Collections.Generic.List<(int Tag, Microsoft.CodeAnalysis.ITypeSymbol CaseType, Microsoft.CodeAnalysis.AttributeData Attr)> unionCases)
    {
        if (type.TypeKind != TypeKind.Class || type.IsStatic || !type.IsAbstract || type.IsGenericType)
        {
            return null;
        }

        var modelAccessibility = AccessibilityKeyword(type.DeclaredAccessibility);
        if (modelAccessibility is null || !IsPartial(type))
        {
            return null;
        }

        // Union roots carry no wire members; data lives on the case types.
        foreach (var m in type.GetMembers())
        {
            if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, type))
            {
                continue;
            }

            if ((m is IFieldSymbol || m is IPropertySymbol) &&
                ScribeModel.HasAttribute(m, ScribeModel.FieldName))
            {
                return null;
            }
        }

        var seen = new System.Collections.Generic.HashSet<int>();
        var cases = new System.Collections.Generic.List<GenUnionCase>();
        foreach (var (tag, caseType, _) in unionCases)
        {
            if (tag < 0 || !seen.Add(tag))
            {
                return null;
            }

            if (caseType is not INamedTypeSymbol named ||
                named.TypeKind != TypeKind.Class ||
                named.IsAbstract ||
                named.IsStatic ||
                named.IsGenericType)
            {
                return null;
            }

            if (ScribeModel.FindAttribute(named, ScribeModel.SerializableName) is null)
            {
                return null;
            }

            if (ScribeModel.ReadUnionCases(named).Count > 0)
            {
                return null;
            }

            var assignable = false;
            for (var b = named.BaseType; b is not null; b = b.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(b, type))
                {
                    assignable = true;
                    break;
                }
            }

            if (!assignable)
            {
                return null;
            }

            cases.Add(new GenUnionCase
            {
                Tag = tag,
                CaseDisplay = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                CaseSymbol = named,
            });
        }

        cases.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        var model = new GenType
        {
            Name = type.Name,
            Keyword = TypeKeyword(type),
            Accessibility = modelAccessibility,
            FullDisplay = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            IsUnion = true,
            UnionCases = cases,
        };

        if (!FillContainers(type, model))
        {
            return null;
        }

        model.HintName = HintName(type);
        return model;
    }

    private static GenType? TryCreateModel(INamedTypeSymbol type)
    {
        var unionCases = ScribeModel.ReadUnionCases(type);
        if (unionCases.Count > 0)
        {
            return TryCreateUnionModel(type, unionCases);
        }

        if (type.IsGenericType || type.IsStatic || type.IsAbstract || type.TypeKind == TypeKind.Interface)
        {
            return null;
        }

        if (!IsPartial(type))
        {
            return null;
        }

        if (type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Struct)
        {
            return null;
        }

        var classAttr = ScribeModel.FindAttribute(type, ScribeModel.SerializableName);
        if (classAttr is null)
        {
            return null;
        }

        var classOptions = ScribeModel.ReadClassOptions(classAttr);
        if (ScribeModel.EndianName(classOptions.DefaultEndian) is null)
        {
            return null;
        }

        // No attributed members may live in a base type: generated code inside the
        // derived type could not reach private base members.
        for (var b = type.BaseType; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
        {
            foreach (var m in b.GetMembers())
            {
                if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, b))
                {
                    continue;
                }

                if ((m is IFieldSymbol || m is IPropertySymbol) &&
                    ScribeModel.HasAttribute(m, ScribeModel.FieldName))
                {
                    return null;
                }
            }
        }

        if (!type.IsValueType)
        {
            var hasEmptyCtor = false;
            foreach (var ctor in type.Constructors)
            {
                if (!ctor.IsStatic && ctor.Parameters.Length == 0)
                {
                    hasEmptyCtor = true;
                    break;
                }
            }

            if (!hasEmptyCtor)
            {
                return null;
            }
        }

        var members = new System.Collections.Generic.List<GenMember>();
        foreach (var m in type.GetMembers())
        {
            if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, type))
            {
                continue;
            }

            ITypeSymbol? memberType = null;
            if (m is IFieldSymbol field)
            {
                if (field.IsStatic || field.IsReadOnly || field.IsRequired)
                {
                    return null;
                }

                memberType = field.Type;
            }
            else if (m is IPropertySymbol property)
            {
                if (property.IsStatic || property.IsIndexer || property.IsRequired)
                {
                    return null;
                }

                var getter = property.GetMethod;
                var setter = property.SetMethod;
                if (getter is null || setter is null || setter.IsInitOnly)
                {
                    return null;
                }

                memberType = property.Type;
            }
            else
            {
                continue;
            }

            var attr = ScribeModel.FindAttribute(m, ScribeModel.FieldName);
            if (attr is null)
            {
                continue;
            }

            if (ScribeModel.HasAttribute(m, ScribeModel.IgnoreName))
            {
                return null;
            }

            if (memberType is null || memberType is IErrorTypeSymbol)
            {
                return null;
            }

            var options = ScribeModel.ReadFieldOptions(attr);
            var converterAttr = ScribeModel.FindAttribute(m, ScribeModel.ConverterName);
            string? converterDisplay = null;
            string? converterName = null;
            if (converterAttr is not null)
            {
                converterDisplay = ScribeModel.ConverterTypeDisplay(converterAttr);
                converterName = ScribeModel.ConverterNameDisplay(converterAttr);
                if (converterDisplay is null && converterName is null)
                {
                    return null;
                }
            }

            var facts = ScribeModel.Classify(memberType);
            if (facts.Kind == ScribeKind.Unsupported)
            {
                return null;
            }

            var member = new GenMember
            {
                Name = m.Name,
                Facts = facts,
                Options = options,
                ConverterDisplay = converterDisplay,
                ConverterName = converterName,
                MemberType = memberType,
                MemberIsValueType = memberType.IsValueType,
                IsBitField = options.IsBitField,
                CountFrom = options.CountFrom,
                When = options.When,
            };

            if (!FillTypeDetails(member))
            {
                return null;
            }

            if ((facts.Kind == ScribeKind.Array || facts.Kind == ScribeKind.List) && memberType is not null)
            {
                var elementType = GetElementSymbol(memberType);
                if (elementType is not null)
                {
                    member.ElementIsValueType = elementType.IsValueType;
                    if (elementType is INamedTypeSymbol elementNamed && elementType.TypeKind == TypeKind.Enum)
                    {
                        member.ElementCodecSymbol = elementNamed.EnumUnderlyingType;
                    }
                    else
                    {
                        member.ElementCodecSymbol = elementType;
                    }
                }
            }

            members.Add(member);
        }

        if (members.Count == 0)
        {
            return null;
        }

        if (!ValidateMembers(members, classOptions))
        {
            return null;
        }

        members.Sort(static (a, b) => a.Options.Order.CompareTo(b.Options.Order));

        var modelAccessibility = AccessibilityKeyword(type.DeclaredAccessibility);
        if (modelAccessibility is null)
        {
            return null;
        }

        var model = new GenType
        {
            Name = type.Name,
            Keyword = TypeKeyword(type),
            Accessibility = modelAccessibility,
            FullDisplay = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            Members = members,
        };

        foreach (var member in members)
        {
            member.ResolvedEndian = member.Options.HasEndian ? member.Options.Endian : classOptions.DefaultEndian;
            member.EndianName = ScribeModel.EndianName(member.ResolvedEndian) ?? string.Empty;
            if (member.EndianName.Length == 0)
            {
                return null;
            }

            member.FormatName = ScribeModel.FormatName(member.Options.Format) ?? string.Empty;
            member.EncodingName = ScribeModel.EncodingName(member.Options.Encoding) ?? string.Empty;
            if (member.FormatName.Length == 0 || member.EncodingName.Length == 0)
            {
                return null;
            }

            var resolvedPrefix = member.Options.Prefix != 0
                ? member.Options.Prefix
                : (classOptions.DefaultPrefix != 0 ? classOptions.DefaultPrefix : 5);
            member.ResolvedPrefix = resolvedPrefix;
            member.PrefixName = ScribeModel.PrefixName(resolvedPrefix) ?? string.Empty;
            if (member.PrefixName.Length == 0)
            {
                return null;
            }

            if (member.Options.Optional)
            {
                model.HasOptional = true;
            }

            // Variable-size members need a real framing prefix; None only works
            // with FixedLength or CountFrom (validated separately above).
            if (member.Options.FixedLength == 0 && member.CountFrom is null && member.ResolvedPrefix == 1)
            {
                switch (member.Facts.Kind)
                {
                    case ScribeKind.String:
                    case ScribeKind.Bytes:
                    case ScribeKind.Array:
                    case ScribeKind.List:
                        return null;
                }
            }
        }

        var bitGroups = BuildBitGroups(members);
        if (bitGroups is null)
        {
            return null;
        }

        model.BitGroups = bitGroups;

        if (!FillContainers(type, model))
        {
            return null;
        }

        model.HintName = HintName(type);
        return model;
    }
}
