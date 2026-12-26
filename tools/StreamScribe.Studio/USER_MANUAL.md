# StreamScribe Studio — User Manual

StreamScribe Studio is a graphical debugger/inspector for binary captures
written with the [StreamScribe](https://perchance.org/streamscribe) library.
It doesn't have a format of its own: it runs the same `StreamScribe` engine
the `streamscribe` CLI uses, loads your `[ScribeSerializable]` model types,
splits a capture into frames, and shows you the bytes and the decoded fields
side by side — synchronized, so clicking a field highlights its bytes and
clicking a byte selects the field covering it.

This manual walks the whole application: first a guided tour of the built-in
demo (§3), then loading your own data (§4), the three panes (§5), framing
options (§6), schema preview and the Annotate toggle (§7), every Tools menu
entry (§8), sessions and sharing (§9), settings (§10), live capture (§11),
shortcuts (§12) and troubleshooting (§13).

## 1. What you need

- The Studio project, built from source (it's part of `StreamScribe.sln`):

  ```
  dotnet run --project tools/StreamScribe.Studio -c Release
  ```

  or build the solution and run the Studio project from your IDE. Works on
  Windows, Linux and macOS; dark theme by default (Tools → Toggle
  light/dark theme switches, and the choice is remembered).

- Something to inspect: either the built-in demo capture (§3 — nothing else
  needed), or:
  - an **assembly** (DLL) containing your `[ScribeSerializable]` model types,
    plus
  - a **capture** — a `.bin` file of framed bytes, a `.pcap`/`.pcapng` file,
    or a live source (§4, §11).

Hover tooltips are everywhere in Studio; most controls explain themselves.
This manual explains the workflows behind them.

## 2. The window at a glance

```
┌ Menu bar: File · Tools ─────────────────────────────────────────────┐
├ Toolbar: Model assembly · Type · Capture (readouts)                 │
│          Shape · Frame prefix · Endian · Rescan (F5)                │
│          Live source … · Follow latest · Start/Stop ·               │
│          Schema format · Annotate ☐ · Show schema                   │
├ (optional strips: hex editor / send-craft, when opened)            │
├ Frames/tags │ Hex — selected payload │ Decoded members               │
│             │                         │                               │
├ Status line (results, layout hash, errors) ────────────────────────┤
└──────────────────────────────────────────────────────────────────────┘
```

- **Left pane** — the frames (or tagged fields) found in the capture.
- **Middle pane** — a hex/ASCII dump of the selected frame's payload,
  16 KiB per page, with search and paging controls in its footer.
- **Right pane** — the structured decode of the selected payload: dotted
  member paths, offsets, encoding descriptions and value previews. Several
  Tools actions (schema preview, baselines, watch, statistics, chart, diff,
  JS dissectors…) also present their output here.
- The two **splitters** between panes are draggable; pane widths and the
  window geometry are remembered between runs.
- The **status line** at the bottom reports load results, scan outcomes and
  the selected type's **layout hash** — handy for checking whether you and a
  peer are running the same protocol version.

## 3. Guided tour: the built-in demo capture

**File → Load demo capture** generates a capture in memory — no files
needed. It contains **26 frames**: twenty `DemoPacket` frames followed by
six `DemoTelemetry` frames, all deterministic (same bytes every time). The
demo models live in `tools/StreamScribe.Studio/Models/DemoModel.cs`, so you
can read exactly what you're looking at.

Try, in order:

1. **Click through the Frames list.** Each row shows the frame number, its
   offset in the capture, its declared payload length and whether it is
   complete. Selecting a frame shows its payload in the Hex pane and decodes
   it into the right-hand members.
2. **Click a decoded member** (e.g. `Header.Magic`, `Samples[2]`,
   `Trailer`). Its bytes light up amber in the hex pane. Now **click a hex
   line** instead — the member covering that offset gets selected. This
   two-way sync is the core of the tool.
3. **Spot the conditional members.** Alternate frames decode with and
   without `Trailer` (gated on the `HasTrailer` bool) and with and without
   `DebugNote` (gated on `Channel == Debug`). Watch the members appear and
   disappear as you step through frames.
4. **Look at the encodings.** `Sequence` is a varint, `BigCounter` is
   big-endian (its hex bytes read backwards compared to its little-endian
   neighbours), `Ticker`/`Tag` are fixed-size with no length prefix,
   `Samples` has no count prefix either — its count comes from the explicit
   `SampleCount` header field — and `SyncWord` is followed by two zero pad
   bytes that are skipped on decode.
5. **Find the big one.** The fourth packet carries a 20 KB `Blob`. Select
   it: the hex pane now pages 16 KiB at a time — use the **◀ Page / Page ▶**
   buttons in the hex footer. (Decoding always uses the full payload.)
6. **Search (F3).** In the hex-pane footer, switch the little mode box to
   **Text** and search `trace-` — the debug notes on the Debug-channel
   packets highlight violet. Press **Next (F3)** / **Prev (Shift+F3)**:
   Studio jumps to the hit's frame, page, line and covering member. (Hex
   pattern mode instead parses the box as hex bytes — `DE AD BE EF`,
   whitespace ignored.)
7. **Switch Type to `DemoTelemetry`** (the Type dropdown in the toolbar).
   The last six frames now decode cleanly: each carries a tagged-union
   `Signal` (alternating `DemoSignalPing` / `DemoSignalReading`, with the
   VarUInt32 tag shown), a U8-counted satellite list, a Latin-1 `Station`
   string and a `DateTimeOffset` fix time. (Decoded as `DemoPacket` they
   look like garbage — that's the point of the exercise: framing is
   type-agnostic, decode depends on the selected type.)
8. **Show schema.** Pick a format (say **C#**), tick **Annotate**, press
   **Show schema**: the right pane fills with copy-paste-ready
   `[ScribeSerializable]` classes for the demo model — annotations, orders,
   `When`/`CountFrom`/`Format`/`Optional` and all. Unticking Annotate (or
   picking Rust/Dart/Kotlin) shows the plain structural export instead.
   See §7.
9. **Watch and chart a member.** Select `Scores[1]` (or `Temperature`) in
   the Decoded pane, then Tools → **Watch selected member** lists that
   value in every frame; Tools → **Chart selected member (numeric)** plots
   it. **Capture statistics** and **Timeline chart** summarise the whole
   capture.

When you're done experimenting, note the demo capture exists only in
memory — hex edits, notes and bookmarks on it still work for the session,
and File → Save session… can persist it (§9), but reopening Studio starts
blank until you load something again.

## 4. Loading your own data

### 4.1 Model assembly

**File → Open model assembly…** — pick the DLL that contains your
`[ScribeSerializable]` types (typically your app's Release build output).
Studio loads it in an isolated load context (the same mechanism as the CLI
tool) and lists the model types in the **Type** dropdown. Loading an
assembly can be repeated; the previous type selection is kept where
possible.

### 4.2 Capture file

**File → Open capture…** loads raw bytes and scans them with the current
framing options (Shape / Frame prefix / Endian — §6). The toolbar shows the
capture source after loading.

### 4.3 Packet captures (pcap/pcapng)

**File → Open pcap/pcapng…** extracts TCP/UDP payloads (Ethernet incl.
VLAN, raw IP, BSD loopback, Linux cooked; IPv4/IPv6) and concatenates them
in capture order for the normal framing scan. The status line reports how
many packets, payload packets and skipped packets (non-IP, fragmented…)
were seen. **File → Tail pcap/pcapng file…** does the same for a growing
file (e.g. `dumpcap`/`tshark` output) and stamps each frame with its source
packet (`pkt #n @HH:mm:ss.fffZ`) in the Frames list.

### 4.4 Live sources

The toolbar's **Live source** row covers streaming input; see §11.

**Network capture** is the fourth live source: choose **Network capture**,
refresh the interface list, pick an interface, optionally type a BPF filter
(e.g. `udp port 9000`), and press **Start live**. Decoded payloads appear as
they arrive (Ethernet/VLAN + IPv4/IPv6, TCP/UDP payloads are extracted). This
needs the system capture library — libpcap on Linux/macOS, Npcap on Windows —
and usually elevated privileges; when the library is missing or access is
denied, the status line reports it and the rest of Studio is unaffected.
### 4.5 Drag & drop and Recent files

Drop an assembly DLL, a capture, a pcap/pcapng or a session/share JSON file
anywhere on the window to open it (by extension). Everything you open lands
in **File → Recent files** (persisted between runs, capped at 10; File →
Clear recent files forgets them).

### 4.6 JSON Schema import

**File → Import JSON schema…** turns a JSON Schema document (e.g. one
produced by `ScribeSchema.ToJsonSchema` or the CLI's `schema json`) into
starting-point `[ScribeSerializable]` C# classes, shown highlighted in the
Decoded pane. Copy or retype them into your project — and review framing
details JSON Schema cannot express (length prefixes, formats, conditions).

## 5. The three panes in detail

### 5.1 Frames / tagged fields (left)

- One row per scanned unit: index, capture offset, declared length and
  truncation state. A **truncated final frame** (incomplete header or
  payload) is flagged — in live sources it simply completes as more bytes
  arrive.
- In **Tagged fields** shape (§6) the list shows fields instead: tag,
  offset, payload length, with truncated/out-of-order fields flagged.
- **Bookmarks & notes** (footer): select a frame, type in the note box and
  press **Add note** (empty text clears the note), or press **Bookmark** to
  toggle a ★. Bookmarks and notes persist in sessions and share payloads
  (§9).

### 5.2 Hex — selected payload (middle)

- Offset / hex / ASCII dump of the selected payload. Bytes belonging to the
  selected decoded member are highlighted **amber**; search hits are
  highlighted **violet**; both can be on screen at once.
- **Click a line** to select the member that starts at (or before) that
  offset — the Decoded pane follows.
- **Paging:** payloads over 16 KiB page through the pane (◀ Page / Page ▶ in
  the footer). Search navigation jumps to the hit's page automatically.
- **Search:** the footer box searches the *whole capture*, by hex pattern
  (`DE AD BE EF`, whitespace ignored) or literal text (UTF-8 bytes). Next /
  Prev (F3 / Shift+F3) cycle hits, moving frame, page, line and covering
  member together. The hit count appears in the status line.
- **Hex editing** (Tools → Edit selected payload bytes…): rewrites the
  selected payload as hex text in a strip above the panes. **Apply**
  splices the new bytes into the capture (length may change) and rescans —
  you watch the re-decode live. Edits are tracked: Tools → Show hex edits
  lists them; Tools → Revert hex edits restores the pre-edit capture.

### 5.3 Decoded members (right)

- The structured decode of the selected payload (`ScribeDebug.InspectEntries`):
  dotted paths (`Header.Magic`, `Samples[2]`), member offsets, encoding
  descriptions (`string (Utf8, prefix VarUInt32)`, …), value previews, and
  **absent** markers for members that are absent on the wire (When-off,
  missing optional tail, …) plus **truncated** markers when the payload
  ends early. Nested models and collections indent under their parent.
- Click a member to highlight its byte span in the Hex pane (§5.2).
- This pane is also where Tools actions report: schema previews (§7), wire
  baselines, watch/statistics/timeline/chart output, capture diffs, hex-edit
  list and JS dissector rows.

## 6. Framing options (toolbar)

How capture bytes are split into units depends on your sender:

- **Shape → Frames** (default): every message is written as a length prefix
  followed by its payload, exactly like `ScribeFraming.WriteMessageAsync`.
- **Shape → Tagged fields**: the capture is one tagged envelope message
  (see `ScribeTagged`); the left pane lists its fields and selecting a field
  shows its payload, decoded with the selected type as usual.
- **Frame prefix** (Frames shape only): width of each length prefix —
  **U32 / U16 / U8**.
- **Endian**: byte order of the U16/U32 prefix (ignored for U8). Must match
  the sender. When unsure, **Tools → Auto-detect framing** tries all six
  width/order combinations and selects the one yielding the most complete
  frames (ties: most bytes covered).

**Rescan (F5)** re-scans the current capture with the current options,
keeping the current selection where possible. Change framing freely and
rescan — nothing is modified.

Typical mismatch symptoms: one giant "truncated" frame (prefix read as a
huge length — wrong width or byte order), or thousands of tiny garbage
frames (prefix misread the other way). Auto-detect fixes both.

## 7. Schema preview and the Annotate toggle

The toolbar's schema-format selector + **Show schema** renders the selected
type in the right pane:

| Format | Plain output | Annotated (Annotate ☐ on) |
|---|---|---|
| JSON | JSON Schema (draft 2020-12), pretty-printed | — (stays plain) |
| C# | annotated `[ScribeField]` classes | annotated `[ScribeField]` classes |
| TypeScript | interfaces | `defineModel({...})` definitions |
| Python | dataclasses | `@scribe_model` + `scribe_field(...)` metadata |
| Go | structs with JSON tags | structs with `scribe:"..."` tags |
| Rust | serde structs | — (stays plain) |
| Dart | classes with fromJson/toJson | — (stays plain) |
| Kotlin | kotlinx data classes | — (stays plain) |

- **Annotate** is opt-in: when ticked, the preview (and copy/save below)
  switches to model code you can paste into a real project and compile —
  for C#, TypeScript, Python and Go, the four runtimes that read (or can
  carry) StreamScribe annotations. JSON/Rust/Dart/Kotlin have no
  StreamScribe runtime, so Annotate has no form for them; the status line
  says so when you try. The toggle is remembered between runs and stored in
  sessions.
- **Tools → Copy schema to clipboard** and **Tools → Save schema to file…**
  use the same selector + Annotate setting, saving as
  `schema.json` / `.cs` / `.ts` / `.py` / `.go` / `.rs` / `.dart` / `.kt`.
- Everything is syntax-highlighted in the pane (JSON pretty-printed).
- The same generators are available headlessly:
  `streamscribe schema <format>` (CLI) and
  `ScribeSchema.ToJsonSchema/ToCSharp/ToTypeScriptModel/…` (library).

## 8. Tools menu tour

- **Verify baseline… / Dump baseline to…** — check the selected type against
  a saved `ScribeBaseline.txt` (`ScribeDebug.VerifyBaseline`; drift is listed
  in the Decoded pane) or write the type's current wire baseline (member
  orders + union cases) to a file for source control. See also the CLI's
  `baseline` command.
- **Auto-detect framing** — §6.
- **Export decoded frames (JSON)… / (CSV)…** — every frame/field with all of
  its decoded members (paths, descriptions, previews, offsets) written to a
  file; CSV gives one row per member for spreadsheets and scripts.
- **Copy payload as C# array / Rust array / Python bytes** — the selected
  payload as a source literal (`new byte[] { 0x5C, … }`, `vec![0x5cu8, …]`,
  `b'\x5c…'`) on the clipboard.
- **Compare with capture… / Show capture diff / Clear capture comparison** —
  load a second capture; the diff lists differing bytes (offsets + A/B
  values), the length delta, frame counts, and the selected frame's payload
  diff.
- **Watch selected member** — select a member in the Decoded pane first;
  lists its value in every frame/field — spot drift, spikes and stuck
  counters at a glance.
- **Capture statistics** — frame-size min/max/avg, a size histogram, and the
  selected member's value counts across the capture.
- **Timeline chart** — payload-size bar per frame/field (sampled to ~200
  rows): bursts and gaps in the stream jump out.
- **Chart selected member (numeric)** — sparkline + axis plot of a numeric
  member's per-frame values; pairs with Watch for trend/spike hunting.
- **Edit selected payload bytes… / Show hex edits / Revert hex edits** — §5.2.
- **Send frame…** — opens the craft strip: hex bytes (prefilled with the
  selected payload) sent **verbatim** over TCP (`host:port` connect, 5 s
  timeout) or serial (selected port/baud). Bytes go out exactly as typed —
  add framing yourself if your peer expects it.
- **Run JS dissector…** — runs a JavaScript script (Jint) over the selected
  payload for rows the type system can't express. Globals: `bytes` (int
  array), `hex`, `length`. Report findings with
  `entry(path, offset, length, description, preview)` or
  `marker(path, description)`; rows land in the Decoded pane with the usual
  hex highlighting. Example — flag every frame whose first byte isn't the
  demo magic:

  ```js
  if (bytes[0] !== 0x53 || bytes[1] !== 0x5C) {
    marker("Magic", "unexpected sync bytes: " + hex.slice(0, 4));
  } else {
    entry("Magic", 0, 2, "uint16 (synchronization)", "0x5C53");
  }
  ```

- **Copy share payload to clipboard / Save share file…** — §9.
- **Toggle light/dark theme** — switches the Fluent theme; remembered.

**Show decoded diff** merges the A/B decoded trees by member path and lists
changed, added, and removed members (values and byte spans) — handy for
comparing two captures of the same message type field by field.
## 9. Sessions and sharing

- **File → Save session…** persists the current view — assembly path, type,
  capture source, framing options, selection, Annotate toggle, ★ bookmarks
  and per-frame notes — as a JSON file (the capture itself is referenced,
  not embedded, when it comes from a file).
- **File → Open session/share…** restores it.
- **Tools → Copy/Save share payload** additionally embeds the capture bytes
  (base64), so a teammate can open the *same view* via File → Open
  session/share… or **File → Open share file…**. Shares travel as a file or
  clipboard JSON payload — the standalone app has no hosted backend and
  nothing leaves your machine unless you send the payload yourself.

## 10. Settings

Preferences persist as JSON in the per-user application-data folder
(`%AppData%/StreamScribe.Studio/settings.json` on Windows; the equivalent
per-user app-data directory elsewhere): recent files, theme choice, window
bounds, pane splitter widths, and the Annotate toggle. Delete the file to
reset everything to defaults.

## 11. Live capture

The toolbar's **Live source** row streams bytes into the same scanner:

- **Tail capture file** — polls a growing capture file (opened with read
  sharing); appended bytes are scanned as they land, and truncation/rotation
  is handled cleanly.
- **TCP listener** — binds `0.0.0.0:<port>`; point your sender at it. Every
  accepted client's byte stream is appended.
- **Serial port** — port + baud selectors (the list refreshes when you
  switch to Serial port). On Linux your user needs serial-device permission
  (typically membership of the `dialout` group).

**Follow latest** keeps the newest frame/field selected as data arrives;
untick it to inspect a frame while streaming continues. Start/Stop toggles
the source. Truncated trailing frames complete live as the rest of their
bytes arrive; rescans are coalesced on the UI thread.

Live sources append *raw stream bytes* and scan them with the selected
framing options, exactly like a capture file — the sender side is your own
code writing framed bytes to the file, socket or serial device.

## 12. Keyboard shortcuts

| Key | Action |
|---|---|
| F5 | Rescan with the current framing options |
| F3 | Find next search hit (frame + hex line + member) |
| Shift+F3 | Find previous search hit |

## 13. Troubleshooting

- **No frames appear.** The framing options probably don't match the
  capture. Check Shape/prefix/endian (§6), or run Tools → Auto-detect
  framing. Also confirm a capture is actually loaded (toolbar Capture
  readout) — the demo must be loaded explicitly via File → Load demo
  capture.
- **One giant truncated frame, or thousands of tiny frames.** Length
  prefixes are being misread (wrong width or byte order). Auto-detect (§6)
  or set prefix/endian to match the sender.
- **Frames look right, decode looks like garbage.** The selected **Type**
  doesn't match the frames. Switch the Type dropdown (demo: the last six
  frames are `DemoTelemetry`, not `DemoPacket` — §3 step 7).
- **Members show as absent/truncated.** The payload really is shorter than
  the model — a truncated capture, an old-format capture read by a newer
  model (trailing `Optional` members simply stay absent), or a wrong Type.
  The hex pane shows exactly which bytes exist.
- **Serial port missing from the list.** The list refreshes when you switch
  the live source to Serial port; on Linux also check device permissions
  (usually the `dialout` group) and that the device is plugged in.
- **TCP listener unreachable.** The listener binds all interfaces on the
  given port; check firewalls on both ends, and that the sender writes
  framed bytes (§11).
- **Settings seem stuck.** Delete `settings.json` (§10) and restart.
- **On Linux/Wayland the app used to crash on exit** with a D-Bus teardown
  stack (`Tmds.DBus.Protocol`): fixed by the pinned 0.92.0 package — if you
  still see it, delete `obj`/`bin` under `tools/StreamScribe.Studio` and run
  without `--no-restore` so the pinned version is restored.

## Appendix: the demo models

`Models/DemoModel.cs` (built-in, source-generated — read it in the repo):

- **DemoHeader** — `Magic : ushort`, `Version : byte`. Nested into every
  `DemoPacket`.
- **DemoPacket** — 25 members covering: fixed-width ints incl. int64,
  UTF-8 string with VarUInt32 prefix, nested model, a 3-field bit group
  (2+3+3 bits), bool-gated `Trailer`, score list, VarUInt32-format
  `Sequence`, float/double, Guid, DateTime, big-endian ushort,
  FixedLength string (8) and byte[] (4), explicit `SampleCount` +
  `CountFrom` list, byte enum `Channel`, enum-gated `DebugNote`,
  U16-prefixed string list, blob byte[], `SyncWord` + 2 pad bytes, and two
  trailing `Optional` members. Frame 4 carries the 20 KB blob.
- **DemoSignal** (union) — tag 1 `DemoSignalPing { Ticks }`, tag 2
  `DemoSignalReading { Value, Text }`.
- **DemoTelemetry** — device id, union `Signal`, float battery,
  U8-prefixed satellite list, double altitude, DateTimeOffset fix, char
  grade, Latin-1 station string, bool-gated detail string, trailing
  optional note.
