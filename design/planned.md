# Planned

Committed work that hasn't started. Each entry keeps its decisions inline; they
move to [decisions.md](decisions.md) when the work lands, not before. Wishes
without a commitment live in [ideas/](ideas/README.md); milestones in
[roadmap.md](roadmap.md).

The two update entries build on the release pipeline
([decisions.md > Release](decisions.md#release)): it publishes the binaries, and
the update check adds the manifest they read to its release job.

---

## Full title in narrow panes

On a narrow screen a title is cut off in a details header or a tree row
(`truncate`), and nothing shows the rest.

- **Scope:** the details headers of items, KB docs, designs and projects, and
  the tree rows of their panes.
- **Header: wrap the actions before cutting the title.** Today the action
  buttons drop to a second line only once the title group would shrink below
  its `basis-56` floor, so the title is cut long before that. The title group
  takes its natural width as basis (`basis-auto`) instead: the buttons wrap as
  soon as title and buttons don't both fit on one line. Same rule in every
  details header that has actions.
- **Header title: at most two lines** (`line-clamp-2`), cut after that. A
  narrow column of one word per line can't happen: once the actions wrap the
  title has the full row, so a line holds as many words as the pane is wide,
  and the clamp caps the height. A pane too narrow even for that is the pane's
  minimum width to fix, not the header's.
- **A tooltip with the full title** on each, as a fallback for a title clamped
  in the header, and for tree rows (they stay one line, `truncate`).
- **A header that already has a tooltip:** keep it, put the full title in front
  of it on its own line. The item header's "Edit title" comes from
  `InlineValue`'s `title` (`nameFromContent`), via `EditableHeading`.
- **The tooltip must not be cut off itself**, or the narrow screen hides it as
  well: it wraps and fits in the viewport. Check whether a native `title` does
  this in all supported browsers; if not, use the SPA's own tooltip/popover.
- **Investigate first:** which header / row component each view uses, so one
  tooltip serves all.
- **Acceptance:** a title that fits the pane width is never cut in a details
  header — the actions go to a second line instead; a longer one takes at most
  two full-width lines. At a narrow width, in each of the four views, hovering
  a cut-off title in the details header and in a tree row shows the whole
  title, wrapped and fully visible; a header with an existing tooltip still
  shows that text below the title.

---

## Jump to top of a rendered doc

A long rendered doc (item, KB, design, project doc) has an outline for jumping
into it, but no quick way back to the top.

- **A "top of file" button just below the outline control**, in every view that
  shows the outline. Icon-only (lucide `ArrowUpToLine`), so it carries `title` +
  `aria-label`.
- **Scrolls the doc's own scroll container** to the top, not the window, and
  clears the `#section` hash so a reload doesn't jump back down.
- **Investigate first:** which component owns the outline in each view
  (`DocOutline` / `OutlinePanel`) and its scroll container, so one button serves
  all of them.
- **Acceptance:** in each doc view, scrolled down, the button lands on the first
  line; a vitest covers the click → scroll call.

---

## Jumped-to item outside the filter

Jumping to an item (`g r`, a ref link) while the tree / list is filtered can
open details for an item the left pane doesn't show — the selection has no
anchor, and nothing says why.

- **Scope:** the items tree and list. The KB, designs and projects trees have
  no filter to fall outside.
- **Filter and lens alike:** the lens isn't a filter (`hasAnyActiveFilter`
  skips it) but hides whole types, so a jump to a hidden type is the same case.
- **A pinned row at the bottom of the pane**, below a divider "Not in current
  view": the selected item, muted, outside the sort order. Its ancestors as a
  compact breadcrumb in the row (`Epic › Feature ›`), each segment clickable,
  not inserted into the tree — that would break the filter and sort it is
  shown against.
- **Sticky:** divider and row stay visible at the bottom of the pane however
  far a long tree / list is scrolled — they sit outside the scroll container.
- **Lifetime is derived, not timed:** the row exists exactly while the item is
  selected *and* fails the filter. One rule covers every exit — another item
  selected (click, jump, keys), a filter change that now matches it, leaving
  the page (selection drops). No hide timer, no extra state.
- **Filter change that matches it:** divider and pinned row go, and the item
  shows in place — selected, ancestors expanded, scrolled into view and
  flashed. No own "clear filter" button; the existing filter controls do it.
- **Matching item under a collapsed ancestor:** expand the ancestors, scroll
  to it, flash as usual.
- **Rejected:** a toast alone — gone before it helps and still leaves the
  selection unanchored; temporarily un-filtering the item into the tree — the
  list then lies about what the filter matches.
- **"Fails the filter" = not among the pane's rendered rows.** Filtering is
  server-side (`buildItemQuery` → `/api/tree` / `/api/items`), so there is no
  client predicate to share. Tree: `itemsById` (filtered tree + unparented
  section; in `context` mode a selected item kept as an ancestor counts as
  shown). List: its `idSet`.
- **Reuse, don't rebuild:** the tree already arms a reveal on selection change
  and keeps it pending until the row exists — a filter change that brings the
  item in already expands ancestors and scrolls; it only flashes for a jump
  (`jumpTo`), so make it flash too — only when the item was pinned, or a reveal
  pending since long ago flashes out of nowhere. The list's `pendingJump`
  behaves the same way. The breadcrumb reuses `ContextPanel`'s
  `Breadcrumb` over the item's `parentChain` — the filtered tree doesn't hold
  the ancestors.
- **Arrow keys:** the pinned row stays out of the nav rows. `arrowNavStep`
  already treats a selection outside the rows as "no cursor" — the first arrow
  enters at the top row, which selects it and so drops the pinned row. No
  change needed.
- **Acceptance:** with a filter excluding the item, a jump shows the pinned row
  with its breadcrumb, still visible with the pane scrolled to the top;
  a breadcrumb segment selects that ancestor; selecting another item removes
  the row; changing the filter to include the item removes it and shows the
  item in place, expanded and flashed; a jump to a matching item under a
  collapsed ancestor expands and flashes it; a lens hiding the item's type pins
  it the same way; a vitest covers the pinned-row condition.

---

## Quote refs: point an agent at selected text

Select text in a rendered doc (item, KB, design, project doc), copy a ref to
it, paste it into an agent chat ("discuss this"). The section link's
counterpart for a passage. Pasted into the jump box, it opens the doc and
highlights the passage.

Not a link format for stored text: a quote ref lives as long as the chat, so
it is never written into a doc, never checked by `knit verify`, and nothing
needs to keep it valid.

### Format

```text
kb:doc/auth#limits "⟦tokens expire after 1 h⟧"
kb:doc/auth#limits "retry after ⟦5⟧ seconds, then"
item:<id>#matrix "bob dev ⟦yes⟧" (column "Admin")
```

- **The section ref, unchanged, then the quote** — the same `<ref>#<anchor>`
  the heading button copies, so an agent reads the section with
  `knit ref show` and finds the passage in it.
- **`⟦…⟧` marks the selection, always present**; text around it is context.
  Never in real text, so no escaping, and it tells a quote ref apart from the
  cited form `` `item:<id>` "Title" ``.
- **No `>` separator:** an agent pasting the ref into a shell command would
  redirect into a file. Here a pasted quote only adds stray arguments, which
  the CLI rejects.
- **The quote is the rendered text** the user saw, whitespace collapsed to
  single spaces, on one line — inputs drop newlines on paste. Not raw
  markdown: the highlight matches rendered text, and the agent reads the
  section anyway.
- **Scope = the section's span** (heading plus subsections, as `knit ref
  show` prints it): the deepest h2/h3 whose span holds the whole selection.
  None (above the first heading, or across two h2s) → the ref without an
  anchor, scope the whole doc.
- **Long selection** (over ~120 characters): `⟦first words … last words⟧`;
  matched as the start, then the nearest end after it.
- **Rejected:** URL text fragments (`#:~:text=`) — browsers strip them from
  `location.hash`, the SPA would need a second URL form, and percent-encoding
  is unreadable in chat; `path:line` ranges — the SPA renders without source
  positions, lines drift during the discussion, and a list or table is one
  token, so the range is coarse.

### Uniqueness — never take the first match

- **At copy time** the SPA counts the selection in the scope. Unique → bare
  `⟦…⟧`. Not unique → add a word of context on either side until it is, up
  to ~10 words. Still ambiguous (identical table rows) → copy anyway; the
  jump reports it.
- **Column name:** a selection inside one table cell appends
  `(column "<header>")` — positional context pins the cell, the header tells
  the agent what the value means. Parse the column form first, so a `"` in
  the quote can't swallow it.
- **At jump time**, matches of context + selection in the scope:

  | Matches | Behaviour |
  |---|---|
  | 1 | Highlight exactly the `⟦…⟧` part |
  | 0 | Flash the section, toast "quoted text not found" |
  | > 1 | Highlight every match, toast "N matches — ambiguous" |

### Matching

- **Whitespace-insensitive**, plus the existing case / diacritics fold:
  quote and rendered text are compared with all whitespace removed. That is
  what makes tables (cells separated by tabs / newlines in the selection,
  separate text nodes in the DOM) and lists (bullets not in the selection)
  match without per-element handling.
- An explicit normalised-offset → text-node map turns a match back into a
  `Range`; `searchHighlight` paints with the CSS Highlight API and relies on a
  length-preserving fold, which whitespace removal breaks — extend it, don't
  build a second highlighter.
- Where the Highlight API can't paint (SVG / Mermaid text, older engines):
  the existing region flash.

### Surface

- **Copy:** a floating icon button at a non-empty selection inside a rendered
  doc body (read mode only; the editor has no rendered DOM), lucide icon with
  `title` + `aria-label`, toast on copy.
- **Jump box:** accepts the quote ref; the part before the quote takes the
  existing ref path unchanged.
- **Skill:** one sentence in the `knit` skill > Sections: what the form means
  and that `knit ref show <ref>#<anchor>` reads the passage's section. The CLI
  itself doesn't parse it.
- **Acceptance:** vitest over a shared case set: a unique phrase in prose; a
  repeated phrase gets context and resolves to the selected occurrence; a
  table cell resolves to the selected column and carries its header; a
  selection across list items and across table rows; text above the first
  heading; a long selection; quote not found → section flash + toast; two
  identical rows → all highlighted + toast.


---

## Update check (notify-only)

The *signal*: a manifest, a daily stderr notice, the SPA settings row.
Replacing the binary is [`knit update self`](#knit-update-self).

### Design

- **Non-goals:** downloading or swapping a binary, provenance detection,
  version selection, rollback — all `update self`. Everything the manifest
  carries beyond `version` / `notes_url` exists for `update self` and is
  written by the release job.
- add a config option (global and in repo config) to disable the update check
- **Static manifest fetched at runtime; only its URL is baked in.** A string
  constant has zero AOT / single-file cost — nothing native, nothing bundled.
- **Manifest shape** — both channels, per-RID assets for `update self`; this
  client reads `version` / `notes_url` and ignores the rest, so the shape can
  grow without breaking deployed binaries:

  ```json
  {
    "stable":     { "version": "1.4.0", "notes_url": "…",
                    "assets": { "win-x64":   {"url": "…", "sha256": "…"},
                                "linux-x64": {"…": {}}, "osx-arm64": {"…": {}} } },
    "prerelease": { "version": "1.5.0-rc.1", "assets": { "…": {} } }
  }
  ```

- **No server.** A fixed-tag release asset: the release job force-updates
  `latest.json` on a pinned `latest` tag every release, giving the stable URL
  `…/releases/download/latest/latest.json` with both channels in one file.
  Assumes a public release repo (anonymous GET).
  - **Open — conflicts with immutable releases:** a published release's assets
    can't be replaced, so `latest.json` can't be force-updated on a published
    `latest` release. Decide the host before building: e.g. a file served from
    the repo or Pages, or a per-release manifest under `/releases/latest/`
    (which only reaches the stable channel).
- **Channels:** a prerelease updates only the `prerelease` channel. A stable
  release updates `stable` and also overwrites an older `prerelease` entry, so
  RC users aren't stranded on an old RC.
- **Privacy:** the only network call is that anonymous GET — no telemetry, no
  identifiers. Documented in [SECURITY.md](../SECURITY.md) when it lands;
  honours `check: false` and offline.
- **`manifest_url` is user-level only** (a new `ConfigScope.UserOnly`), because
  `Inheritable` would let a cloned repo repoint the machine's update check at a
  URL its author chose — a phishing primitive (a version string and a link
  rendered into your terminal) delivered by a file you never read. The
  legitimate uses (fork, internal mirror, self-hosted) are all per-machine.
- The update cache is disposable and must not live in `UserPaths.ConfigDir`;
  config layering must never take `update.manifest_url` from the repo layer.

### Manifest, version compare, the one notice

- Bake only the **manifest URL** (MSBuild prop → compile-time constant).
- Semver compare; user-level cache (`%LOCALAPPDATA%` / `$XDG_CACHE_HOME` /
  `~/Library/Caches`, not `.knit/.cache/`) storing `{last_check, latest_seen}`;
  daily throttled background fetch, never blocking, offline-silent.
- **Config:** `update` object `{check:true, prerelease:false}`, both
  `Inheritable`, plus `update.manifest_url` on `ConfigScope.UserOnly` — read
  only from `UserPaths.ConfigDir` / `KNIT_CONFIG_HOME`, never from a repo's
  committed `config.json`. Write-time validation: absolute, https only, no
  credentials. Lands with its `ConfigKeys` entry and `ConfigKeyTableTests`
  coverage like any other key.
- **One notice renderer, one daily throttle, two causes** — the same stderr
  channel; splitting them would build the mechanism twice:
  1. *A newer knit exists* — from the manifest. `knit 1.5.0 available (you
     have 1.4.0) — <notes_url>`, naming the host when `manifest_url` is not the
     baked-in default.
  2. *This repo was last opened by a different knit* — see below.
  Two causes in one run collapse into **one block**, never two lines from two
  subsystems.
- `knit update check` forces a check now and prints the result.

**Cause 2 — `last_written_by`.** The manifest answers "is there a newer knit?";
it doesn't answer "did this repo just get opened by a newer/older binary than
last time?" — the question behind the real chores: refresh the skill bundle
after an upgrade, and announce a config default the previous binary didn't
have.

- Written **once per version change**, not per mutation: knit compares the
  stored value to its own version and only writes when they differ, so a
  stable install never touches the file.
- **Not `format_version`.** That is the on-disk contract and stays `1` across
  the M-series; this is the *binary* version, noisy by design. The two must not
  share a key.
- **Lives in `config.local.json`**: per-machine, gitignored — the same shape as
  the fact it records. In the committed `config.json` it would be churn in
  everyone's diff whenever one person upgrades; the user-level cache would lose
  the signal whenever it's cleared.
- **Downgrade is a real case too** — a repo opened by an *older* binary than
  last time gets the same one-liner; it is how a stale copy on PATH gets
  noticed. (The hard refusal stays `format_version`'s job.) Re-shown once on
  the next day, as a reminder.

**Acceptance:**

- semver compare, including prerelease gated behind `prerelease:true`; silent
  when current ≥ latest.
- throttle honoured across processes (two runs in the same day fetch once).
- `update.check:false` short-circuits **before** any URL is read.
- the notice never touches stdout — asserted under `--json`.
- offline → silent, no non-zero exit, no added latency.
- unknown / extra manifest fields are ignored.
- `manifest_url` set in a repo's `config.json` is not honoured and is refused
  by `knit config set` in-repo; a non-https or credential-bearing URL is
  refused at write time.
- first run after a version change emits the notice once, the second run is
  silent, and the stored value isn't rewritten when the version is unchanged.

### `knit bundle install`

Check against today's `knit skill install` / `skill update` before starting —
they shipped after this was planned and may already cover part of it.

- One idempotent verb for everything the binary carries into a repo: the
  skills and the default templates. Installs on day one and re-installs after
  an upgrade — which is why it is **not** under `knit update *`, a namespace
  that stays about the binary. (`knit refresh` is reserved for the M2 hub
  cache rebuild.)
- Interactive by default, one prompt per asset group, showing drift (which
  skills differ from the embedded copies, which templates were edited locally).
  Nothing is clobbered silently — an edited template is a conflict the prompt
  names.
- `--skills` / `--templates` scope it (neither = both); `--yes` for agents and
  CI; `--dry-run` reports drift and exits.
- `knit skill install` folds into it as `knit bundle install --skills` — no
  shim. `knit init` calls the same path for the first write.
- **Acceptance:** a fresh repo and an upgraded repo take the same command;
  `--dry-run` names every drifted file and writes nothing; `--yes` never
  prompts; a locally edited template is reported as a conflict, not
  overwritten.

### SPA surface + README

- **SPA:** a dot on the **settings gear** plus a persistent row in the settings
  view carrying the version, the release-notes link, and this platform's
  update instructions. Dismissing hides **only the dot** — the settings row
  stays, so the check is never unreachable from the UI; the dismissal clears on
  the next *version*, not the next day. No execute button yet; that is the
  hook `update self` fills.
- **README:** per-OS update instructions and the post-update bundle refresh.
- **Acceptance:** the `knit-cli` skill documents `knit update check`,
  `knit bundle install`, and the `update.*` keys including `manifest_url`'s
  scope; the settings row is reachable after dismissal.



---

## `knit update self`

The *action*: replacing the running binary. The committed follow-up to the
update check, not a maybe. The manifest already carries what it needs
(per-RID asset URL + sha256 per channel), so the contract doesn't change.

### Install provenance + refusal

- The universal rule across `gh` / `rustup` / `deno` / `bun`: **a binary owned
  by a package manager must never be overwritten in place.** Detect the install
  method (brew, winget, scoop, apt/dnf, a user-dir download) and, when one owns
  the file, **refuse and name the right command**.
- Detection is path- plus probe-based (where the binary sits, whether the
  manager reports it). Unknown provenance is treated as a plain download —
  self-updatable — but refusal-biased: when detection is ambiguous and the
  target is outside a user-writable directory, refuse.
- **Acceptance:** a managed install prints the manager's own update command and
  exits non-zero without touching the file; a user-dir install proceeds.

### Download, verify, swap

- Resolve the RID's asset from the manifest, download over https, **verify the
  sha256** before anything is replaced; a mismatch aborts with the file
  untouched.
- **Per-OS swap.** On Windows a running exe can't be overwritten: rename-self →
  write the new binary at the original path → delete the renamed old copy on
  the next run. On Unix, write beside and `rename(2)` over, preserving the
  mode. Elevation is never attempted — if the target isn't writable, refuse and
  say so.
- Expect a freshly downloaded unsigned binary to meet SmartScreen / Gatekeeper
  / AV; document it rather than work around it.
- `--version <v>` selects a specific release, so **downgrade / rollback** falls
  out for free — the update check already treats an older binary as a
  legitimate, notice-worthy state.
- `--dry-run` resolves and verifies without swapping.
- **Acceptance:** a corrupted download never replaces the binary; a successful
  swap leaves a working `knit version` reporting the new version on the next
  invocation, on all three RIDs; the Windows leftover is cleaned on that next
  run; `--version` reaches an older release.

### Bundle refresh + SPA button

- **A successful swap runs `knit bundle install`** for the current repo, so the
  binary and the repo's copies of the skills + templates never diverge
  silently. Interactive by default; `--yes` carries through; skipped outside a
  knit repo.
- **Global skill bundles refresh too** — every bundle a bare `skill update`
  finds, inside a knit repo or not, each named. A machine running two agents
  off global bundles is the common case and would otherwise drift.
- **SPA:** the settings row grows an execute button, shown **only** when the
  host binary reports itself self-updatable (provenance above). A managed
  install shows the manager's command as text instead.
- **Acceptance:** the post-swap prompt appears once and honours `--yes`; an
  outdated global bundle is refreshed and named after the swap, also outside a
  knit repo; the SPA button is absent for a managed install and drives the
  swap for a self-updatable one, reporting progress and the final version.

### Open decisions

- **Code signing** (Authenticode / notarization) — removes the AV and
  Gatekeeper friction; costs money and release-job complexity. Decide before
  the first self-update ships: an unsigned auto-replacing binary is a worse
  experience than a manual download.
- **Whether to keep the replaced binary** for one release as a local rollback,
  or rely on `--version` re-downloading. Leaning on `--version` — a spare copy
  on disk is state to explain.

---

## "Edited" time from git, not the file

**Condition:** only if we decide to shell out to git — Knit has no git
shell-out today, and this would be the first.

The "edited" time is the file's mtime: the landing "recent" rows (items, KB,
designs), the detail footers, and `modified` in the CLI `--json`. git keeps no
mtimes, so a clone, pull, checkout, rebase or stash pop stamps every touched
file "now" — after a pull, a teammate's week-old edit reads "edited just now"
and floods the recent rows.

- **Clean tracked file → its last commit date; modified or untracked → mtime.**
  Your own unsaved work stays current, pulled work keeps its real time.
- **One `git log --name-only` pass** builds the path → date map, cached until
  HEAD moves (the file watcher already sees HEAD); never one `git log` per file.
- **Fallback to mtime** when git is missing, the repo isn't a git checkout, or
  the clone is shallow and the file's history is cut off.
- **Rejected:** an `updated:` frontmatter field written by every mutator (a
  merge conflict on every concurrent edit; hand edits and `git revert` skip
  it); relabelling mtime as "changed on this disk" (honest, but the recent
  rows stay flooded).
- **Acceptance:** after a fresh clone the recent rows order by commit date; a
  locally edited file shows its mtime; with git off PATH everything still
  renders from mtime.


---

## Mermaid 12

Move the SPA from mermaid 11 to 12 and accept `elkjs` (EPL-2.0). Overturns
[decisions.md > Stay on mermaid 11](decisions.md#stay-on-mermaid-11-12-is-parked)
when it lands.

- **Why:** 11 is a dead line — its last release is 11.17.2 (25.08.2026), the
  upstream backport tag covers 10, not 11. Fixes now land in 12 only (e.g.
  katex's prototype-pollution advisory needs katex 0.18, which only 12.3
  accepts). EPL-2.0 is weak, file-level copyleft like MPL-2.0: manageable for
  an unmodified dependency.
- **Rejected:** staying on 11 until a high advisory forces the move — the jump
  only grows, and it would happen under time pressure.

Steps:

1. **Investigate first:** the 12.x breaking changes against Knit's mermaid use
   (init config, `securityLevel: 'strict'`, render API, theming); whether
   `elkjs` is imported statically or lazily (a separate Vite chunk that never
   loads while the ELK layout is off).
2. **License:** allow EPL-2.0 for `elkjs` only — a per-package exception in
   `tools/gen-notices.mjs`, not a new entry in `PERMISSIVE`, so the next EPL
   dependency still asks. Its notices entry says where the source is
   (EPL-2.0 §3.2). CLAUDE.md's licensing rule names the exception.
3. **Bump:** `npm install mermaid@12` in `src/Knit.Web`; `dotnet test`; render
   every diagram type the SPA tests cover, plus a manual look in `knit web`.
4. **Size:** AOT binary before / after against the publish size budget
   (warning 35 MB).
5. **Docs:** SECURITY.md if the Mermaid mode claim changes; a `CHANGELOG.md`
   entry only if diagrams render differently for a user.

- **Acceptance:** mermaid 12 in the lock file; `--check-licenses` passes with
  `elkjs` as the only EPL-2.0 package; the katex advisory is gone from
  `npm audit`; the binary stays under the size warning; decisions.md's
  mermaid entry replaced and the license exception added beside the
  `OVERRIDES` entry.

---

## CLI test-suite speed

The CLI suite runs sequentially (`CliCollection`): about 3–4 min wall on
Windows, of which ~915 tests at 0.1–0.2 s each make about 140 s. The slowest
single tests (lock waits, the item-cache stress writer, locked verify) are
already cut.

- **Measure before changing anything:** split the per-test cost into `knit
  init` / `TempKnitRoot` setup, the in-process CLI calls, and AV scanning of the
  temp folders (Windows Defender). Run-to-run noise from machine load is large
  (3:56 vs 7:16 on the same commit), so compare several runs.
- **Then pick the cheapest lever** the numbers point to — e.g. a shared
  pre-initialised template copied per test, or fewer CLI calls per test.
- **Parallelisation last:** process-global state (cwd, env, `Console`,
  `AnsiConsole`) blocks it; routing that through `AsyncLocal` is the cheap
  route, if it is needed at all.
- **Acceptance:** a per-phase timing breakdown recorded here; the chosen change
  shortens the CLI suite measurably across several runs, on every RID in CI.
