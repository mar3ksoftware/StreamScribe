using System.Runtime.CompilerServices;

#if DEBUG
[assembly: InternalsVisibleTo("StreamScribe.Tests")]
#endif

namespace StreamScribe.Stream.Generic;

internal sealed class ImmutableStream : ReadContext, IImmutableStream
{
    internal ImmutableStream(IEnumerable<byte> context) : base(context)
    {
    }

    public override object Clone()
    {
        // Heap copy on purpose: streams can be 64K+ (see test customization);
        // stackalloc of caller-controlled size risks stack overflow.
        var count = Length;
        var copy = new byte[count];
        for (var i = 0; i < count; i++)
        {
            copy[i] = this[i];
        }
        return new ImmutableStream(copy);
    }
}
