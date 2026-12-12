namespace StreamScribe.Serialization;

/// <summary>
/// Runtime limits for attribute-driven deserialization.
/// </summary>
/// <remarks>
/// <para>
/// Length-prefixed data can declare absurd sizes; without a cap, a single hostile
/// packet can force huge allocations. These limits turn that into a
/// <see cref="ScribeSerializationException"/> instead of an
/// <see cref="OutOfMemoryException"/>.
/// </para>
/// <para>
/// Pass an instance to the <c>Deserialize</c> overloads that accept it, or mutate
/// <see cref="Default"/> to change the process-wide behavior.
/// </para>
/// </remarks>
public sealed class ScribeSerializerOptions
{
    /// <summary>
    /// Gets the process-wide default options. Mutate its properties to change the
    /// defaults, or pass an explicit instance per call.
    /// </summary>
    public static ScribeSerializerOptions Default { get; } = new ScribeSerializerOptions();

    /// <summary>
    /// Gets or sets the maximum number of items or bytes accepted for a single
    /// length-prefixed or fixed-size read (string payloads, byte buffers, array and
    /// list element counts). Reads declaring more throw
    /// <see cref="ScribeSerializationException"/>. Defaults to 1,000,000.
    /// </summary>
    public int MaxArrayLength { get; set; } = 1_000_000;

    /// <summary>
    /// Gets or sets the maximum nesting depth (nested types inside nested types,
    /// including collection elements) accepted while deserializing. Exceeding it
    /// throws <see cref="ScribeSerializationException"/>. Defaults to 64.
    /// </summary>
    public int MaxDepth { get; set; } = 64;
}
