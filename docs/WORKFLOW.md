# Team GitHub Workflow

## Principles

- `main` contains only the agreed stable version.
- One task, one branch, one owner, and one clear acceptance criterion.
- Each member commits and pushes only work they implemented and understood.
- Small commits with descriptive messages; no `update` or `final` commits.
- Review through a pull request before merging into `main`.
- Pull the latest `main` before starting a new task.
- Avoid two members editing the same file at the same time without an explicit split.

## Branch examples

- `feature/renderer-primitives`
- `feature/bresenham-line`
- `feature/midpoint-circle-ellipse`
- `feature/pedestrians`
- `feature/cloud-shadow`
- `feature/hud-stats`
- `feature/rush-hour`

## Task cycle

Agree task and files → implement on branch → build and test locally → commit → push branch → open pull request → review → merge → everyone pulls `main`.

## Never commit

Passwords, access keys, registration codes, `bin/`, `obj/`, `.vs/`, temporary files, or another member's work under your name.

## Snapshot branches and Visual Studio testing

- Preserve snapshot branches such as `baseline/original` and
  `feature/configurable-intersections`; do not overwrite them with later work.
- Push each testable step on its own `feature/...` branch. A branch head and
  each commit on it are restorable snapshots; merging to `main` waits for
  Wenza's test and approval.
- In Visual Studio, open the original cloned solution, use **Git > Fetch**
  (or Pull on the current branch), then use the branch dropdown in the
  bottom/status bar or **Git > Manage Branches** to check out the remote
  feature branch, and press **F5**.
- To return, check out `main` or `baseline/original` from the same branch
  menu. Do not extract a ZIP over the original clone.
- Record confirmed decisions in `DECISIONS.md`, current state and test
  evidence in `STATUS.md`, architecture changes in `ARCHITECTURE.md`, and
  branch/snapshot procedure here. Create a new Markdown file only when no
  existing file fits, and index it in `docs/README.md`.
