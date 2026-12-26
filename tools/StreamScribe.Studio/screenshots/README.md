# Studio screenshots

Drop the Studio captures provided by the maintainer into this folder.
`fix153` (3.3.0) is feature-complete and packaged; the captures land here
**after the 3.3.0 test pass**, and then get embedded in:

- [`../../../README.md`](../../../README.md) — `## StreamScribe.Studio`
  section (root README, line ~730), right after the intro paragraph; and
- [`../README.md`](../README.md) — directly under the title/intro
  (one hero shot is enough there).

Both READMEs carry an invisible HTML comment marking the exact insertion
point (`<!-- Studio screenshots: ... -->`). Replace that comment with real
Markdown image embeds; do not leave the comment in a published README once
the images are in.

## Naming

Use short, descriptive lowercase names, numbered in display order:

- `01-demo-main.png` — full window with the demo capture loaded
- `02-decoded-hex-sync.png` — a member selected, its bytes highlighted in hex
- `03-schema-annotate.png` — schema preview (ideally annotated/highlighted)
- `04-live-capture.png` — a live source running (file tail / TCP / network)
- `05-tools-diff.png` — capture diff, statistics, or decoded diff, if captured

Remove any of these that were not actually captured; keep the numbering
contiguous in the order they appear in the README.

## Suggested shot list

1. **Main window, demo loaded** (`File → Load demo capture`) — the hero shot.
2. **Decoded members + hex sync** — select a member so its byte span is
   highlighted in the hex pane.
3. **Schema preview** — JSON or an annotated model (Annotate on) with syntax
   highlighting visible.
4. **Live capture** — file-tail/TCP/network source running with frames
   arriving (only if it works on the capture machine; libpcap/Npcap needed
   for network capture).
5. **Tools** — capture diff, statistics, or the decoded-tree diff.

Avoid including token/password fields, private file paths beyond the
project itself, or unrelated desktop content. Crop to the Studio window.

## Size

GitHub renders these fine at natural size, but keep the repo light:

- width 1280–1600 px is plenty for a README (downscale larger captures),
- aim for roughly ≤ 500 KB per PNG (re-save/compress if a capture is much
  larger; JPEG/WebP is acceptable if PNG stays huge).

## Embed format (root README)

```markdown
![StreamScribe.Studio with the demo capture loaded: frames list, decoded members and synchronized hex view](tools/StreamScribe.Studio/screenshots/01-demo-main.png)
```

In `../README.md` the same file is `screenshots/01-demo-main.png`.
Add a one-line caption under each image describing what it shows.
