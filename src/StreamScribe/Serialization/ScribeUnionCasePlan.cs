using StreamScribe.Stream.Generic;

using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace StreamScribe.Serialization;

// One case of a polymorphic union: discriminator tag plus the case's own plan.
internal sealed class ScribeUnionCasePlan
{
    internal int Tag;
    internal Type CaseType = typeof(object);
    internal ScribeTypePlan CasePlan = null!;
}
