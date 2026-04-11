# AIBridge vs UnityMCP comparison notes

## Scope of this comparison
- UnityMCP side: source-capability review of `https://github.com/Bluepuff71/UnityMCP`
- AIBridge side: live validation plus local source inspection
- This document is a practical gap analysis, not a claim of full parity

## Areas improved in this pass

| Area | UnityMCP signal | AIBridge change in this pass |
|---|---|---|
| Project metadata | Project/settings style queries and resources | Added `project` command family with build settings, layers, tags, sorting layers, package manifest queries |
| Asset workflow | Broader asset lifecycle tooling | Added `asset exists/move/copy/delete` |
| Scene lifecycle | Richer scene lifecycle flows | Added `scene save_all/set_active/unload` |
| Tool discovery | Rich tool metadata and searchability | Added structured `help` metadata: category, async/destructive flags, action lists, examples |
| Interaction latency | Long-running server/proxy with stronger interaction ergonomics | Kept file transport, but improved result waiting, watcher diagnostics, discovery speed, and file-lock resilience |

## What AIBridge still does not fully match
- No full MCP transport/resources/prompts surface
- No checkpoint/rollback workflow for destructive operations
- No package mutation/build player/settings mutation family
- No full UnityMCP-scale UI automation family
- No live side-by-side runtime benchmark against UnityMCP in the same Unity project yet

## Why this scope was chosen
- Highest ROI for this repo was command-surface expansion on top of the existing file protocol, not protocol replacement.
- The strongest measured bottlenecks were local watcher/polling/result-file behaviors, so optimization focused there first.
