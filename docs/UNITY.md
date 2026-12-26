# Using StreamScribe in Unity

StreamScribe models are plain C# objects with no `UnityEngine` dependency, so
the same model assembly compiles in a Unity project and in a plain .NET test
project. That split is the recommended setup: keep the `[ScribeSerializable]`
models in a plain class library (referencing the StreamScribe NuGet through
your usual NuGet workflow), reference that library from Unity, and cover the
wire format with xUnit tests outside Unity (`DumpBaseline`, golden vectors,
round-trips). The Unity side then only moves bytes.

## Unity package (UPM)

`unity/com.mar3ksoftware.streamscribe` in this repository is a Unity Package
Manager package (`com.mar3ksoftware.streamscribe`, Unity 2021.3+). Because
Unity's compiler is C# 9 while the library sources use newer syntax, the
package ships a **precompiled netstandard2.1 DLL** (`Plugins/StreamScribe.dll`)
built from the same sources via `src/StreamScribe.Unity`:

```sh
dotnet build src/StreamScribe.Unity -c Release
cp src/StreamScribe.Unity/bin/Release/netstandard2.1/StreamScribe.dll \
   unity/com.mar3ksoftware.streamscribe/Plugins/
```

Install it from Package Manager → *Add package from disk…* (this folder), by
path in `Packages/manifest.json`, or by git URL
(`https://github.com/mar3ksoftware/StreamScribe.git?path=unity/com.mar3ksoftware.streamscribe`
— build and copy the DLL as above first; it is not built in git). The
`Samples~/SmokeTest` sample logs `OK` on Play when the round-trip works.

Differences from the .NET build: reflection backend only (Unity does not run
source generators — bytes are identical), no `ScribePipeFraming`, no Brotli
converter, no `Half` members. See the package README for details.

Since 3.3.0 the StreamScribe NuGet package also ships a `netstandard2.1` asset
(same exclusions as the UPM DLL: no `ScribePipeFraming`, no Brotli converter,
no `Half` members), so Unity projects using NuGet-for-Unity (or any
netstandard2.1 consumer, e.g. Godot) can reference the package directly
instead of the precompiled DLL. The UPM package remains the no-NuGet path.
## Which backend runs in Unity

Both backends produce identical bytes (see `docs/WIRE-SPEC.md`):

- If the Roslyn component runs during the Unity build (MSBuild-based Unity
  builds load analyzers shipped in a NuGet package's `analyzers/dotnet/cs`
  folder), `partial` models get generated `ScribeWriteTo`/`ScribeReadFrom`
  methods with no runtime reflection.
- If it does not run, the same calls transparently use the reflection
  `ScribeSerializer` — the bytes are identical either way.

If you are unsure which backend your build uses, serialize a model in the
Unity player and compare the bytes against the expected golden vector (or
`LayoutHash`) from your CI tests. Do not guess; check one packet.

## IL2CPP and trimming

IL2CPP builds strip aggressively, so tell the linker to keep what the
serializer touches. The generated methods are trim-safe by construction (no
runtime code generation), but the linker may still remove them — or the
reflection fallback's member access — if it considers them unused. Cover both
with a `link.xml` next to your model assembly:

```xml
<linker>
  <!-- Your models: keep every serializable member. -->
  <assembly fullname="MyGame.Models" preserve="all" />
  <!-- StreamScribe: keep converters and the serialization engine. -->
  <assembly fullname="StreamScribe" preserve="all" />
</linker>
```

If you write custom `IScribeConverter`s, they live in your model assembly and
are covered by the first rule. Lambda-based inline converters
(`ScribeConverters.Register`) allocate delegates and are not trim-safe — in
AOT builds prefer converter classes.

## Runtime notes

- The serializer only uses the BCL member types listed in `docs/WIRE-SPEC.md`.
  If your Unity scripting runtime predates one of them (e.g. very old Mono
  without `System.Half`), simply avoid that member type.
- Send packets over the transport with `ScribeFraming` (length-prefixed frames
  over any `Stream`), and run the `ScribeProtocol` handshake once per
  connection so mismatched client/server builds fail fast with a fingerprint
  instead of misreading each other's packets (see `docs/GRPC.md` for the same
  pattern over gRPC).
- Debugging tools (`ScribeDebug.DumpLayout`, `Inspect`, `LayoutHash`) are plain
  synchronous methods and run fine in the Unity editor — paste a captured
  packet into an editor test and read the annotated dump.
