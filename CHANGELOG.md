# Changelog

Notable changes to Knit, per [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Knit follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html); until
1.0, a minor release may change behaviour. Prereleases have no section of their
own — their changes stay under [Unreleased] until the stable release.

## [Unreleased]

## [0.13.0] - 2026-12-11

### Added

- `knit web`: a "Top of the doc" button above the outline rail of an item, KB entry, design, milestone or project doc
  scrolls back to its first line, in the markdown editor too; Ctrl+Home (Cmd+Home or Cmd+↑ on a Mac) does the same.
- `knit web`: jumping to an item the items filter or lens hides now pins it at the bottom of the tree / list under
  "Not in current view", with its parents as clickable links; once the filter matches it, it shows in place.
- `knit web`: selecting text in a rendered item, KB entry, design or project doc shows a button that copies a quote
  ref — the section ref plus the passage, e.g. `doc:auth#limits "⟦tokens expire after 1 h⟧"` — to point an agent at it.
  Pasted into the jump box (`g r`), a quote ref opens the doc and highlights the passage.

### Changed

- `knit web`: the outline opens with Ctrl+O (Cmd+O on a Mac), in the rendered doc and the markdown editor alike;
  `o`, Ctrl+Shift+O and Alt+O no longer open it.
- `knit web`: in a narrow pane a details-header title is no longer cut off to make room for the actions — they move
  to a second line, and the title wraps onto up to two lines. Hovering a title in a header or a tree row shows it in full.

### Security

- The binaries are built on .NET 10.0.16 (was 10.0.15), which carries the December 2026 .NET security update.

## [0.12.0] - 2026-12-09

### Added

- First release: prebuilt binaries for Windows, Linux and macOS, with
  `SHA256SUMS` to verify a download — see [INSTALL.md](INSTALL.md).

[Unreleased]: https://github.com/MathiasReichardt/knit/compare/v0.13.0...HEAD
[0.13.0]: https://github.com/MathiasReichardt/knit/compare/v0.12.0...v0.13.0
[0.12.0]: https://github.com/MathiasReichardt/knit/releases/tag/v0.12.0
