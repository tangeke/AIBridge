# AIBridge Agent Notes

## What this repo is
- Unity UPM package (`package.json`, Unity `2021.3`) for file-based communication between AI assistants and Unity Editor.
- The transport is JSON files under the Unity project root `AIBridgeCache/`, not a socket service.
- `Tools~/`, `Skill~/`, and `Templates~/` are intentional `~` folders: Unity does not import them as normal assets.

## High-value directories
- `Editor/`: Unity Editor bridge loop, command handlers, settings UI, assistant/rule installers.
- `Runtime/`: Play Mode bridge surface (`AIBridgeRuntime`, `IAIBridgeHandler`, `IAIBridgeAsyncHandler`).
- `Tools~/AIBridgeCLI/`: .NET 6 CLI source.
- `Tools~/CLI/<rid>/`: tracked published CLI outputs used by the package.
- `Templates~/Rules/`, `Skill~/`: assistant integration templates and the AIBridge orchestration skill.

## Real entrypoints
- Editor side starts at `Editor/Core/AIBridge.cs` (`[InitializeOnLoad]`).
- Editor command dispatch flows through `Editor/Core/CommandWatcher.cs` -> `Editor/Commands/CommandRegistry.cs` -> `ICommand.Execute`.
- CLI entrypoint is `Tools~/AIBridgeCLI/Program.cs`.
- Runtime entrypoint is `Runtime/AIBridgeRuntime.cs`.

## Verified local commands
- Build CLI: `dotnet build Tools~/AIBridgeCLI/AIBridgeCLI.csproj`
- Use the built CLI directly from this repo when verifying help/parsing changes:
  - `dotnet Tools~/CLI/win-x64/AIBridgeCLI.dll --help`
- Unity-side compile check from a Unity project root:
  - `AIBridgeCLI compile dotnet --raw`

## Fast verification loops
- Minimal Unity connectivity check: `AIBridgeCLI editor ping --raw`
- Minimal command loop check: `AIBridgeCLI editor log --message "ping" --raw`
- Scene visibility check: `AIBridgeCLI scene get_loaded --raw`
- Project/build-settings check: `AIBridgeCLI project get_build_settings --raw`
- Scene QA check: `AIBridgeCLI scene validate --profile basic --raw`
- Prefab QA check: `AIBridgeCLI prefab validate --prefabPath "Assets/...prefab" --profile basic --raw`
- Scene checkpoint check: `AIBridgeCLI scene checkpoint_create --scenePath "Assets/...unity" --name smoke --raw`
- Component workflow check: `AIBridgeCLI inspector ensure_component --path "Main Camera" --typeName AudioListener --raw`
- Transform workflow check: `AIBridgeCLI transform set --path "Player" --x 1 --y 2 --z 3 --rotY 180 --raw`
- UGUI workflow check: `AIBridgeCLI ugui create_canvas --name "AIBridgeHUD" --raw`
- UGUI template check: `AIBridgeCLI ugui create_template --template modal --name "SmokeModal" --parentPath "Canvas" --text "Smoke" --raw`
- Console summary check: `AIBridgeCLI get_logs summary --raw`
- Clear console before repro: `AIBridgeCLI get_logs clear --raw`
- GUID/path lookup sanity check: `AIBridgeCLI asset get_guid --assetPath "Assets/..." --raw`

## Repo-specific implementation notes
- CLI builders are now discovered by reflection in `Tools~/AIBridgeCLI/Commands/CommandRegistry.cs`; avoid reintroducing a manual registration list unless there is a strong reason.
- Editor-side command discovery now uses `UnityEditor.TypeCache` in `Editor/Commands/CommandRegistry.cs`; avoid broad AppDomain scans unless you need a verified fallback.
- CLI result waiting in `Tools~/AIBridgeCLI/Core/CommandSender.cs` is now watcher-first with polling fallback; keep the fallback path intact when tuning latency.
- Editor commands can use coarse `ICommand.RequiresRefresh`, but mixed read/write commands should prefer request-aware refresh decisions via `IRefreshAwareCommand`.
- The main avoidable performance cost is unnecessary `AssetDatabase.Refresh()` after read-only commands, not the file transport itself.
- `Editor/Core/CommandWatcher.cs` exposes watcher diagnostics (event count, fallback scan count, health) through `editor diagnostics`; use that before guessing about transport regressions.
- `Program.cs` still intentionally special-cases CLI-only flows like `focus`, `command`, `multi`, and `compile dotnet`.
- `HelpCommand` is a real Unity-side command; CLI discovery for it is exposed through `AIBridgeCLI help ...`.
- `ComponentTypeResolver` already knows common UGUI and TMP component aliases; prefer short names like `Button`, `Image`, `TextMeshProUGUI` over fully-qualified names in new tooling/tests.
- `ugui` is intentionally high-level: create canvas/elements/layouts first, then patch details with `ugui set_rect` / `set_text` / `set_image` instead of spamming low-level inspector writes.
- `material get_properties` is intentionally safer in metadata-only mode by default; prefer querying a specific `propertyName` first and only request live values when you truly need them.
- Be careful with live Unity validation in volatile projects: repeated `editor refresh --forceUpdate` + `compile unity` loops can destabilize the editor, especially when package references were just changed.

## Release / artifact rules
- `Tools~/CLI/` binaries are tracked files, not disposable build output.
- Multi-platform publish is handled by `.github/workflows/build-cli.yml` for `win-x64`, `linux-x64`, `osx-x64`, `osx-arm64`.
- Local feature work normally needs `dotnet build`, not manual multi-RID `publish`.
- Do not commit `obj/` or other temporary build artifacts.

## Graphify
- `opencode.json` enables the graphify plugin, but graph files are not guaranteed to exist in a fresh clone.
- Only use `graphify-out/GRAPH_REPORT.md` or `graphify-out/wiki/index.md` when those files actually exist.
- After modifying code in this repo, run:
  - `python3 -c "from graphify.watch import _rebuild_code; from pathlib import Path; _rebuild_code(Path('.'))"`
