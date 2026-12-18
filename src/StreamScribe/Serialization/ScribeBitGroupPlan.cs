using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

// Validated, ordered member list for one [ScribeSerializable] type.
// Members sharing one Order value that are packed into a single storage unit.
internal sealed class ScribeBitGroupPlan
{
    internal int Order;
    internal int StorageBits;
    internal Endian Endian;
    internal ScribeMemberPlan[] Members = Array.Empty<ScribeMemberPlan>();
}
