# StreamScribe Studio

Cross-platform graphical debugger/inspector for StreamScribe captures
(Windows, Linux, macOS). Built on [Avalonia](https://avaloniaui.net); the wire
format and engine are the same `StreamScribe` library the CLI tool uses — this
is a front-end, not a fork.

**New to Studio? Read the [User Manual](USER_MANUAL.md)** — a guided tour
of the demo capture, loading your own data, every pane and Tools action,
sessions/sharing, live capture and troubleshooting. This README is the
shorter reference.

<!-- Studio screenshots: embed one hero capture here (screenshots/01-demo-main.png; see screenshots/README.md). Replace this comment with the image embed + caption; delete the comment once in. -->

## Run

```
dotnet run --project tools/StreamScribe.Studio -c Release
```

(or build `StreamScribe.sln` and run the Studio project from your IDE — it is
part of the solution, under the `tools` folder.)

Then either:

- **File → Load demo capture** — generates a 26-frame in-memory capture
  (twenty `DemoPacket` + six `DemoTelemetry` frames from the built-in demo
  models in `Models/DemoModel.cs`, one of them carrying a 20 KB blob) so
  you can click around immediately — see the User Manual §3 for a guided
  tour,
- **File → Open model assembly…** — pick your app's DLL (the assembly that
  contains your `[ScribeSerializable]` model types, e.g. your Release build
  output); Studio lists those types in the Type dropdown (same
  `AssemblyLoadContext` mechanism as the `streamscribe` CLI), then
  **File → Open capture…** with a `.bin` capture file, or
- **Live sources** (toolbar "Live" row) — tail a growing capture file, listen
  on a TCP port for a connecting sender, or open a serial port; received
  bytes are scanned live with the selected framing options.

## What it does

- **Frame analysis** — scans the capture with `ScribeFraming.ScanFrames`
  (prefix width U32/U16/U8 and byte order selectable in the toolbar). The
  Frames list shows each frame's offset, declared payload length, and
  truncation state; selecting a frame shows its payload. A truncated final
  frame (incomplete header/payload) is flagged and completes as more bytes
  arrive from a live source.
- **Tagged envelopes** — switch Shape to "Tagged fields" to scan one tagged
  message with `ScribeTagged.ScanFields`: each field's tag, offset, and
  payload length, with truncated/out-of-order fields flagged. Selecting a
  field shows its payload.
- **Hex view with field sync** — offset/hex/ASCII dump of the selected
  payload as selectable lines. Selecting a decoded member highlights the hex
  lines covering its byte span; clicking a hex line selects the member that
  starts at (or before) that offset.
- **Decoded members** — structured decode via `ScribeDebug.InspectEntries`
  (the data behind the CLI's text inspect): dotted paths, encoding
  descriptions, value previews, and absent/truncated markers.
- **Live sources** — file tail (polls a capture file opened with
  `FileShare.ReadWrite`; restarts cleanly if the file is truncated/rotated),
  TCP listener (binds `0.0.0.0` on the given port; every accepted client's
  byte stream is appended), and serial port (`System.IO.Ports`, port + baud
  selectors; on Linux your user needs serial-device permission, typically
  the `dialout` group). "Follow latest" keeps the newest frame/field
  selected as data arrives; rescans are coalesced on the UI thread.
- **Wire baseline** — Tools → Verify baseline… checks a `ScribeBaseline.txt`
  against the selected type (`ScribeDebug.VerifyBaseline`) and lists any
  drift in the decoded pane; Tools → Dump baseline to… writes the current
  baseline for the selected type (`DumpBaseline`).
- **Schema preview** — the JSON/C#/TypeScript/Python/Go/Rust/Dart/Kotlin selector
  + "Show schema" renders `ScribeSchema.ToJsonSchema` / `ToCSharp` / `ToTypeScript` /
  `ToPython` / `ToGo` / `ToRust` / `ToDart` / `ToKotlin` for the selected type
  in the decoded pane (JSON pretty-printed; everything syntax-highlighted).
  Tools can copy the schema to the clipboard or save it to a file
  (`schema.json/.cs/.ts/.py/.go/.rs/.dart/.kt`). The opt-in **Annotate** toggle
  switches the preview (and copy/save) to copy-paste-ready annotated model code —
  C# `[ScribeField]` classes, TypeScript `defineModel` definitions, Python
  `@scribe_model` dataclasses, Go `scribe:"..."`-tagged structs; JSON/Rust/Dart/
  Kotlin have no StreamScribe runtime and stay plain. The toggle persists between
  runs (settings) and in saved sessions.
- **PCAP/PCAPNG import** — File → Open pcap/pcapng… extracts TCP/UDP payloads
  (Ethernet incl. VLAN, raw IP, BSD loopback, Linux cooked; IPv4/IPv6) and
  concatenates them for the normal framing scan; packet/skip counts land in
  the status line.
- **Capture diff** — Tools → Compare with capture… loads a second capture;
  Show capture diff lists differing bytes (offsets + A/B values), length
  delta, frame counts, and the selected frame's payload diff.
- **Hex search** — the hex pane footer searches the whole capture by hex
  pattern (`DE AD …`) or literal text; hits highlight violet alongside the
  amber member highlight, and Next/Prev (F3/Shift+F3) jumps frame + line +
  covering member.
- **Field watch / statistics / timeline** — Tools → Watch selected member
  lists that member's value in every frame; Capture statistics shows
  frame-size min/max/avg, a histogram and the member's value counts; Timeline
  bars payload sizes per frame.
- **Schema import** — File → Import JSON schema… turns a JSON Schema document
  into starting-point `[ScribeSerializable]` C# classes (shown highlighted in
  the Decoded pane; review framing details JSON Schema cannot express).
- **Hex editing** — Tools → Edit selected payload bytes… opens an editor over
  the selected payload; Apply splices the new bytes into the capture and
  rescans (live re-decode). Edits are tracked (Show hex edits) and revertible
  to the pre-edit capture.
- **Send/craft** — Tools → Send frame… sends hex bytes verbatim over TCP
  (`host:port` connect) or serial (selected port/baud).
- **Sessions, bookmarks, notes, sharing** — bookmark frames (★) and attach
  notes in the Frames pane footer; File → Save/Open session… persists
  assembly, type, capture, framing, selection, bookmarks and notes as JSON.
  Tools → Copy/Save share payload embeds the capture bytes so a teammate can
  open the same view via File → Open session/share… (the standalone app has no
  hosted backend, so shares travel as a file or clipboard JSON payload).
- **JS dissectors** — Tools → Run JS dissector… runs a Jint script over the
  selected payload. Globals: `bytes` (int array), `hex`, `length`;
  report fields with `entry(path, offset, length, description, preview)` or
  `marker(path, description)` — rows appear in the Decoded pane; usual
  hex highlighting.
- **Drag & drop + recent files** — drop an assembly DLL, capture, pcap/pcapng
  or session/share JSON anywhere on the window to open it; File → Recent files
  (persisted in `%AppData%/StreamScribe.Studio/settings.json`, along with the
  theme choice and window/splitter geometry) reopens recent files in one click.
- **Auto-detect framing** — Tools → Auto-detect framing tries all six
  prefix-width/byte-order combinations and selects the one with the most
  complete frames (ties broken by bytes covered).
- **Export decoded frames** — Tools → Export decoded frames (JSON/CSV) writes
  every frame/field with its decoded members (paths, descriptions, previews,
  offsets) to a file; Tools → Copy payload as C# array / Rust array / Python
  bytes copies the selected payload as a source literal.
- **Numeric member chart** — Tools → Chart selected member (numeric) plots a
  numeric member's per-frame values as a sparkline + axis chart in the Decoded
  pane (pairs with Watch).
- **PCAP tail** — File → Tail pcap/pcapng file… follows a growing capture file
  (e.g. from dumpcap/tshark); frames show their source packet
  (`pkt #n @HH:mm:ss.fffZ`) in the Frames list.
- **Paged hex view** — payloads larger than 16 KiB page through the hex pane
  with the Page buttons in its footer (search hits jump to their page).
- **Theme toggle** — Tools → Toggle light/dark theme; the forced-dark default
  can be switched to light, and the choice persists across runs.
- **Layout hash** — shown in the status bar for the selected type, so you can
  eyeball protocol-version skew against a peer.

- **Network capture** live source: pick a local interface, optionally set a
  BPF filter, and decoded payloads stream live (requires libpcap/Npcap;
  without it the status line says so and nothing else changes).
- **Decoded diff** (Tools menu): merges the A/B inspect walks by member path
  and shows changed/added/removed members side by side.
## Notes / limitations

- Live sources append *raw stream bytes* and scan them with the selected
  length-prefix options, exactly like a capture file — the sender side is
  your own code writing framed bytes to the file/socket/serial device.
- The hex display shows the selected payload 16 KiB per page (Page buttons in
  the hex footer; search navigates to the hit's page automatically); decoding
  always uses the full payload.
- Compiled XAML bindings are not enabled yet (classic reflection bindings);
  enabling them is a cleanup once the views settle.
- On Linux/Wayland, closing the window used to crash with a
  `TaskCanceledException` from Avalonia's D-Bus teardown
  ([AvaloniaUI/Avalonia#19523](https://github.com/AvaloniaUI/Avalonia/issues/19523)):
  `Avalonia.FreeDesktop` 11.3.24 pins `Tmds.DBus.Protocol` 0.21.3, whose
  blocking `Send` races dispatcher shutdown. The project pins
  `Tmds.DBus.Protocol` 0.92.0 directly (teardown via `Post` since 0.23.0;
  0.92.0 also patches GHSA-xrw6-gwf8-vvr9, which 0.23.0 trips as NU1903 —
  do not move to 0.93.0+, which removes the old type names
  Avalonia.FreeDesktop was compiled against); `Program.cs`
  also swallows that exact teardown cancellation as a safety net. If you
  still see the dump, delete `obj`/`bin` under `tools/StreamScribe.Studio`
  and run without `--no-restore` so the lifted version is restored.

## Layout

- `Program.cs` / `App.axaml(.cs)` — Avalonia bootstrap (Fluent theme).
- `Views/MainWindow.axaml(.cs)` — menu, grouped toolbar, and three panes
  (frames/tagged fields, hex, decoded members) separated by resizable
  splitters in a forced-dark Fluent theme; file-picker menu actions live in
  code-behind.
- `ViewModels/MainWindowViewModel.cs` — all state and operations (assembly
  loading, scanning, live sources, baseline/schema actions, search, diff,
  watch/stats, hex editing, sending, sessions/shares, JS dissectors).
- `ViewModels/HexDump.cs` — offset/hex/ASCII line formatting.
- `ViewModels/SchemaHighlighter.cs` — syntax highlighting for schema/model previews.
- `Services/AssemblyLoader.cs` — isolated `AssemblyLoadContext` loading,
  shared in spirit with the CLI tool.
- `Services/PcapReader.cs` — pcap/pcapng payload extraction.
- `Services/JsonSchemaModelGenerator.cs` — JSON Schema → C# model import.
- `Services/JsDissector.cs` — Jint script execution for JS dissectors.
- `Services/SessionFile.cs` — session/share JSON payload shape.
- `Services/StudioSettings.cs` — persisted preferences (recent files, theme,
  window bounds, pane widths) as JSON under the per-user application-data folder.
- `Models/DemoModel.cs` — built-in demo models for the demo capture.
