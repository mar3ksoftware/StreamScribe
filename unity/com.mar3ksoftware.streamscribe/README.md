# StreamScribe for Unity

Schema-driven binary serialization for Unity (2021.3+, .NET Standard 2.1).
The wire format is frozen and byte-identical across the .NET, TypeScript,
Python and Go ports, so packets produced here decode everywhere else (and
vice versa). See the repository's `docs/WIRE-SPEC.md` for the format and
`docs/UNITY.md` for the full Unity guide (IL2CPP/linker settings, backend
notes, debugging).

## This package ships a precompiled DLL

Unity's compiler is C# 9, while the library sources use newer syntax, so the
package does not compile the library from source. Instead it references
`Plugins/StreamScribe.dll`, built for `netstandard2.1` from the same sources
(`src/StreamScribe.Unity` in the repository). **Build the DLL once and drop
it into `Plugins/` before first use:**

```sh
# from the StreamScribe repository root (needs the .NET SDK)
dotnet build src/StreamScribe.Unity -c Release
cp src/StreamScribe.Unity/bin/Release/netstandard2.1/StreamScribe.dll \
   unity/com.mar3ksoftware.streamscribe/Plugins/
```

## Install

- **Local folder:** Package Manager → Add package from disk… → select this
  folder's `package.json`. For a project inside this repository you can also
  add it by path in `Packages/manifest.json`:
  `"com.mar3ksoftware.streamscribe": "file:../StreamScribe/unity/com.mar3ksoftware.streamscribe"`.
- **Git URL:** once this folder is pushed, add
  `https://github.com/mar3ksoftware/StreamScribe.git?path=unity/com.mar3ksoftware.streamscribe`
  — note the DLL is not built in git, so build it as above and commit/copy it
  into `Plugins/` in your own fork/project if you install that way.

Either way, first import generates the DLL's `.meta`; leave the defaults
(Editor + all platforms, Auto Referenced) unless you have a reason not to.

## Quick start

```csharp
using StreamScribe.Serialization;

[ScribeSerializable]
public sealed class PlayerState
{
    [ScribeField(0)] public int Id;
    [ScribeField(1)] public string Name = string.Empty;
    [ScribeField(2)] public byte[] Blob = Array.Empty<byte>();
}

byte[] bytes = ScribeSerializer.Serialize(player);
PlayerState copy = ScribeSerializer.Deserialize<PlayerState>(bytes);
```

The `Samples~/SmokeTest` sample (Package Manager → Samples → Import) runs
exactly this round-trip in `Start()` and logs `OK`/`FAIL` — a one-minute
sanity check after installing.

## Notes and limitations (Unity build)

- **Reflection backend.** Unity does not run Roslyn source generators, so
  models serialize through the reflection `ScribeSerializer`. Bytes are
  identical to the generated path on .NET; only speed differs.
- **No Pipelines framing.** `ScribePipeFraming` (PipeReader/PipeWriter) is
  not in the Unity build — use `ScribeFraming` over `Stream`, or the
  memory/`IBufferWriter` APIs.
- **No Brotli converter.** `System.IO.Compression.BrotliStream` is not
  available; the LZ4 and CRC32 converters are included.
- **No `Half` members.** `System.Half` is not in netstandard2.1; use
  `float`/`double`. (The shared schema/type-plan code still recognizes the
  type name; the field just cannot be declared in Unity code.)
- **IL2CPP acceleration fallbacks.** The library's compiled accessors
  (`DynamicMethod`) are unavailable under IL2CPP and fall back to reflection
  automatically; SSE4.2 CRC32C acceleration is compiled out on
  netstandard2.1 (software loop, identical results). Add a `link.xml`
  preserving your model assembly and `StreamScribe` (see `docs/UNITY.md`).
- **Versioning.** The package version tracks the library version in
  lockstep; bump both together at release time (the repository's
  `AGENTS.md` documents the family rules).

License: GPL-3.0-only (see the repository `LICENSE.txt`).
