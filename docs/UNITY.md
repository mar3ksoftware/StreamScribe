# Using StreamScribe in Unity

StreamScribe models are plain C# objects with no `UnityEngine` dependency, so
the same model assembly compiles in a Unity project and in a plain .NET test
project. That split is the recommended setup: keep the `[ScribeSerializable]`
models in a plain class library (referencing the StreamScribe NuGet through
your usual NuGet workflow), reference that library from Unity, and cover the
wire format with xUnit tests outside Unity (`DumpBaseline`, golden vectors,
round-trips). The Unity side then only moves bytes.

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
