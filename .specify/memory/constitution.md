# Dyson Sphere Program Constitution (draft, not ratified)

Drafted from the Satisfactory project's constitution. The process and safety principles
carry over unchanged. The stack, and everything chosen because of it, is open in
`decisions.md` (The repo and the stack). Ratify with `/speckit-constitution` once those
questions are answered, after the user confirms the text in conversation.

## Core Principles

### I. Specs Stay in Spec Spaces

`specs/`, `.specify/` and `.claude/` are AI-assist scaffolding. Shipped code (`src/`,
`tests/`, scripts, `README.md`, `docs/`) MUST stand on its own: it never references specs,
requirement numbers or principle numbers, and states each rule directly instead.

Rationale: a reader of the code may not have the workflow that produced it.

### II. Convention Over Configuration

The tooling (Spec Kit, the speckit engine, the check gate, and the stack once chosen) is set
up once and then used as it stands. Features MUST NOT re-decide it per feature. A change to
the tooling is its own unit of work.

### III. One Check Gate

Code uses strict type checking. Dependencies and the toolchain version are pinned. A single
check gate (format + lint + typecheck + test) MUST pass on every commit, not only at the end
of a feature.

Rationale: one gate keeps every step known-good. The language is open (decisions.md).

### IV. Careful, Non-Destructive Edits to Game Data

Tooling MAY change saves, blueprints, mod-manager configuration and game-install files when
a feature calls for it. Every such change MUST be non-destructive:

- The prior state stays recoverable: either the change goes to a new file beside the
  original, or a timestamped backup is written before the original is replaced.
- Writes are atomic (write to a temporary file, then rename), so an interrupted write never
  leaves a half-written file.
- Nothing the user made (a save, a blueprint, a blueprint folder) is deleted without an
  explicit request for that deletion.
- Every write reports what it changed and where the backup is.

Rationale: game data is changed on purpose, often, by the game itself and by this tooling.
What must never happen is a change that cannot be undone.

### V. No Guessed Paths

Game install, save, blueprint and mod-manager locations come from configuration. A missing
location, or one that does not exist, MUST stop the program at startup with an error naming
the setting. Code never falls back to a default location.

Rationale: these paths differ per machine, and a guessed one reads as "no saves found"
rather than as the configuration mistake it is.

### VI. Tested Against Real Game Data

Parsing, planning and building logic is tested against real game data: small saves and
blueprints checked into the repo as fixtures, and the game's own data. A separate real-data
suite runs against the machine's actual saves and blueprints; it reads their locations from
configuration and fails loudly when they are not configured. The check gate runs on the
checked-in fixtures; feature verification also runs the real-data suite.

Rationale: made-up data passes tests that real saves fail.

## Technology & Environment

- Open (decisions.md): the language and runtime, how saves and blueprints are read and
  written, where game data and world data come from, how the AI builds, and where a mod
  project lives.
- Claude works through an MCP server.
- The primary machine is Windows. Code handles Windows paths and does not assume a POSIX
  layout.

## Development Workflow

- Each feature is a spec under `specs/`, on its own branch, carried through the speckit
  engine lifecycle: specify, clarify, plan, tasks, analyze, implement, converge, verify,
  close.
- The check gate is green at every commit on a feature branch.
- The user reviews each feature and approves it before it merges to `main`.
- Standing product choices are recorded in `decisions.md`, with what was passed over.

## Governance

This constitution governs all specs, plans and code in the repo. Every plan's Constitution
Check confirms compliance with each principle above, and any exception is written into the
plan with its reason.

Amendments are made with `/speckit-constitution`, only after the user confirms the change in
conversation. Versioning follows semantic versioning: MAJOR for removing or redefining a
principle, MINOR for adding a principle or section or materially expanding one, PATCH for
wording.

**Version**: 0.1.0 (draft) | **Ratified**: not yet | **Last Amended**: 2026-11-26
