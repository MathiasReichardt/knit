# First steps with Knit

Once the binary is on your PATH ([INSTALL.md](INSTALL.md)): the first repo, where
a checkout keeps its tracker, and where to learn the rest.

## 1. First repo

```bash
knit config set --global handle <you>         # once per machine — every repo inherits it
knit config set --global display "<Your Name>"
cd <your-repo>
knit init            # interactive: agents-file pointer, skills (identity inherited)
knit web             # local UI on loopback
```

Joining a repo that already uses Knit: skip `init`, just set your identity
as above. If `knit config list` shows `handle` coming from `config.json`,
the repo committed someone's identity — `knit verify` flags it; remove it
with `knit config unset --repo handle` and commit.

`knit init` checks the skill bundle: it offers to install globally or into the
repo when there is none, and says nothing when one is installed and current — so
[installing the skills](INSTALL.md#2-install-the-agent-skills) is optional if you start from `init`. A bundle older than the
binary is flagged with the `knit skill update` line to run. `init` also offers to
add a `## Knit` section to `CLAUDE.md` / `AGENTS.md` so agents discover the
tracker, and refreshes one that is outdated.

Non-interactively, `init` writes no skills and no pointer unless told: `--skills
global|project|skip` and `--agents-file project|skip` (default `skip`). Passed in
a terminal, they answer the prompt.

To let Claude Code run `knit` without a permission prompt per call, see the
README's "Allow `knit` without prompting".

## 2. Knit setups

Where a checkout keeps its knit state:

| Setup | Tracker lives in | Use when |
|---|---|---|
| **Local** | the repo's own `.knit/` | the default — one repo, one tracker |
| **Worktree** | the main checkout's `.knit/` | you work in git worktrees and every branch should see the same items |
| **External** | a separate knit repo | several project repos share one central tracker |

Worktree and external are redirects: `knit root` writes `knit_root` into
`.knit/config.local.json` — per machine, never committed — and every command
then works against the target's `.knit/`, settings included. `knit root` alone
shows the effective root and where it came from.

Only that mapping is per machine — `.knit/` itself is committed as usual, in
the repo that holds it:

| Setup | Items are committed in | The checkout's own `.knit/` |
|---|---|---|
| Worktree | the main checkout, on its branch — not the worktree's branch | the branch's copy of main's; left alone |
| External | the tracker repo | committed in the project repo: `config.json` with the requirement + hint, no items |

Keep that own `.knit/` on every branch — branch from main or merge it in, just
don't work in it. It is what tells a checkout of that branch which setup
applies: under external it carries the requirement, so any clone is asked for
the tracker path; under worktree, `knit root --worktree` refuses a checkout
without one.

### Local

```bash
cd <your-repo>
knit init
```

That is [1. First repo](#1-first-repo); commit `.knit/` with the code.

### Worktree

Once per new worktree:

```bash
git worktree add ../<repo>-feat-x feat-x
cd ../<repo>-feat-x
knit root --worktree      # point at the main checkout's .knit/
```

Until it is set, every command in the worktree prints a note. `knit root
--local` keeps the worktree on its own `.knit/` instead, on purpose. A branch
without `.knit/` should merge main first — a `knit init` there would conflict
with main's `config.json`.

**Bare repo** (every branch a worktree, no main checkout): `--worktree`
refuses and names the default branch's worktree. Point every other worktree at
it — `knit root ../main` — and keep that folder on its branch: the redirect
is a path.

Don't edit a redirected worktree's own `.knit/` files by hand: nothing reads
them, yet the edit is committed with the branch.

### External

The project repo commits only the requirement and a hint where to get the
tracker; the path to it stays per machine.

```bash
# once: create the tracker repo (if not existing)
git init tracker && cd tracker && knit init

# once: the project repo — commit the .knit/ it writes so it knows about the tracker
cd <project-repo>
knit init --external ../tracker --hint "clone <tracker-url> next to this repo"

# every other clone of the project repo
knit config setup                          # asks for the path
knit config setup --knit-root ../tracker   # non-interactive
```

Until a clone has run `config setup`, every command except `root`, `config`,
`mount` and `init` refuses and names the fix. A contributor without access to
the tracker runs `knit root --local` instead.

A project repo that already has its own `.knit/`: `knit root ../tracker`, plus
`knit config set requires.knit_root "<hint>"` so other clones are asked too.
Its existing items are hidden, not moved — move or re-create what belongs in
the tracker.

A redirect that can't be resolved — usually a share that isn't connected —
refuses every command; reconnect before reaching for `knit root --off`.

More in the README's [Shared and worktree roots](README.md#shared-and-worktree-roots).

## 3. The skills are the manual

Once installed, the six `knit*` skills are the living documentation — they ship
inside the binary, so they always match the version you are running. Rather than
reading docs, ask your agent (the skill that answers in brackets):

- *"What is Knit, and which skill covers what?"* → `knit`
- *"How should I do issue management the Knit way?"* → item types, the
  project ⊃ milestone ⊃ slate ⊃ item planning layers, what belongs in an item
  versus the KB
- *"Set up a roadmap for this project"* → `knit-projects`
- *"Work the next item"* → `knit-work`
- *"Capture this decision"* → `knit-kb`
- *"Design this feature and scaffold the plan"* → `knit-design`
- *"Which flag does X need?"* → `knit-cli`, plus `knit <cmd> --help`

Keep them current ([`knit skill update`](INSTALL.md#3-update)) after every binary upgrade —
a stale bundle misleads an agent silently.
