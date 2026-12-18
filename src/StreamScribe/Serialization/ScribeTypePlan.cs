using StreamScribe.Stream.Generic;

using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace StreamScribe.Serialization;

// One case of a polymorphic union: discriminator tag plus the case's own plan.
internal sealed partial class ScribeTypePlan
{
    internal Type Type = typeof(object);

    internal ScribeMemberPlan[] Members = Array.Empty<ScribeMemberPlan>();

    internal Dictionary<int, ScribeBitGroupPlan> BitGroups = new();

    internal bool IsUnion;

    internal ScribeUnionCasePlan[] UnionCases = Array.Empty<ScribeUnionCasePlan>();

    private static readonly HashSet<Type> PrimitiveCodecs = new()
    {
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
        typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(Half),
        typeof(bool), typeof(char), typeof(Guid), typeof(DateTime),
        typeof(TimeSpan), typeof(DateTimeOffset), typeof(decimal),
    };

    internal static ScribeTypePlan Build(Type type, HashSet<Type> stack)
    {
        var classAttr = type.GetCustomAttribute<ScribeSerializableAttribute>(inherit: true);
        if (classAttr is null)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' is not marked with [ScribeSerializable].");
        }

        if (Nullable.GetUnderlyingType(type) != null)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' is a nullable value type, which is not supported. Use the underlying type instead.");
        }

        var unionCases = ReadUnionCaseAttributes(type);
        if (unionCases.Count == 0 && (type.IsInterface || type.IsAbstract))
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' must be a concrete class or struct.");
        }

        if (!stack.Add(type))
        {
            throw new ScribeSerializationException(
                $"Recursive type '{type.FullName}' is not supported. Break the cycle with an explicit id/lookup instead of nesting.");
        }

        try
        {
            var members = new List<ScribeMemberPlan>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                const BindingFlags flags =
                    BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
                    BindingFlags.Public | BindingFlags.NonPublic;

                foreach (var field in t.GetFields(flags))
                {
                    var attr = field.GetCustomAttribute<ScribeFieldAttribute>(inherit: false);
                    if (attr is null)
                    {
                        continue;
                    }

                    RejectIgnored(field, type);
                    if (field.IsStatic)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(field)}' is static and cannot be serialized. Remove [ScribeField].");
                    }

                    if (field.IsInitOnly)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(field)}' is readonly and cannot be deserialized. Make it writable.");
                    }

                    members.Add(BuildMember(field, field.FieldType, attr, classAttr, stack));
                }

                foreach (var property in t.GetProperties(flags))
                {
                    var attr = property.GetCustomAttribute<ScribeFieldAttribute>(inherit: false);
                    if (attr is null)
                    {
                        continue;
                    }

                    RejectIgnored(property, type);
                    if (property.GetIndexParameters().Length > 0)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is an indexer and cannot be serialized. Remove [ScribeField].");
                    }

                    var getter = property.GetGetMethod(nonPublic: true);
                    var setter = property.GetSetMethod(nonPublic: true);
                    if (getter is null)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' has no getter and cannot be serialized.");
                    }

                    if (getter.IsStatic)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is static and cannot be serialized. Remove [ScribeField].");
                    }

                    if (setter is null)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' has no setter and cannot be deserialized. Add a setter (it may be private).");
                    }

                    if (IsInitOnlySetter(setter))
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is init-only and cannot be deserialized. Use a settable property.");
                    }

                    members.Add(BuildMember(property, property.PropertyType, attr, classAttr, stack));
                }
            }

            if (members.Count == 0 && unionCases.Count == 0)
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has no members marked with [ScribeField].");
            }

            if (unionCases.Count > 0)
            {
                return BuildUnionPlan(type, unionCases, members, stack);
            }

            foreach (var member in members)
            {
                if (member.Order < 0)
                {
                    throw new ScribeSerializationException(
                        $"Member '{type.FullName}.{member.Name}' has no Order. Set [ScribeField(Order)] to a value >= 0.");
                }
            }

            // Bit fields that share one Order pack into a single storage unit
            // (validated by BuildBitGroups below); only whole members must
            // have unique Order values.
            var duplicates = members
                .GroupBy(m => m.Order)
                .Where(g => g.Count() > 1 && g.All(m => !m.IsBitField))
                .Select(g => g.Key)
                .ToArray();
            if (duplicates.Length > 0)
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has duplicate [ScribeField] Order values: {string.Join(", ", duplicates)}.");
            }

            members.Sort((a, b) =>
            {
                var order = a.Order.CompareTo(b.Order);
                if (order != 0)
                {
                    return order;
                }

                var offset = a.BitOffset.CompareTo(b.BitOffset);
                if (offset != 0)
                {
                    return offset;
                }

                return string.CompareOrdinal(a.Name, b.Name);
            });

            ValidateTrailingOptional(members, type);
            ResolveCountSources(members, type);
            ResolveConditionSources(members, type);
            var bitGroups = BuildBitGroups(members, type);

            return new ScribeTypePlan { Type = type, Members = members.ToArray(), BitGroups = bitGroups };
        }
        finally
        {
            stack.Remove(type);
        }
    }
}
