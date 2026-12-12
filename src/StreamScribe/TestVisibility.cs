// Unconditional friend-assembly declaration so StreamScribe.Tests can exercise
// the internal stream/pointer types in every configuration (Debug and Release).
// (The historical per-type `#if DEBUG` guards hide internals from Release test
// builds. Keeping this separate avoids touching those files; duplicate
// identical InternalsVisibleTo attributes are legal.)
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("StreamScribe.Tests")]
