# AI Bridge

English | [中文](./README_CN.md)

File-based communication framework between AI Code assistants and Unity Editor.

## Features

- **GameObject** - Create, destroy, find, rename, duplicate, toggle/patch state
- **Transform** - Position, rotation, scale, parent hierarchy, sibling order, look at, combined patch updates
- **Component/Inspector** - Get/set properties, batch-set properties, add/ensure/remove components, enable/disable behaviours
- **Material & Shader** - Inspect material slots, assign materials, switch shaders, inspect/set shader properties
- **UGUI** - Create canvas, panels, buttons, text, images, patch RectTransform, configure layouts
- **UGUI Templates** - Create higher-level screen/modal/list/form templates with sane defaults
- **Scene** - Load, save, inspect loaded scenes, set active, unload, save all, get hierarchy, create new
- **Scene QA & Checkpoints** - Validate scenes, find missing issues, create/list/diff/restore checkpoints
- **Prefab** - Instantiate, save, unpack, apply overrides
- **Prefab QA & Checkpoints** - Validate prefab assets, find broken instances, create/list/diff/restore checkpoints
- **Asset** - Search, import, refresh, find by filter, path/GUID lookup, exists/move/copy/delete
- **Editor Control** - Compile, undo/redo, play mode, diagnostics, ping
- **Project Metadata** - Build settings, tags, layers, sorting layers, package manifest queries
- **Screenshot & GIF** - Capture game view, record animated GIFs
- **Batch Commands** - Execute multiple commands efficiently
- **Runtime Extension** - Custom handlers for Play mode

## Why AI Bridge? (vs Unity MCP)

| Feature | AI Bridge | Unity MCP |
|---------|-----------|-----------|
| Communication | File-based | WebSocket |
| During Unity Compile | **Works normally** | Connection lost |
| Port Conflicts | None | May cause reconnection failure |
| Multi-Project Support | **Yes** | No |
| Stability | **High** | Affected by compile/restart |
| Context Usage | **Low** | Higher |
| Extensibility | Simple interface | Requires MCP protocol knowledge |

**The Problem with MCP**: Unity MCP uses persistent WebSocket connections. When Unity recompiles (which happens frequently during development), the connection breaks. Port conflicts can also prevent reconnection, leading to a frustrating experience.

**AI Bridge Solution**: By using file-based communication, AI Bridge completely avoids these issues. Commands are written as JSON files and results are read back - simple, stable, and reliable regardless of Unity's state.

## Overview

AI Bridge enables AI coding assistants (like Claude, GPT, etc.) to communicate with Unity Editor through a simple file-based protocol. This allows AI to:

- Create and manipulate GameObjects
- Modify Transforms and Components
- Load and save Scenes
- Capture screenshots and GIF recordings
- Execute menu items
- And much more...

## Installation

### Via Unity Package Manager

1. Open Unity Package Manager (Window > Package Manager)
2. Click "+" > "Add package from git URL"
3. Enter: `https://github.com/liyingsong99/AIBridge.git`

### Manual Installation

1. Download or clone this repository
2. Copy the entire folder to your Unity project's `Packages` folder

## Requirements

- Unity 2021.3 or later
- .NET 6.0 Runtime (for CLI tool)
- Newtonsoft.Json (com.unity.nuget.newtonsoft-json)

## Package Structure

```
cn.lys.aibridge/
├── package.json
├── README.md
├── Editor/
│   ├── cn.lys.aibridge.Editor.asmdef
│   ├── Core/
│   │   ├── AIBridge.cs              # Main entry point
│   │   ├── CommandWatcher.cs        # File watcher for commands
│   │   └── CommandQueue.cs          # Command processing queue
│   ├── Commands/
│   │   ├── ICommand.cs              # Command interface
│   │   ├── CommandRegistry.cs       # Command registration
│   │   └── ...                      # Various command implementations
│   ├── Models/
│   │   ├── CommandRequest.cs        # Request model
│   │   └── CommandResult.cs         # Result model
│   └── Utils/
│       ├── AIBridgeLogger.cs        # Logging utility
│       └── ComponentTypeResolver.cs  # Component type resolution
├── Runtime/
│   ├── cn.lys.aibridge.Runtime.asmdef
│   ├── AIBridgeRuntime.cs           # MonoBehaviour singleton for runtime
│   ├── AIBridgeRuntimeData.cs       # Runtime data classes
│   └── IAIBridgeHandler.cs          # Extension interface
└── Tools~/
    ├── CLI/
    │   └── AIBridgeCLI.exe          # Command line tool
    ├── AIBridgeCLI/                 # CLI source code
    └── Exchange/
        ├── commands/                # Command files written here
        ├── results/                 # Result files returned here
        └── screenshots/             # Screenshots saved here
```

## Usage

### Editor Mode

AI Bridge automatically starts when Unity Editor opens. Commands are processed from `AIBridgeCache/commands/`.

#### Menu Items
- `AIBridge/Process Commands Now` - Process pending commands immediately
- `AIBridge/Open Bridge Directory` - Open the active bridge cache directory
- `AIBridge/Toggle Debug Logging` - Enable/disable verbose bridge logging

### CLI Tool

The CLI tool (`AIBridgeCLI.exe`) provides a command-line interface for sending commands.

```bash
# Show help
AIBridgeCLI --help

# Send a log message
AIBridgeCLI editor log --message "Hello from AI!"

# Create a GameObject
AIBridgeCLI gameobject create --name "MyCube" --primitiveType Cube

# Patch GameObject state in one call
AIBridgeCLI gameobject set_state --path "Player" --active true --layer Default --tag Player --newName "Hero"

# Set transform position
AIBridgeCLI transform set_position --path "MyCube" --x 1 --y 2 --z 3

# Patch transform position/rotation/scale together
AIBridgeCLI transform set --path "Player" --x 1 --y 2 --z 3 --rotY 180 --uniformScale 1.2

# Reorder UI/GameObject sibling index
AIBridgeCLI transform set_sibling_index --path "HUD/Menu" --index 0

# Look at another object by path
AIBridgeCLI transform look_at --path "Main Camera" --targetPath "Player"

# Ensure/add/enable components
AIBridgeCLI inspector ensure_component --path "Main Camera" --typeName AudioListener
AIBridgeCLI inspector set_component_enabled --path "Main Camera" --componentName AudioListener --enabled true

# Set multiple serialized properties in one call
AIBridgeCLI inspector set_properties --path "Main Camera" --componentName Camera --json '{"properties":{"m_FieldOfView":70}}'

# Get scene hierarchy
AIBridgeCLI scene get_hierarchy

# Quick connectivity check
AIBridgeCLI editor ping --raw

# List loaded scenes
AIBridgeCLI scene get_loaded --raw

# Resolve an asset GUID from path
AIBridgeCLI asset get_guid --assetPath "Assets/Prefabs/Player.prefab" --raw

# Resolve assets exactly by name, type, or both
AIBridgeCLI asset resolve --name "SpriteShadow" --typeName Material --requireSingle true --raw
AIBridgeCLI asset resolve --typeName ScriptableObject --searchInFolders "Assets/Data" --maxResults 20 --raw

# Search first, then assign to inspector / UI image fields
AIBridgeCLI inspector set_property --path "SomeObject" --componentName "SomeComponent" --propertyName "icon" --valueAssetPath "Assets/UI/Icons/MyIcon.png" --raw
AIBridgeCLI ugui set_image --path "HUD/Icon" --spriteAssetPath "Assets/UI/Icons/MyIcon.png" --raw

# Check whether an asset exists, copy/move/delete it
AIBridgeCLI asset exists --assetPath "Assets/Scenes/Launch.unity" --raw
AIBridgeCLI asset copy --assetPath "Assets/Scenes/TestScene.unity" --destinationAssetPath "Assets/Scenes/TestScene_Copy.unity" --raw
AIBridgeCLI asset move --assetPath "Assets/Scenes/TestScene_Copy.unity" --destinationAssetPath "Assets/Scenes/TestScene_Moved.unity" --raw
AIBridgeCLI asset delete --assetPath "Assets/Scenes/TestScene_Moved.unity" --raw

# Summarize or clear Unity console logs
AIBridgeCLI get_logs summary --raw
AIBridgeCLI get_logs clear --raw

# Scene lifecycle helpers
AIBridgeCLI scene set_active --sceneName "Launch" --raw
AIBridgeCLI scene save_all --raw
AIBridgeCLI scene unload --sceneName "TestScene" --raw

# Scene QA and checkpoints
AIBridgeCLI scene validate --profile basic --raw
AIBridgeCLI scene find_missing_scripts --raw
AIBridgeCLI scene checkpoint_create --scenePath "Assets/Scenes/Launch.unity" --name pre_change --raw
AIBridgeCLI scene checkpoint_list --scenePath "Assets/Scenes/Launch.unity" --raw
AIBridgeCLI scene checkpoint_diff --scenePath "Assets/Scenes/Launch.unity" --checkpointId <id> --againstCurrent true --raw
AIBridgeCLI scene checkpoint_restore --scenePath "Assets/Scenes/Launch.unity" --checkpointId <id> --dryRun true --raw

# Project metadata helpers
AIBridgeCLI project get_project_info --raw
AIBridgeCLI project get_build_settings --raw
AIBridgeCLI project get_packages --raw
AIBridgeCLI project get_player_settings --raw
AIBridgeCLI project get_quality_settings --raw
AIBridgeCLI project get_physics_settings --raw
AIBridgeCLI project get_audio_settings --raw

# Material and shader helpers
AIBridgeCLI material get_materials --path "Environment/Floor" --raw
AIBridgeCLI material get_properties --materialAssetPath "Assets/Materials/Floor.mat" --propertyName "_BaseColor" --includeValues false --maxProperties 8 --raw
AIBridgeCLI material set_shader --materialAssetPath "Assets/Materials/Floor.mat" --shaderName "Universal Render Pipeline/Lit" --raw
AIBridgeCLI material set_property --materialAssetPath "Assets/Materials/Floor.mat" --propertyName "_BaseColor" --colorHex "#FFAA33FF" --raw

# UGUI authoring helpers
AIBridgeCLI ugui create_canvas --name "HUD" --raw
AIBridgeCLI ugui create_element --kind button --name "PlayButton" --parentPath "HUD" --text "Play" --raw
AIBridgeCLI ugui create_template --template modal --name "SettingsModal" --parentPath "HUD" --text "Settings" --raw
AIBridgeCLI ugui create_screen --name "InventoryScreen" --parentPath "HUD" --text "Inventory" --raw
AIBridgeCLI ugui set_text --path "HUD/PlayButton/Label" --text "Start Game" --fontSize 24 --raw
AIBridgeCLI ugui set_rect --path "HUD/PlayButton" --anchoredX 0 --anchoredY -40 --width 220 --height 48 --raw
AIBridgeCLI ugui set_layout --path "HUD" --layout vertical --spacing 12 --raw

# Prefab QA and checkpoints
AIBridgeCLI prefab validate --prefabPath "Assets/Prefabs/Player.prefab" --profile basic --raw
AIBridgeCLI prefab find_broken_instances --prefabPath "Assets/Prefabs/Player.prefab" --raw
AIBridgeCLI prefab checkpoint_create --prefabPath "Assets/Prefabs/Player.prefab" --name pre_change --raw
AIBridgeCLI prefab checkpoint_list --prefabPath "Assets/Prefabs/Player.prefab" --raw
AIBridgeCLI prefab checkpoint_diff --prefabPath "Assets/Prefabs/Player.prefab" --checkpointId <id> --againstCurrent true --raw
AIBridgeCLI prefab checkpoint_restore --prefabPath "Assets/Prefabs/Player.prefab" --checkpointId <id> --dryRun true --raw

# Batch convenience helpers
AIBridgeCLI batch from_lines --file "commands.txt" --raw
AIBridgeCLI batch checkpointed --scope scene --scenePath "Assets/Scenes/Launch.unity" --file "commands.txt" --name auto_batch --raw

# Query the Unity-side command catalog
AIBridgeCLI help prefab
AIBridgeCLI help --query asset
AIBridgeCLI help --category project
AIBridgeCLI help ugui
AIBridgeCLI help material

# Get prefab hierarchy
AIBridgeCLI prefab get_hierarchy --prefabPath "Assets/Prefabs/Player.prefab"

# Capture screenshot
AIBridgeCLI screenshot game

# Record GIF
AIBridgeCLI screenshot gif --frameCount 60 --fps 20

# Record GIF with delayed start
AIBridgeCLI screenshot gif --frameCount 60 --fps 20 --startDelay 0.5
```

### Available Commands

| Command | Description |
|---------|-------------|
| `editor` | Editor operations (log, undo, redo, play mode, etc.) |
| `compile` | Compilation operations (unity, dotnet) |
| `gameobject` | GameObject operations (create, destroy, find, etc.) |
| `transform` | Transform operations (position, rotation, scale, parent) |
| `inspector` | Component/Inspector operations |
| `material` | Material and shader authoring operations |
| `ugui` | UGUI authoring operations |
| `selection` | Selection operations |
| `scene` | Scene operations (load, save, hierarchy, loaded-scene inspection) |
| `prefab` | Prefab operations (instantiate, inspect, save, unpack) |
| `asset` | AssetDatabase operations, including path/GUID lookup |
| `project` | Project metadata and settings queries |
| `menu_item` | Invoke Unity menu items |
| `get_logs` | Get, summarize, and clear Unity console logs |
| `batch` | Execute multiple commands |
| `screenshot` | Capture screenshots and GIF recordings |
| `help` | Query the Unity-side command catalog |
| `focus` | Bring Unity Editor to foreground (CLI-only) |

### Runtime Extension

For runtime (Play mode) support, add `AIBridgeRuntime` component to your scene:

```csharp
// Option 1: Add via code
if (AIBridgeRuntime.Instance == null)
{
    var go = new GameObject("AIBridgeRuntime");
    go.AddComponent<AIBridgeRuntime>();
}

// Option 2: Add via Inspector
// Create empty GameObject and add AIBridgeRuntime component
```

#### Implementing Custom Handlers

```csharp
using AIBridge.Runtime;

public class MyCustomHandler : IAIBridgeHandler
{
    public string[] SupportedActions => new[] { "my_action", "another_action" };

    public AIBridgeRuntimeCommandResult HandleCommand(AIBridgeRuntimeCommand command)
    {
        switch (command.Action)
        {
            case "my_action":
                // Handle the command
                return AIBridgeRuntimeCommandResult.FromSuccess(command.Id, new { result = "success" });

            case "another_action":
                // Handle another command
                return AIBridgeRuntimeCommandResult.FromSuccess(command.Id);

            default:
                return null; // Not handled
        }
    }
}

// Register the handler
AIBridgeRuntime.Instance.RegisterHandler(new MyCustomHandler());
```

## Command Protocol

Commands are JSON files placed in `AIBridgeCache/commands/`:

```json
{
    "id": "cmd_123456789",
    "type": "gameobject",
    "params": {
        "action": "create",
        "name": "MyCube",
        "primitiveType": "Cube"
    }
}
```

Results are returned in `AIBridgeCache/results/`:

```json
{
    "id": "cmd_123456789",
    "success": true,
    "data": {
        "name": "MyCube",
        "instanceId": 12345,
        "path": "MyCube"
    },
    "executionTime": 15
}
```

## License

MIT License

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.
