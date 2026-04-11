using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;

namespace AIBridge.Editor
{
    /// <summary>
    /// Help command.
    /// Returns information about all registered commands and supports lightweight search/category filtering.
    /// </summary>
    [Description("Returns help information about available commands")]
    public class HelpCommand : ICommand
    {
        public string Type => "help";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var commandType = request.GetParam<string>("command");
            var query = request.GetParam<string>("query", null);
            var category = request.GetParam<string>("category", null);

            if (!string.IsNullOrEmpty(commandType))
            {
                // Return detailed help for specific command
                return GetCommandHelp(request.id, commandType);
            }

            // Return all commands list
            return GetAllCommandsHelp(request.id, query, category);
        }

        private CommandResult GetAllCommandsHelp(string requestId, string query, string category)
        {
            var commands = new List<object>();
            var registeredTypes = CommandRegistry.GetRegisteredTypes();

            foreach (var type in registeredTypes)
            {
                if (CommandRegistry.TryGetCommand(type, out var command))
                {
                    if (!MatchesFilters(command, query, category))
                    {
                        continue;
                    }

                    var info = GetCommandInfo(command);
                    commands.Add(info);
                }
            }

            return CommandResult.Success(requestId, new
            {
                totalCommands = commands.Count,
                commands = commands,
                query = query,
                category = category,
                usage = "Use { \"type\": \"help\", \"params\": { \"command\": \"<command_type>\" } } for detailed help"
            });
        }

        private CommandResult GetCommandHelp(string requestId, string commandType)
        {
            if (!CommandRegistry.TryGetCommand(commandType, out var command))
            {
                var availableTypes = CommandRegistry.GetRegisteredTypes();
                return CommandResult.Failure(requestId,
                    $"Command not found: {commandType}. Available commands: {string.Join(", ", availableTypes)}");
            }

            return CommandResult.Success(requestId, GetCommandInfo(command, detailed: true));
        }

        private object GetCommandInfo(ICommand command, bool detailed = false)
        {
            var type = command.GetType();
            var description = GetDescription(type);

            var info = new Dictionary<string, object>
            {
                { "type", command.Type },
                { "description", description },
                { "requiresRefresh", command.RequiresRefresh },
                { "supportsRequestAwareRefresh", command is IRefreshAwareCommand },
                { "assemblyName", type.Assembly.GetName().Name }
            };

            if (command is ICommandMetadataProvider metadataProvider)
            {
                var metadata = metadataProvider.GetMetadata();
                if (metadata != null)
                {
                    info["category"] = metadata.category;
                    info["supportsAsync"] = metadata.supportsAsync;
                    info["destructive"] = metadata.destructive;
                    info["actions"] = metadata.actions;
                }
            }

            if (detailed)
            {
                // Add usage examples based on command type
                info["examples"] = GetExamples(command.Type);
            }

            return info;
        }

        private bool MatchesFilters(ICommand command, string query, string category)
        {
            CommandMetadata metadata = null;
            if (command is ICommandMetadataProvider metadataProvider)
            {
                metadata = metadataProvider.GetMetadata();
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                if (metadata == null || !string.Equals(metadata.category, category, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            var description = GetDescription(command.GetType());
            if (command.Type.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (metadata?.actions != null)
            {
                foreach (var action in metadata.actions)
                {
                    if ((action?.name != null && action.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (action?.description != null && action.description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private string GetDescription(Type type)
        {
            // Try to get description from attribute
            var attr = type.GetCustomAttribute<DescriptionAttribute>();
            if (attr != null)
            {
                return attr.Description;
            }

            // Use type-specific descriptions as fallback
            return GetDefaultDescription(type.Name);
        }

        private string GetDefaultDescription(string typeName)
        {
            switch (typeName)
            {
                case "MenuItemCommand":
                    return "Execute Unity Editor menu item by path";
                case "GetLogsCommand":
                    return "Get, summarize, and clear console logs from Unity Editor";
                case "AssetDatabaseCommand":
                    return "Asset database operations: find, search, import, refresh, load, path/GUID lookup, dependencies";
                case "SceneCommand":
                    return "Scene operations: load, save, inspect hierarchy, active scene, and loaded scenes";
                case "EditorCommand":
                    return "Editor operations: undo, redo, compile, refresh, diagnostics, ping, and play mode";
                case "SelectionCommand":
                    return "Selection operations: get, set, clear";
                case "GameObjectCommand":
                    return "GameObject operations: create, destroy, find, rename";
                case "TransformCommand":
                    return "Transform operations: position, rotation, scale, parent";
                case "InspectorCommand":
                    return "Inspector operations: get/set properties, add/remove components";
                case "MaterialCommand":
                    return "Material operations: inspect slots, assign materials, set shaders, inspect and set shader properties";
                case "UguiCommand":
                    return "UGUI operations: create canvas/elements, patch rects, set text/images, and configure layouts";
                case "PrefabCommand":
                    return "Prefab operations: instantiate, save, unpack, apply";
                case "BatchCommand":
                    return "Execute multiple commands in a single request";
                case "HelpCommand":
                    return "Returns help information about available commands";
                case "CompileCommand":
                    return "Compilation operations: start, status, dotnet build";
                case "ScreenshotCommand":
                    return "Screenshot and GIF recording operations";
                case "ProjectCommand":
                    return "Project metadata operations: layers, tags, build settings, packages";
                default:
                    return "No description available";
            }
        }

        private object GetExamples(string commandType)
        {
            switch (commandType)
            {
                case "menu_item":
                    return new
                    {
                        example = new { type = "menu_item", @params = new { menuPath = "File/Save Project" } }
                    };

                case "asset":
                    return new
                    {
                        find = new { type = "asset", @params = new { action = "find", filter = "t:Prefab", maxResults = 10 } },
                        resolve = new { type = "asset", @params = new { action = "resolve", name = "SpriteShadow", typeName = "Material", requireSingle = true } },
                        get_guid = new { type = "asset", @params = new { action = "get_guid", assetPath = "Assets/Scenes/Launch.unity" } },
                        move = new { type = "asset", @params = new { action = "move", assetPath = "Assets/Prefabs/Old.prefab", destinationAssetPath = "Assets/Prefabs/New.prefab" } },
                        refresh = new { type = "asset", @params = new { action = "refresh" } }
                    };

                case "scene":
                    return new
                    {
                        get_hierarchy = new { type = "scene", @params = new { action = "get_hierarchy", depth = 3 } },
                        get_loaded = new { type = "scene", @params = new { action = "get_loaded" } },
                        set_active = new { type = "scene", @params = new { action = "set_active", scenePath = "Assets/Scenes/Launch.unity" } },
                        validate = new { type = "scene", @params = new { action = "validate", profile = "basic" } },
                        find_missing_scripts = new { type = "scene", @params = new { action = "find_missing_scripts" } },
                        checkpoint_create = new { type = "scene", @params = new { action = "checkpoint_create", scenePath = "Assets/Scenes/Launch.unity", name = "pre_change" } },
                        save = new { type = "scene", @params = new { action = "save" } }
                    };

                case "editor":
                    return new
                    {
                        ping = new { type = "editor", @params = new { action = "ping" } },
                        diagnostics = new { type = "editor", @params = new { action = "diagnostics" } }
                    };

                case "get_logs":
                    return new
                    {
                        summary = new { type = "get_logs", @params = new { action = "summary", count = 20 } },
                        clear = new { type = "get_logs", @params = new { action = "clear" } }
                    };

                case "gameobject":
                    return new
                    {
                        create = new { type = "gameobject", @params = new { action = "create", name = "NewObject", primitiveType = "Cube" } },
                        find = new { type = "gameobject", @params = new { action = "find", name = "Main Camera" } }
                    };

                case "inspector":
                    return new
                    {
                        get_components = new { type = "inspector", @params = new { action = "get_components", path = "Main Camera" } },
                        ensure_component = new { type = "inspector", @params = new { action = "ensure_component", path = "Main Camera", typeName = "AudioListener" } },
                        set_properties = new { type = "inspector", @params = new { action = "set_properties", path = "Main Camera", componentName = "Camera", properties = new Dictionary<string, object> { { "m_FieldOfView", 70f } } } },
                        set_object_reference = new { type = "inspector", @params = new { action = "set_property", path = "Main Camera", componentName = "SomeComponent", propertyName = "icon", valueAssetPath = "Assets/Icons/MyIcon.asset" } }
                    };

                case "transform":
                    return new
                    {
                        set = new { type = "transform", @params = new { action = "set", path = "Player", x = 1f, y = 2f, z = 3f, rotY = 180f } },
                        set_sibling_index = new { type = "transform", @params = new { action = "set_sibling_index", path = "HUD/Panel", index = 0 } },
                        look_at = new { type = "transform", @params = new { action = "look_at", path = "CameraRig", targetPath = "Player" } }
                    };

                case "material":
                    return new
                    {
                        get_materials = new { type = "material", @params = new { action = "get_materials", path = "Environment/Floor" } },
                        get_properties = new { type = "material", @params = new { action = "get_properties", materialAssetPath = "Assets/Materials/Floor.mat", propertyName = "_BaseColor", includeValues = false, maxProperties = 8 } },
                        set_shader = new { type = "material", @params = new { action = "set_shader", path = "Environment/Floor", shaderName = "Universal Render Pipeline/Lit" } },
                        set_property = new { type = "material", @params = new { action = "set_property", path = "Environment/Floor", propertyName = "_BaseColor", colorHex = "#FFAA33FF" } }
                    };

                case "ugui":
                    return new
                    {
                        create_canvas = new { type = "ugui", @params = new { action = "create_canvas", name = "HUD" } },
                        create_button = new { type = "ugui", @params = new { action = "create_element", kind = "button", name = "PlayButton", parentPath = "HUD", text = "Play" } },
                        create_template = new { type = "ugui", @params = new { action = "create_template", template = "modal", name = "SettingsModal", parentPath = "HUD", text = "Settings" } },
                        create_screen = new { type = "ugui", @params = new { action = "create_template", template = "screen", name = "InventoryScreen", parentPath = "HUD", text = "Inventory" } },
                        set_image_from_asset = new { type = "ugui", @params = new { action = "set_image", path = "HUD/Icon", spriteAssetPath = "Assets/UI/Icons/MyIcon.png" } },
                        set_layout = new { type = "ugui", @params = new { action = "set_layout", path = "HUD/Menu", layout = "vertical", spacing = 12f } }
                    };

                case "prefab":
                    return new
                    {
                        instantiate = new { type = "prefab", @params = new { action = "instantiate", prefabPath = "Assets/Prefabs/MyPrefab.prefab" } },
                        get_info = new { type = "prefab", @params = new { action = "get_info", prefabPath = "Assets/Prefabs/MyPrefab.prefab" } },
                        get_hierarchy = new { type = "prefab", @params = new { action = "get_hierarchy", prefabPath = "Assets/Prefabs/MyPrefab.prefab", depth = 5 } },
                        validate = new { type = "prefab", @params = new { action = "validate", prefabPath = "Assets/Prefabs/MyPrefab.prefab", profile = "basic" } },
                        find_broken_instances = new { type = "prefab", @params = new { action = "find_broken_instances", prefabPath = "Assets/Prefabs/MyPrefab.prefab" } },
                        checkpoint_create = new { type = "prefab", @params = new { action = "checkpoint_create", prefabPath = "Assets/Prefabs/MyPrefab.prefab", name = "pre_change" } }
                    };

                case "batch":
                    return new
                    {
                        example = new
                        {
                            type = "batch",
                            @params = new
                            {
                                commands = new object[]
                                {
                                    new { type = "gameobject", @params = new { action = "create", name = "Cube1", primitiveType = "Cube" } },
                                    new { type = "gameobject", @params = new { action = "create", name = "Cube2", primitiveType = "Cube" } }
                                }
                            }
                        },
                        checkpointed = new
                        {
                            note = "Use CLI: AIBridgeCLI batch checkpointed --scope scene --scenePath Assets/Scenes/Launch.unity --file commands.txt"
                        },
                        from_lines = new
                        {
                            note = "Use CLI: AIBridgeCLI batch from_lines --file commands.txt"
                        }
                    };

                case "project":
                    return new
                    {
                        get_project_info = new { type = "project", @params = new { action = "get_project_info" } },
                        get_build_settings = new { type = "project", @params = new { action = "get_build_settings" } },
                        get_player_settings = new { type = "project", @params = new { action = "get_player_settings" } },
                        get_packages = new { type = "project", @params = new { action = "get_packages" } }
                    };

                default:
                    return new { note = "No examples available for this command" };
            }
        }
    }
}
