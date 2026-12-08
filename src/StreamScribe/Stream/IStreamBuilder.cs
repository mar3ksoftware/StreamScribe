using StreamScribe.Stream.Generic;

namespace StreamScribe.Stream;

/// <summary>
/// Interface for building streams with specific configurations.
/// </summary>
public interface IStreamBuilder
{
    /// <summary>
    /// Builds an immutable stream based on the current configuration.
    /// </summary>
    /// <returns>The built immutable stream.</returns>
    IImmutableStream BuildImmutableStream();

    /// <summary>
    /// Builds a mutable stream based on the current configuration.
    /// </summary>
    /// <returns>The built mutable stream.</returns>
    IMutableStream BuildMutableStream();

    /// <summary>
    /// Sets the context for the stream builder.
    /// </summary>
    /// <param name="context">The context to set.</param>
    /// <returns>The updated stream builder.</returns>
    IStreamBuilder WithContext(IEnumerable<byte> context);
}
