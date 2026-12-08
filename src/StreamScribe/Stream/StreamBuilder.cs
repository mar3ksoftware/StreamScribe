using StreamScribe.Stream.Exceptions;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Stream;

/// <summary>
/// A builder for creating streams with optional initial context.
/// </summary>
public sealed class StreamBuilder : IStreamBuilder
{
    private IEnumerable<byte>? Context { get; set; }

    /// <summary>
    /// Get a new instance of <see cref="IStreamBuilder"/>.
    /// </summary>
    public static IStreamBuilder GetInstance()
    {
        return new StreamBuilder();
    }

    /// <summary>Create a mutable stream without initial context.</summary>
    public static IMutableStream CreateMutable() => new MutableStream();

    /// <summary>Create a mutable stream over a copy of <paramref name="context"/>.</summary>
    public static IMutableStream CreateMutable(ReadOnlyMemory<byte> context)
        => new MutableStream(context.ToArray());

    /// <summary>Create an immutable stream over a copy of <paramref name="context"/>.</summary>
    public static IImmutableStream CreateImmutable(ReadOnlyMemory<byte> context)
        => new ImmutableStream(context.ToArray());

    /// <summary>Create an immutable stream with optional initial context.</summary>
    public IImmutableStream BuildImmutableStream()
    {
        if (Context == null)
        {
            throw new ContextNullException($"{typeof(IImmutableStream)} requires initial {nameof(Context)} of {typeof(IEnumerable<byte>)} to be provided.");
        }
        var ctx = Context;
        Context = null; // consume-once: a builder reuse no longer leaks the previous context (v1 bug)
        return new ImmutableStream(ctx);
    }

    /// <summary>Create a mutable stream with optional initial context.</summary>
    public IMutableStream BuildMutableStream()
    {
        if (Context == null)
        {
            return new MutableStream();
        }
        var ctx = Context;
        Context = null; // consume-once (see above)
        return new MutableStream(ctx);
    }

    /// <summary>
    /// Set the initial context for the stream to be built.
    /// </summary>
    public IStreamBuilder WithContext(IEnumerable<byte> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Context = context;
        return this;
    }
}
