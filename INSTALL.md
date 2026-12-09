# Installing Knit

One self-contained binary, no runtime to install. Take it from a release, or
build it from source (`dotnet publish`, see [CONTRIBUTING.md](CONTRIBUTING.md)).

| Platform | RID | Release asset |
|---|---|---|
| Windows x64 | `win-x64` | `knit-win-x64.zip` |
| Linux x64 | `linux-x64` | `knit-linux-x64.tar.gz` (glibc — see below) |
| Linux arm64 | `linux-arm64` | `knit-linux-arm64.tar.gz` (glibc — see below) |
| macOS Apple Silicon | `osx-arm64` | `knit-osx-arm64.tar.gz` |
| macOS Intel | `osx-x64` | `knit-osx-x64.tar.gz` |

Each archive holds `knit` (`knit.exe` on Windows), `LICENSE` and
`THIRD-PARTY-NOTICES.md`. `SHA256SUMS` beside them verifies a download:

```bash
sha256sum -c --ignore-missing SHA256SUMS    # Linux
shasum -a 256 knit-<rid>.tar.gz             # macOS: compare with its line in SHA256SUMS
```

```powershell
(Get-FileHash .\knit-win-x64.zip).Hash      # compare with its line in SHA256SUMS
```

## 1. Put the binary on your PATH

### Windows

```powershell
$dir = "$env:LOCALAPPDATA\Programs\Knit"
New-Item -ItemType Directory -Force $dir | Out-Null
Expand-Archive .\knit-win-x64.zip $dir -Force
[Environment]::SetEnvironmentVariable('Path', "$([Environment]::GetEnvironmentVariable('Path','User'));$dir", 'User')
```

Open a new shell afterwards — PATH changes don't reach running ones.

### macOS / Linux

```bash
mkdir -p ~/.local/bin                              # on PATH? add it if not
tar -xzf knit-<rid>.tar.gz -C ~/.local/bin knit    # <rid>: from the table above
xattr -d com.apple.quarantine ~/.local/bin/knit    # macOS only, see below
```

The archive keeps the executable bit. A bare binary copied or zipped from
Windows loses it — `chmod +x knit`.

#### Linux needs glibc

The Linux builds are linked against glibc, so musl-based distros — Alpine
above all — cannot run it. The missing ELF loader is reported as if the file
weren't there:

```
$ ./knit
/bin/sh: ./knit: not found          # or: exec ./knit: no such file or directory
```

The binary is fine; the loader it names isn't present. `gcompat` is not a
supported workaround. Use a glibc distro/image (`debian:stable-slim`, `ubuntu`,
`mcr.microsoft.com/dotnet/runtime-deps:10.0`), or build the musl binary
yourself: `dotnet publish src/Knit.Cli/Knit.Cli.csproj -c Release -r linux-musl-x64`
— a separate artifact, not a repack.

#### The macOS binary is unsigned

Knit has no Apple Developer ID signature and is not notarized (both need a paid
Apple account). macOS tags anything downloaded through a browser, Mail or AirDrop with a `com.apple.quarantine`
attribute; Gatekeeper then refuses to run an unsigned quarantined binary —
*"knit cannot be opened because the developer cannot be verified"*, or
`zsh: killed` on an Apple-Silicon build whose ad-hoc signature it rejects.

Three ways out, in order of preference:

```bash
xattr -d com.apple.quarantine ./knit   # drop the tag — only do this for a binary you built or trust
codesign -s - -f ./knit                # ad-hoc re-sign, if the copy across machines broke the signature
```

or once per binary: Finder → right-click → *Open* → *Open anyway* (also
reachable from System Settings → Privacy & Security after the first refusal).

A binary you copied over SSH/scp or built yourself is never quarantined — the
tag only comes from the download.

### Verify

`knit --version` prints the version. Keeping the binary next to a project
instead? Use a `.knit-bin` folder (gitignored), never `.knit`: that name marks
a knit repo.

## 2. Install the agent skills

The skill bundle ships inside the binary and documents the commands, workflows
and on-disk format for coding agents. Run it bare and it asks where to put it —
the folders of the agents it finds in the repo and home dir come pre-checked:

```
$ knit skill install
Install the Knit skills into which folders?
  [x] .claude/skills (Claude Code, OpenCode)
  [ ] .agents/skills (Codex, OpenCode)
Where?
> this repo — pins this version
  global — every repo
  custom path
```

Pick **global** for a normal install — agents see global skills in every repo.
Choose this repo only to pin a version for one repo, or a custom path for an
agent that reads skills from somewhere else.

Without the prompt, `--style` picks the folders (repeatable):

```bash
knit skill install --style agents --target global                  # Codex
knit skill install --style claude --style agents --target global   # Claude Code + Codex
```

If a global bundle already exists, a bare `skill install` doesn't re-ask the
location: it offers to use it as-is, update it to the running version, or pin a
copy in this repo.

Non-interactive (scripts, agents): `knit skill install --target global|project|<path>
[--style claude|agents] --non-interactive`. Without a `--target` it defaults to project scope — `global`
writes outside the repo, so it has to be asked for by name.

## 3. Update

Replace the binary, then refresh the skills — they version with the binary and
a stale bundle misleads agents silently:

```bash
knit skill update --check     # reports installed vs running, writes nothing
knit skill update             # refreshes every bundle it finds, one line each
```

A bare `skill update` covers repo and global, `.claude/skills` and
`.agents/skills`; `--global`, `--style` or `--target` narrow it. `update` always
overwrites, no prompt.

## 4. Uninstall

Delete the binary, remove its folder from PATH, and drop the `knit*` skill folders plus
`.knit-bundle.json` from `~/.claude/skills` / `~/.agents/skills`. Repo data lives in each repo's `.knit/` — deleting the tool
leaves it untouched.

## Next

Your first repo, the local / worktree / external setups, and the skills as the
manual: [FIRST-STEPS.md](FIRST-STEPS.md).
