# AIBridge benchmark notes

## Comparison target
- UnityMCP reference repo reviewed: `https://github.com/Bluepuff71/UnityMCP`
- Comparison in this pass is based on verified source-capability analysis, not a live side-by-side runtime benchmark in the same Unity project.

## Attempted same-project UnityMCP validation
- I temporarily added UnityMCP (`com.emeryporter.unitymcp`) to the same validation project to try to run a same-project runtime comparison.
- In this environment, the package did **not** compile cleanly against the validation project / Unity setup, so a live runtime benchmark could not be completed safely.
- The validation project logs also report Unity was launched with the `-noUpm` flag, so Package Manager-driven package switching/reload behavior is constrained in this environment.
- Observed Unity compile errors included API mismatches such as:
  - `Rigidbody.linearDamping` / `angularDamping` / `linearVelocity` not found
  - `PhysicsMaterial` type not found
  - `PlayerSettings.Android.splitApplicationBinary` not found
  - `EditorUtility.EntityIdToObject` not found
- After removing the temporary UnityMCP package reference and refreshing/recompiling, the validation project returned to a clean compile state.

## Live AIBridge measurements
- Validation project: `D:\Project\Unity\RPG_URP_FRAME`
- Transport: file-based AIBridge CLI against a live Unity Editor session
- Runs per command: 10

| Workflow | Min (ms) | Median (ms) | P95 (ms) | Max (ms) |
|---|---:|---:|---:|---:|
| `editor ping --raw` | 44.59 | 45.78 | 73.90 | 73.90 |
| `scene get_loaded --raw` | 33.09 | 46.46 | 49.18 | 49.18 |
| `help project --raw` | 41.92 | 45.48 | 47.27 | 47.27 |
| `project get_build_settings --raw` | 45.27 | 45.93 | 47.67 | 47.67 |
| `multi` 5-read batch | 44.78 | 46.12 | 46.95 | 46.95 |

## AIBridge before/after baseline in the same project
- Baseline package: committed `HEAD` checked out into `D:\Git\GitHub\_AIBridge_Baseline`
- Current package: live working tree at `D:\Git\GitHub\AIBridge`
- Same Unity project, machine, CLI path, and workflow set

| Workflow | Baseline Median (ms) | Current Median (ms) | Notes |
|---|---:|---:|---|
| `editor ping --raw` | 45.68 | 45.87 | Median unchanged, but current p95 tightened on this 10-run sample |
| `scene get_loaded --raw` | 45.98 | 46.72 | Roughly flat on median; no regression claim |
| `help scene --raw` | 45.46 | 46.45 | Slightly higher median due richer metadata payload |
| `multi` 5-read batch | 45.79 | 46.06 | Roughly flat on median; batching remains the main latency win over separate invocations |

- Conclusion: this pass improved capability surface, diagnostics, and write/read robustness more clearly than it improved median latency on this small benchmark. Do not overstate the latency gain beyond the measured data.

## Workflow-level batch win in the current package
- Measured in the same live Unity project over 10 runs:
  - 5 separate CLI calls (`editor ping`, `scene get_loaded`, `help scene`, `asset get_guid`, `editor diagnostics`) median: **3786.06 ms**
  - 1 `multi` batch carrying the same 5 reads median: **711.88 ms**
  - Median speedup: **5.32x**

- Conclusion: the strongest measured interaction gain for real AI workflows is still batching/multi-command execution, not single-command median latency.

## What changed in this pass
- CLI result waiting is watcher-first with polling fallback.
- Editor command discovery uses `UnityEditor.TypeCache`.
- Editor fallback directory scans are throttled more aggressively when watchers are healthy.
- Protocol/status JSON writes are compact rather than indented.
- Atomic file writes retry on transient file-lock contention.

## Capability deltas closed
- Added `project` command family for build settings, tags/layers/sorting layers, and package manifest queries.
- Added high-value `asset` actions: `exists`, `move`, `copy`, `delete`.
- Added high-value `scene` actions: `save_all`, `set_active`, `unload`.
- Upgraded Unity-side `help` to return richer machine-usable metadata for key command families.

## Remaining gaps vs UnityMCP
- No full test runner command family yet.
- No package mutation/build-player/settings mutation family yet.
- No checkpoint/rollback workflow for destructive operations yet.
- No full MCP transport/resources/prompts surface; this pass intentionally kept AIBridge on its file transport.
