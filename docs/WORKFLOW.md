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
