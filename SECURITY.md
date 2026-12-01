# Security

Knit is a local tool: a CLI plus a cheap browser UI for **your own machine**.
It is not built to be exposed to a network, let alone the internet.

Knit is MIT-licensed and provided "as is", without warranty (see [LICENSE](LICENSE)).
There is no guaranteed support or fix timeline.

## How it works

- **CLI:** runs as you and reads/writes the repo with your file-system rights.
  It makes no network calls.
- **`knit web`:** a local server for the browser UI. Its API has **no
  authentication** and includes every write the CLI has.
  - Binds `127.0.0.1` by default: only your own machine can reach it.
  - Answers only requests addressed to `localhost`, a loopback IP or a name you
    pass with `--allowed-host`, and refuses writes coming from other websites'
    pages. Scripts calling the API send `Content-Type: application/json` on
    every write (see the README).
  - `--host <ip>` widens the bind for a container or dev box. Then **anyone who
    can reach the port can edit the repo**. Knit warns when you do this. A
    website you visit still can't reach it: Knit answers IP addresses, and host
    names only when you pass them with `--allowed-host`. Allow only names whose
    DNS you control.
- **Repo content is treated as untrusted:** rendered markdown is sanitized,
  Mermaid diagrams render in strict mode, a Content-Security-Policy limits what
  injected content can do, and file endpoints can't reach outside the Knit root
  and its declared mounts, or into `.git/`.
- **External images load:** a doc that links an `https:` image makes your
  browser fetch it when you view the doc, so that host sees your IP and when
  you read it — the same as viewing a web page.
- **PDFs open in your browser's own viewer**; that viewer, not Knit, contains
  scripts or forms in a PDF.

## Running Knit in a repo you don't trust

Cloning a repo and running `knit` or `knit web` in it is meant to be safe. What
the repo commits can't make Knit:

- **run a program:** programs Knit starts come from your `PATH`, never from
  the repo's folder.
- **follow a symlink or junction under `.knit/`:** Knit doesn't go through one;
  `knit verify` names each.
- **mount your home, an absolute path or a folder above the repo:** only your
  own config can.
- **touch a network share:** a share path in the repo is never opened, so
  Windows never signs in to that host as you. A mount on a share works only
  from your own config, not the committed one.
- **drive your terminal:** control characters in repo text are shown, never
  sent as escape sequences.
- **apply a `config.local.json` it carries:** the per-machine overlay applies
  only when Knit wrote it on this machine (or you reviewed it with
  `knit trust`). One that came with the repo or a download refuses every
  command and lists what it would set.

Knit doesn't make the repo's content trustworthy, though: read skills, prose
and commands from it with the same care as any code you check out.

## What Knit doesn't do

- No users, logins, roles or encryption.
- No hardening for multi-user, shared or internet-facing use. Don't run
  `knit web` that way.
- No sandboxing of AI agents. Skills that `knit skill install` writes are plain
  instructions; review them like any change you commit.

## In scope

Ways to break the guarantees above without the user opting out of them:

- another website reading or changing a repo through `knit web`, also one
  started with `--host`
- script injection (XSS) through repo content shown in the web UI
- reading or writing files outside the Knit root
- repo content making Knit run a program, open a network path or drive the
  terminal
- secrets leaking into output (e.g. a remote URL with a token)

## Out of scope

Things that follow from the design and are documented:

- anyone who can reach the port of a `knit web` started with `--host` (that's
  the documented trade-off)
- DNS rebinding through a name you allowed with `--allowed-host`
- a bug in the browser's PDF viewer
- a host learning that you viewed a doc through an external image it links
- attacks that already need code running as your user on your machine
- vulnerabilities in dependencies that Knit's usage doesn't trigger (report
  those upstream)
