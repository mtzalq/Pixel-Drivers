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

## Layered, composable branches

The project is built as preserved layers. `main` is always the complete,
runnable application containing every accepted layer; layer branches remain
available as snapshots after they merge.

```text
baseline/00-original
  -> feature/01-configurable-intersections
       -> feature/02-single-intersection-traffic
            -> feature/<next-dependent-layer>

Accepted layers also merge into main:
baseline + configurable intersections + single-intersection traffic = main
```

| Layer | Branch | Purpose | State |
|---|---|---|---|
| 0 | `baseline/00-original` | Original foundation | Preserved; never overwrite |
| 1 | `feature/01-configurable-intersections` | Configurable roads and explicit intersections | Preserved snapshot; included in `main` |
| 2 | `feature/02-single-intersection-traffic` | Centred lanes, braking, queues, safe spawn/despawn | Tested and accepted by Wenza; merged into `main` |
| 3 | `feature/03-signal-clarity-scaling` | Clear approach signals and multi-intersection scaling checks | Wenza retested and rejected the small head + stop-line strip; preserved, not merged; Wenza's local layout commit lives on this branch in his clone |
| 4 | `feature/04-signal-wide-yellow` | Wide full-road gantry signals, yellow dilemma-zone behaviour, MUTCD road markings | Wenza found far-side gantries between adjacent intersections ambiguous; preserved, not merged |
| 5 | `feature/05-signal-association` | Near-side wide gantries tied to each stop line with directional visor/chevron cues; aspect-preserving letterbox window resizing | Wenza found whole-road opposing faces in a segment still read back-to-back, and arrows missing on some approaches; preserved, not merged |
| 6 | `feature/06-consistent-road-markings` | Lane-half signal faces aligned with lane arrow/stop line; generative per-approach arrows/markings with consistency counts in self-test | Implemented from layer 5; awaiting Wenza test, not merged |
| 7 | `feature/07-intersection-visual-polish` | Responsive fill-window city extension, compact signal strips, compressed shared approach geometry, segmented curbs, centred-grid buildings | Implemented from layer 6; awaiting Wenza test, not merged |
| Next | `feature/08-<name>` | Graphics lecture algorithms (after layer 7 approval) | Proposal until Wenza approves starting it |

### Layer rules

- Number feature layers chronologically as `feature/NN-<short-name>` (next: `feature/08-<short-name>`) so branch lists sort in layer order, documentation-only work
  `docs/<short-name>`, fixes `fix/<short-name>`, and compatibility trials
  `integration/<combination>`.
- Start a dependent layer from the latest accepted layer it needs. For
  example, turning branches from the single-intersection traffic layer (or
  from updated `main`, which contains it), not from the old baseline.
- Develop one layer on its own branch, build and test it, push it, and let
  Wenza test it in Visual Studio. If accepted, merge it into `main` through
  a pull request, preferably with a merge commit so layer ancestry remains
  visible. If rejected, do not merge it; keep or later archive the branch
  without contaminating `main`.
- Do not delete accepted layer branches during the project. Their heads and
  commits are snapshots for comparison, rollback, and composition.
- Update `DECISIONS.md` for every agreement, `STATUS.md` for state and test
  evidence, `ARCHITECTURE.md` for structural changes, and this file for
  workflow changes. Create a new Markdown file only when no existing file
  fits, and index it in `docs/README.md`.

### Combining selected layers

To test a different composition, create an `integration/<combination>`
branch from `baseline/00-original` or from the earliest layer in the intended
stack, then merge the selected layer branches into it one at a time. Build,
run the self-test, and visually test after each merge. Compatibility is not
guaranteed: layers that edit the same files can conflict or change each
other's behaviour, so resolve and document those issues on the integration
branch. Only merge a tested composition into `main` after Wenza approves it.

### Visual Studio: test, return, or roll back

1. Open the original cloned solution.
2. Use **Git > Fetch** to download new branches (or **Pull** to update the
   current branch).
3. Use the branch dropdown in the bottom/status bar or
   **Git > Manage Branches** to check out `main`, a layer branch such as
   `feature/02-single-intersection-traffic`, or `baseline/00-original`.
4. Press **F5** to run that snapshot.
5. To return to the complete application, check out `main`; to return to
   the foundation, check out `baseline/00-original`.

Checking out a branch changes the working files to that snapshot; it does
not delete other branches. Do not extract a ZIP over the original clone.

## Branch descriptions

GitHub branches do not have a native description field in the GitHub UI, REST
API, or GitHub MCP connector. A branch object exposes its name, head SHA, and
protection state; descriptions belong to repositories, pull requests, and
issues. This table is therefore the project's branch-description record. Keep
it updated whenever a branch is created, accepted, rejected, or superseded.

| Branch | Description | State |
|---|---|---|
| `main` | Complete runnable application containing accepted layers 01–02. | Stable; do not commit directly |
| `baseline/original` | Original foundation snapshot before numbered layers; old alias of `baseline/00-original`. | Preserved alias; never overwrite |
| `baseline/00-original` | Original foundation: initial city, cars, signals, and documentation. | Preserved; never overwrite |
| `feature/01-configurable-intersections` | Configurable road lists, explicit `Intersection` objects, and an independent signal clock per intersection. | Preserved snapshot; included in `main` |
| `feature/02-single-intersection-traffic` | One-intersection traffic with centred right-hand lanes, braking, queues, all-red clearance, and safe spawn/despawn. | Tested and accepted by Wenza; merged into `main` |
| `feature/03-signal-clarity-scaling` | Approach-signal clarity and multi-intersection scaling checks; far-side overhead heads with a coloured stop-line strip. | Shape rejected by Wenza; preserved, not merged |
| `feature/04-signal-wide-yellow` | Wide full-road gantry signals, yellow dilemma-zone behaviour, and MUTCD-based road markings. | Ambiguous between adjacent intersections; preserved, not merged |
| `feature/05-signal-association` | Near-side wide gantries tied to stop lines, directional cues, and aspect-preserving letterbox resizing. | Whole-road opposing faces still read back-to-back; preserved, not merged |
| `feature/06-consistent-road-markings` | Lane-half signal faces aligned with each lane arrow/stop line; generative per-approach arrows and markings with consistency counts. | Superseded by layer 07; preserved, not merged |
| `feature/07-intersection-visual-polish` | Eye-comfortable intersection polish and responsive fill-window city extension without bars, frames, or distortion. | Latest completed layer before Graphics; not merged |
| `feature/08-graphics-foundation` | Graphics Foundation: OpenGL primitives, lecture line/circle/ellipse algorithms, and visible transformations including shearing/reflection. | Active work; confirm description at delivery |
| `docs/branch-descriptions` | Documentation-only branch-description record, used because GitHub has no branch-description field. | Docs only; no merge without Wenza approval |
