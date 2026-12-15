namespace StreamScribe.Serialization;

/// <summary>
/// Declares one case of a polymorphic union on an abstract <c>[ScribeSerializable]</c>
/// base class. The discriminator tag is written first (<c>VarUInt32</c>), followed by
/// the case's own members.
/// </summary>
/// <remarks>
/// <para>
/// The union root must be an <c>abstract</c> class carrying no <c>[ScribeField]</c>
/// members of its own. Each case must be a concrete type deriving from the root.
/// Always serialize and deserialize through the root type — the tag makes the bytes
/// self-describing, so a newer peer's unknown tag throws a version-skew error instead
/// of misreading.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [ScribeSerializable]
/// [ScribeUnionCase(1, typeof(Circle))]
/// [ScribeUnionCase(2, typeof(Rect))]
/// public abstract partial class Shape { }
///
/// [ScribeSerializable]
/// public sealed partial class Circle : Shape
/// {
///     [ScribeField(0)] public int Radius { get; set; }
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class ScribeUnionCaseAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeUnionCaseAttribute"/> class.
    /// </summary>
    /// <param name="tag">The discriminator tag (>= 0, unique within the union).</param>
    /// <param name="caseType">The concrete case type deriving from the union root.</param>
    public ScribeUnionCaseAttribute(int tag, Type caseType)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tag);
        ArgumentNullException.ThrowIfNull(caseType);
        Tag = tag;
        CaseType = caseType;
    }

    /// <summary>
    /// Gets the discriminator tag written before the case payload.
    /// </summary>
    public int Tag { get; }

    /// <summary>
    /// Gets the concrete case type deriving from the union root.
    /// </summary>
    public Type CaseType { get; }
}
