namespace StreamScribe.Serialization;

/// <summary>
/// Explicitly excludes a field or property from attribute-driven serialization.
/// </summary>
/// <remarks>
/// Members without <see cref="ScribeFieldAttribute"/> are already ignored, so this
/// marker only documents intent. Combining it with <see cref="ScribeFieldAttribute"/>
/// on the same member fails plan validation with
/// <see cref="ScribeSerializationException"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class ScribeIgnoreAttribute : Attribute
{
}
