using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    /// <summary>
    /// Scene operations: load, save, get hierarchy
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class SceneCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "scene";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_hierarchy");

            try
            {
                switch (action.ToLower())
                {
                    case "load":
                        return LoadScene(request);
                    case "save":
                        return SaveScene(request);
                    case "get_hierarchy":
                        return GetHierarchy(request);
                    case "get_active":
                        return GetActiveScene(request);
                    case "get_loaded":
                        return GetLoadedScenes(request);
                    case "wait_loaded":
                        return WaitLoaded(request);
                    case "new":
                        return NewScene(request);
                    case "set_active":
                        return SetActiveScene(request);
                    case "save_all":
                        return SaveAllScenes(request);
                    case "unload":
                        return UnloadScene(request);
                    case "validate":
                        return ValidateScene(request);
                    case "find_missing_scripts":
                        return FindSceneIssues(request, "component.missing_script");
                    case "find_missing_references":
                        return FindSceneIssues(request, "component.missing_reference");
                    case "checkpoint_create":
                        return CreateCheckpoint(request);
                    case "checkpoint_list":
                        return ListCheckpoints(request);
                    case "checkpoint_diff":
                        return DiffCheckpoint(request);
                    case "checkpoint_restore":
                        return RestoreCheckpoint(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: load, save, get_hierarchy, get_active, get_loaded, wait_loaded, new, set_active, save_all, unload, validate, find_missing_scripts, find_missing_references, checkpoint_create, checkpoint_list, checkpoint_diff, checkpoint_restore");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        public bool ShouldRefresh(CommandRequest request)
        {
            return false;
        }

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "scenes",
                supportsAsync = true,
                destructive = true,
                actions = new[]
                {
                    Action("load", "Load a scene by path.", false, false, Param("scenePath", "Scene path", true), Param("mode", "Load mode: single or additive", false, "single")),
                    Action("save", "Save the active scene or save it as a new path.", false, true, Param("saveAs", "Optional save-as path", false)),
                    Action("save_all", "Save all open scenes.", false, true, Param("dryRun", "Return the planned action without mutating", false, "false")),
                    Action("get_hierarchy", "Get the active scene hierarchy.", false, false, Param("depth", "Max hierarchy depth", false, "3"), Param("includeInactive", "Include inactive objects", false, "true")),
                    Action("get_active", "Get the active scene summary."),
                    Action("get_loaded", "List all loaded scenes and their active state."),
                    Action("set_active", "Set the active scene by path or name.", false, false, Param("scenePath", "Loaded scene path", false), Param("sceneName", "Loaded scene name", false)),
                    Action("unload", "Unload a loaded additive scene by path or name.", false, true, Param("scenePath", "Loaded scene path", false), Param("sceneName", "Loaded scene name", false), Param("dryRun", "Return the planned action without mutating", false, "false")),
                    Action("wait_loaded", "Wait until a scene reaches the requested loaded state.", true, false, Param("scenePath", "Scene path", true), Param("timeoutMs", "Timeout in milliseconds", false, "60000"), Param("pollMs", "Minimum polling interval", false, "100")),
                    Action("new", "Create a new scene.", false, true, Param("setup", "Scene setup: default or empty", false, "default")),
                    Action("validate", "Run scene QA checks such as missing scripts, missing references, duplicate paths, and UI health.", false, false, Param("scenePath", "Optional saved scene path; defaults to active scene", false), Param("profile", "Validation profile: basic, ui, full", false, "basic"), Param("includeInactive", "Include inactive objects", false, "true"), Param("maxIssues", "Maximum number of issues to return", false, "100")),
                    Action("find_missing_scripts", "List missing script issues in the target scene.", false, false, Param("scenePath", "Optional saved scene path; defaults to active scene", false), Param("includeInactive", "Include inactive objects", false, "true"), Param("maxIssues", "Maximum number of issues to return", false, "100")),
                    Action("find_missing_references", "List missing object reference issues in the target scene.", false, false, Param("scenePath", "Optional saved scene path; defaults to active scene", false), Param("includeInactive", "Include inactive objects", false, "true"), Param("maxIssues", "Maximum number of issues to return", false, "100")),
                    Action("checkpoint_create", "Create a checkpoint for a saved scene asset.", false, true, Param("scenePath", "Saved scene path; defaults to active scene path", false), Param("name", "Optional checkpoint name", false), Param("message", "Optional checkpoint message", false)),
                    Action("checkpoint_list", "List checkpoints for a saved scene asset.", false, false, Param("scenePath", "Saved scene path; defaults to active scene path", false)),
                    Action("checkpoint_diff", "Compare a saved scene asset against a checkpoint or compare two checkpoints.", false, false, Param("scenePath", "Saved scene path; defaults to active scene path", false), Param("checkpointId", "Checkpoint ID to diff against current scene", false), Param("leftCheckpointId", "Left checkpoint ID for checkpoint-to-checkpoint diff", false), Param("rightCheckpointId", "Right checkpoint ID for checkpoint-to-checkpoint diff", false), Param("againstCurrent", "Compare checkpointId to current asset contents", false, "true")),
                    Action("checkpoint_restore", "Restore a saved scene asset from a checkpoint.", false, true, Param("scenePath", "Saved scene path; defaults to active scene path", false), Param("checkpointId", "Checkpoint ID to restore", true), Param("dryRun", "Return what would be restored without mutating", false, "false"))
                }
            };
        }

        private CommandResult LoadScene(CommandRequest request)
        {
            var scenePath = request.GetParam<string>("scenePath");
            if (string.IsNullOrEmpty(scenePath))
            {
                return CommandResult.Failure(request.id, "Missing 'scenePath' parameter");
            }

            var modeStr = request.GetParam("mode", "single");
            var mode = modeStr.ToLower() == "additive"
                ? OpenSceneMode.Additive
                : OpenSceneMode.Single;

            var scene = EditorSceneManager.OpenScene(scenePath, mode);

            return CommandResult.Success(request.id, new
            {
                scenePath = scenePath,
                sceneName = scene.name,
                loaded = scene.isLoaded
            });
        }

        private CommandResult SaveScene(CommandRequest request)
        {
            var saveAs = request.GetParam<string>("saveAs", null);

            Scene scene;
            bool saved;

            if (!string.IsNullOrEmpty(saveAs))
            {
                scene = SceneManager.GetActiveScene();
                saved = EditorSceneManager.SaveScene(scene, saveAs);
            }
            else
            {
                saved = EditorSceneManager.SaveOpenScenes();
                scene = SceneManager.GetActiveScene();
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                saved = saved
            });
        }

        private CommandResult GetHierarchy(CommandRequest request)
        {
            var depth = request.GetParam("depth", 3);
            var includeInactive = request.GetParam("includeInactive", true);

            var scene = SceneManager.GetActiveScene();
            var rootObjects = scene.GetRootGameObjects();
            var hierarchy = new List<HierarchyNode>();

            foreach (var root in rootObjects)
            {
                if (!includeInactive && !root.activeInHierarchy)
                {
                    continue;
                }

                hierarchy.Add(BuildHierarchyNode(root, depth, includeInactive));
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                rootCount = hierarchy.Count,
                hierarchy = hierarchy
            });
        }

        private CommandResult GetActiveScene(CommandRequest request)
        {
            var scene = SceneManager.GetActiveScene();

            return CommandResult.Success(request.id, new
            {
                name = scene.name,
                path = scene.path,
                isLoaded = scene.isLoaded,
                isDirty = scene.isDirty,
                rootCount = scene.rootCount
            });
        }

        private CommandResult GetLoadedScenes(CommandRequest request)
        {
            var activeScene = SceneManager.GetActiveScene();
            var loadedScenes = new List<object>();

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid())
                {
                    continue;
                }

                loadedScenes.Add(new
                {
                    name = scene.name,
                    path = scene.path,
                    handle = scene.handle,
                    isLoaded = scene.isLoaded,
                    isDirty = scene.isDirty,
                    rootCount = scene.rootCount,
                    isActive = scene.handle == activeScene.handle
                });
            }

            return CommandResult.Success(request.id, new
            {
                count = loadedScenes.Count,
                loadedScenes = loadedScenes,
                activeScene = new
                {
                    name = activeScene.name,
                    path = activeScene.path,
                    handle = activeScene.handle
                }
            });
        }

        private CommandResult WaitLoaded(CommandRequest request)
        {
            var scenePath = request.GetParam<string>("scenePath", null);
            if (string.IsNullOrWhiteSpace(scenePath))
            {
                return CommandResult.Failure(request.id, "scene wait_loaded requires 'scenePath'");
            }

            return CommandWaitScheduler.Register(request, "waiting_scene_loaded", $"Waiting for scene '{scenePath}'");
        }

        private CommandResult NewScene(CommandRequest request)
        {
            var setup = request.GetParam("setup", "default");
            var newSceneSetup = setup.ToLower() == "empty"
                ? NewSceneSetup.EmptyScene
                : NewSceneSetup.DefaultGameObjects;

            var scene = EditorSceneManager.NewScene(newSceneSetup, NewSceneMode.Single);

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                created = true
            });
        }

        private CommandResult SetActiveScene(CommandRequest request)
        {
            var scene = ResolveScene(request);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, "Provide a valid loaded scene via 'scenePath' or 'sceneName'");
            }

            if (!scene.isLoaded)
            {
                return CommandResult.Failure(request.id, $"Scene is not loaded: {scene.path}");
            }

            if (!SceneManager.SetActiveScene(scene))
            {
                return CommandResult.Failure(request.id, $"Failed to set active scene: {scene.path}");
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                isActive = true
            });
        }

        private CommandResult SaveAllScenes(CommandRequest request)
        {
            if (request.GetParam("dryRun", false))
            {
                return CommandResult.Success(request.id, new
                {
                    saved = false,
                    count = SceneManager.sceneCount,
                    dryRun = true
                });
            }

            var saved = EditorSceneManager.SaveOpenScenes();
            return CommandResult.Success(request.id, new
            {
                saved = saved,
                count = SceneManager.sceneCount
            });
        }

        private CommandResult UnloadScene(CommandRequest request)
        {
            var scene = ResolveScene(request);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, "Provide a valid loaded scene via 'scenePath' or 'sceneName'");
            }

            if (!scene.isLoaded)
            {
                return CommandResult.Failure(request.id, $"Scene is not loaded: {scene.path}");
            }

            if (SceneManager.sceneCount <= 1)
            {
                return CommandResult.Failure(request.id, "Cannot unload the only loaded scene");
            }

            var wasActive = scene.handle == SceneManager.GetActiveScene().handle;
            if (request.GetParam("dryRun", false))
            {
                return CommandResult.Success(request.id, new
                {
                    sceneName = scene.name,
                    scenePath = scene.path,
                    unloaded = false,
                    wasActive = wasActive,
                    dryRun = true
                });
            }

            if (!EditorSceneManager.CloseScene(scene, true))
            {
                return CommandResult.Failure(request.id, $"Failed to unload scene: {scene.path}");
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                unloaded = true,
                wasActive = wasActive
            });
        }

        private Scene ResolveScene(CommandRequest request)
        {
            var scenePath = request.GetParam<string>("scenePath", null);
            if (!string.IsNullOrWhiteSpace(scenePath))
            {
                return SceneManager.GetSceneByPath(scenePath);
            }

            var sceneName = request.GetParam<string>("sceneName", null);
            if (!string.IsNullOrWhiteSpace(sceneName))
            {
                return SceneManager.GetSceneByName(sceneName);
            }

            return default;
        }

        private CommandResult ValidateScene(CommandRequest request)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            var profile = request.GetParam("profile", "basic");
            var includeInactive = request.GetParam("includeInactive", true);
            var maxIssues = Math.Max(1, request.GetParam("maxIssues", 100));
            var roots = scene.GetRootGameObjects();
            var issues = HierarchyQaAnalyzer.AnalyzeSceneRoots(roots, profile, includeInactive, maxIssues);
            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                profile = profile,
                includeInactive = includeInactive,
                issueCount = issues.Count,
                issues = issues
            });
        }

        private CommandResult FindSceneIssues(CommandRequest request, string code)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            var includeInactive = request.GetParam("includeInactive", true);
            var maxIssues = Math.Max(1, request.GetParam("maxIssues", 100));
            var profile = code == "component.missing_reference" ? "full" : "basic";
            var roots = scene.GetRootGameObjects();
            var issues = HierarchyQaAnalyzer.AnalyzeSceneRoots(roots, profile, includeInactive, maxIssues)
                .FindAll(issue => string.Equals(issue.code, code, StringComparison.Ordinal));

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                issueCode = code,
                issueCount = issues.Count,
                issues = issues
            });
        }

        private CommandResult CreateCheckpoint(CommandRequest request)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            if (string.IsNullOrWhiteSpace(scene.path))
            {
                return CommandResult.Failure(request.id, "Checkpoint only supports saved scene assets");
            }

            var metadata = CheckpointStore.Create("scene", scene.path, request.GetParam<string>("name", null), request.GetParam<string>("message", null));
            return CommandResult.Success(request.id, metadata);
        }

        private CommandResult ListCheckpoints(CommandRequest request)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            if (string.IsNullOrWhiteSpace(scene.path))
            {
                return CommandResult.Failure(request.id, "Checkpoint only supports saved scene assets");
            }

            var checkpoints = CheckpointStore.List("scene", scene.path);
            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                count = checkpoints.Count,
                checkpoints = checkpoints
            });
        }

        private CommandResult DiffCheckpoint(CommandRequest request)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            if (string.IsNullOrWhiteSpace(scene.path))
            {
                return CommandResult.Failure(request.id, "Checkpoint only supports saved scene assets");
            }

            var againstCurrent = request.GetParam("againstCurrent", true);
            CheckpointStore.CheckpointDiffResult diff;
            if (againstCurrent)
            {
                var checkpointId = request.GetParam<string>("checkpointId", null);
                if (string.IsNullOrWhiteSpace(checkpointId))
                {
                    return CommandResult.Failure(request.id, "checkpoint_diff against current requires 'checkpointId'");
                }

                diff = CheckpointStore.DiffAgainstCurrent("scene", scene.path, checkpointId);
            }
            else
            {
                var leftCheckpointId = request.GetParam<string>("leftCheckpointId", null);
                var rightCheckpointId = request.GetParam<string>("rightCheckpointId", null);
                if (string.IsNullOrWhiteSpace(leftCheckpointId) || string.IsNullOrWhiteSpace(rightCheckpointId))
                {
                    return CommandResult.Failure(request.id, "checkpoint_diff requires 'leftCheckpointId' and 'rightCheckpointId' when againstCurrent is false");
                }

                diff = CheckpointStore.DiffCheckpoints("scene", scene.path, leftCheckpointId, rightCheckpointId);
            }

            return CommandResult.Success(request.id, diff);
        }

        private CommandResult RestoreCheckpoint(CommandRequest request)
        {
            var scene = ResolveSceneForValidation(request, out var error);
            if (!scene.IsValid())
            {
                return CommandResult.Failure(request.id, error ?? "Scene not found");
            }

            if (string.IsNullOrWhiteSpace(scene.path))
            {
                return CommandResult.Failure(request.id, "Checkpoint only supports saved scene assets");
            }

            var checkpointId = request.GetParam<string>("checkpointId", null);
            if (string.IsNullOrWhiteSpace(checkpointId))
            {
                return CommandResult.Failure(request.id, "checkpoint_restore requires 'checkpointId'");
            }

            var dryRun = request.GetParam("dryRun", false);
            var metadata = CheckpointStore.Restore("scene", scene.path, checkpointId, dryRun);
            if (!dryRun)
            {
                AssetDatabase.ImportAsset(scene.path, ImportAssetOptions.ForceUpdate);
                if (string.Equals(SceneManager.GetActiveScene().path, scene.path, StringComparison.OrdinalIgnoreCase))
                {
                    EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
                }
            }

            return CommandResult.Success(request.id, new
            {
                scenePath = scene.path,
                checkpoint = metadata,
                restored = !dryRun,
                dryRun = dryRun
            });
        }

        private Scene ResolveSceneForValidation(CommandRequest request, out string error)
        {
            error = null;
            var scenePath = request.GetParam<string>("scenePath", null);
            if (!string.IsNullOrWhiteSpace(scenePath))
            {
                var loadedScene = SceneManager.GetSceneByPath(scenePath);
                if (loadedScene.IsValid())
                {
                    return loadedScene;
                }

                if (System.IO.File.Exists(scenePath))
                {
                    var opened = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    return opened;
                }

                error = $"Scene path not found: {scenePath}";
                return default;
            }

            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                error = "Active scene not found";
                return default;
            }

            return activeScene;
        }

        private static CommandActionMetadata Action(string name, string description, bool isAsync = false, bool destructive = false, params CommandParameterMetadata[] parameters)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                isAsync = isAsync,
                destructive = destructive,
                parameters = parameters
            };
        }

        private static CommandParameterMetadata Param(string name, string description, bool required, string defaultValue = null)
        {
            return new CommandParameterMetadata
            {
                name = name,
                description = description,
                required = required,
                defaultValue = defaultValue
            };
        }

        private HierarchyNode BuildHierarchyNode(GameObject go, int remainingDepth, bool includeInactive)
        {
            var entry = SceneGameObjectResolver.GetEntry(go);
            var node = new HierarchyNode
            {
                name = go.name,
                path = entry?.Path ?? SceneGameObjectResolver.GetHierarchyPath(go),
                parentPath = entry?.ParentPath,
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                active = go.activeSelf,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                depth = entry?.Depth ?? GetDepth(go.transform),
                scenePath = entry?.ScenePath ?? go.scene.path,
                isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(go),
                components = new List<string>()
            };

            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null)
                {
                    node.components.Add(component.GetType().Name);
                }
            }

            if (remainingDepth > 0 && go.transform.childCount > 0)
            {
                node.children = new List<HierarchyNode>();

                foreach (Transform child in go.transform)
                {
                    if (!includeInactive && !child.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    node.children.Add(BuildHierarchyNode(child.gameObject, remainingDepth - 1, includeInactive));
                }
            }

            return node;
        }

        private int GetDepth(Transform transform)
        {
            var depth = 0;
            while (transform != null && transform.parent != null)
            {
                depth++;
                transform = transform.parent;
            }

            return depth;
        }

        [Serializable]
        private class HierarchyNode
        {
            public string name;
            public string path;
            public string parentPath;
            public int instanceId;
            public string globalId;
            public bool active;
            public bool activeSelf;
            public bool activeInHierarchy;
            public int depth;
            public string scenePath;
            public bool isPrefabInstance;
            public List<string> components;
            public List<HierarchyNode> children;
        }
    }
}
