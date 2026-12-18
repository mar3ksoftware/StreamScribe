using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

// How a member is encoded on the wire.
internal enum ScribeMemberKind
{
    Primitive,
    String,
    Bytes,
    Array,
    List,
    Nested,
}
