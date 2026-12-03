# Items

## `reorder` may rewrite its siblings' ranks

A sibling group can hold ranks with no room left where you are asking.
`reorder` respaces the group itself and reports `respaced N sibling rank(s)`,
so nothing needs running first — but expect those siblings in the diff
alongside the item you moved.

## `reorder --by state` writes the state order into rank

`knit reorder --by state --under <id> [--shallow]` or `--all` — a scope is
required. Minimal: only items out of state order get a new rank. A snapshot;
the next state change drifts again. `--dry-run` reports the count first.

## `knit reopen` reverts to todo

`knit reopen <id>` sets `state=todo` from any other state
(`in-progress`, `review`, `done`, `dismissed`). Assignee, blocked flag,
parent, and link rows are untouched — it's a pure state revert.
Idempotent on items already in `todo`.

## Parent is a link, not a field

The parent lives in the body `## Links` table; the `parent:` frontmatter
is a copy of it — don't edit it by hand. Set it with
`knit link <id> --parent <pid>`, clear it with `knit unlink <id> parent`;
`retype --parent` re-parents while changing type.

## `design=` must name an existing design

Active or archived (as `slate=` must name a registered slate — see Slates);
`design=` clears it.

## Title and the leading body H1 stay in sync

The leading `# H1` of an item's body is not independent content — it
*is* the title, mirrored. Both write paths keep them equal:

- `knit add <type> "<title>"` seeds the body with `# <title>`.
- `knit set <id> title="<new>"` rewrites the frontmatter title **and**
  the leading `# H1` in one write — replacing it if present, inserting
  it right after the frontmatter if absent. Only the single leading H1
  line is touched; a non-leading heading or prose is never altered.

A leading H1 that drifts from the title (a hand edit) surfaces in
`knit verify` — repair toward the body H1.

## Changing an item's type — use `retype`, not `set type=…`

`knit set` does not check the hierarchy; `knit retype` does, on both
edges, and refuses to orphan existing children.

```bash
knit retype <id> --to feature                  # change type, keep parent
knit retype <id> --to feature --parent <epic>  # change type AND re-parent
knit retype <id> --to task --parent ''         # re-parent to root (detach)
knit retype <id> --to feature --yes --json     # non-interactive (for agents)
```

`--yes` is required for non-TTY / `--json` runs.
