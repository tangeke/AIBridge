using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    /// <summary>
    /// Editor operations: undo, redo, compile, play mode control
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class EditorCommand : ICommand, ICommandMetadataProvider
    {
        public string Type => "editor";
        public bool RequiresRefresh => false;  // Editor commands handle refresh internally if needed

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "editor",
                supportsAsync = true,
                destructive = true,
                actions = new[]
                {
                    Action("undo", "Perform one or more undo operations."),
                    Action("redo", "Perform one or more redo operations."),
                    Action("compile", "Redirect to the compile command for backward compatibility.", isAsync: true),
                    Action("refresh", "Refresh the asset database."),
                    Action("play", "Enter play mode.", destructive: true),
                    Action("stop", "Exit play mode.", destructive: true),
                    Action("pause", "Pause or unpause the editor."),
                    Action("get_state", "Get the current editor state."),
                    Action("wait", "Wait for editor state conditions.", isAsync: true),
                    Action("get_context", "Get a broader editor, scene, prefab, and selection context snapshot."),
                    Action("diagnostics", "Get bridge and watcher diagnostics."),
                    Action("ping", "Cheap health check for round-trip latency and watcher availability."),
                    Action("log", "Write a message to the Unity console.")
                }
            };
        }

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "undo");

            try
            {
                switch (action.ToLower())
                {
                    case "undo":
                        return Undo(request);
                    case "redo":
                        return Redo(request);
                    case "compile":
                        // Redirect to CompileCommand for backward compatibility
                        return RedirectToCompileCommand(request);
                    case "refresh":
                        return Refresh(request);
                    case "play":
                        return Play(request);
                    case "stop":
                        return Stop(request);
                    case "pause":
                        return Pause(request);
                    case "get_state":
                        return GetState(request);
                    case "wait":
                        return Wait(request);
                    case "get_context":
                        return GetContext(request);
                    case "diagnostics":
                        return GetDiagnostics(request);
                    case "ping":
                        return Ping(request);
                    case "log":
                        return Log(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: undo, redo, compile, refresh, play, stop, pause, get_state, wait, get_context, diagnostics, ping, log");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        private CommandResult Undo(CommandRequest request)
        {
            var count = request.GetParam("count", 1);

            for (var i = 0; i < count; i++)
            {
                UnityEditor.Undo.PerformUndo();
            }

            return CommandResult.Success(request.id, new
            {
                action = "undo",
                count = count
            });
        }

        private CommandResult Redo(CommandRequest request)
        {
            var count = request.GetParam("count", 1);

            for (var i = 0; i < count; i++)
            {
                UnityEditor.Undo.PerformRedo();
            }

            return CommandResult.Success(request.id, new
            {
                action = "redo",
                count = count
            });
        }

        /// <summary>
        /// Redirect compile action to CompileCommand for backward compatibility.
        /// The new CompileCommand provides more features (status polling, dotnet build).
        /// </summary>
        private CommandResult RedirectToCompileCommand(CommandRequest request)
        {
            // Create a new request for CompileCommand with action=start
            var compileRequest = new CommandRequest
            {
                id = request.id,
                type = "compile",
                @params = new System.Collections.Generic.Dictionary<string, object>
                {
                    { "action", "start" }
                }
            };

            var compileCommand = new CompileCommand();
            return compileCommand.Execute(compileRequest);
        }

        private CommandResult Refresh(CommandRequest request)
        {
            var forceUpdate = request.GetParam("forceUpdate", false);
            var options = forceUpdate
                ? ImportAssetOptions.ForceUpdate
                : ImportAssetOptions.Default;

            AssetDatabase.Refresh(options);

            return CommandResult.Success(request.id, new
            {
                action = "refresh",
                forceUpdate = forceUpdate
            });
        }

        private CommandResult Play(CommandRequest request)
        {
            if (EditorApplication.isPlaying)
            {
                return CommandResult.Success(request.id, new
                {
                    action = "play",
                    alreadyPlaying = true
                });
            }

            EditorApplication.isPlaying = true;

            return CommandResult.Success(request.id, new
            {
                action = "play",
                started = true
            });
        }

        private CommandResult Stop(CommandRequest request)
        {
            if (!EditorApplication.isPlaying)
            {
                return CommandResult.Success(request.id, new
                {
                    action = "stop",
                    alreadyStopped = true
                });
            }

            EditorApplication.isPlaying = false;

            return CommandResult.Success(request.id, new
            {
                action = "stop",
                stopped = true
            });
        }

        private CommandResult Pause(CommandRequest request)
        {
            var toggle = request.GetParam("toggle", true);

            if (toggle)
            {
                EditorApplication.isPaused = !EditorApplication.isPaused;
            }
            else
            {
                var pause = request.GetParam("pause", true);
                EditorApplication.isPaused = pause;
            }

            return CommandResult.Success(request.id, new
            {
                action = "pause",
                isPaused = EditorApplication.isPaused
            });
        }

        private CommandResult GetState(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating,
                applicationPath = EditorApplication.applicationPath,
                applicationContentsPath = EditorApplication.applicationContentsPath
            });
        }

        private CommandResult Ping(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                ok = true,
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating,
                watcherBackend = AIBridge.WatcherBackend
            });
        }

        private CommandResult Wait(CommandRequest request)
        {
            var hasAnyCondition = request.HasParam("playmode") || request.HasParam("compile") || request.HasParam("domainReload");
            if (!hasAnyCondition)
            {
                return CommandResult.Failure(request.id, "editor wait requires at least one of 'playmode', 'compile', or 'domainReload'");
            }

            return CommandWaitScheduler.Register(request, "waiting_editor_state", "Waiting for editor state");
        }

        private CommandResult GetContext(CommandRequest request)
        {
            var activeScene = SceneManager.GetActiveScene();
            var loadedScenes = Enumerable.Range(0, SceneManager.sceneCount)
                .Select(index => SceneManager.GetSceneAt(index))
                .Where(scene => scene.IsValid())
                .Select(scene => (object)new
                {
                    name = scene.name,
                    path = scene.path,
                    handle = scene.handle,
                    isLoaded = scene.isLoaded,
                    isDirty = scene.isDirty,
                    rootCount = scene.rootCount,
                    isActive = scene.handle == activeScene.handle
                })
                .ToArray();

            var prefabStage = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            var activeObject = Selection.activeObject;
            var activeGameObject = Selection.activeGameObject;
            var selectionEntry = activeGameObject != null ? SceneGameObjectResolver.GetEntry(activeGameObject) : null;
            var selectedAssetPath = activeObject != null ? AssetDatabase.GetAssetPath(activeObject) : null;

            return CommandResult.Success(request.id, new
            {
                editor = new
                {
                    isPlaying = EditorApplication.isPlaying,
                    isPaused = EditorApplication.isPaused,
                    isCompiling = EditorApplication.isCompiling,
                    isUpdating = EditorApplication.isUpdating,
                    domainReloadPending = EditorApplication.isCompiling || EditorApplication.isUpdating,
                    watcherBackend = AIBridge.WatcherBackend
                },
                activeScene = new
                {
                    name = activeScene.name,
                    path = activeScene.path,
                    handle = activeScene.handle,
                    isLoaded = activeScene.isLoaded,
                    isDirty = activeScene.isDirty,
                    rootCount = activeScene.rootCount
                },
                loadedScenes = loadedScenes,
                prefabStage = new
                {
                    isOpen = prefabStage != null,
                    assetPath = prefabStage?.assetPath,
                    prefabName = prefabStage?.prefabContentsRoot != null ? prefabStage.prefabContentsRoot.name : null,
                    sceneName = prefabStage != null ? prefabStage.scene.name : null,
                    scenePath = prefabStage != null ? prefabStage.scene.path : null,
                    sceneHandle = prefabStage != null && prefabStage.scene.IsValid() ? prefabStage.scene.handle : -1,
                    rootCount = prefabStage != null && prefabStage.scene.IsValid() && prefabStage.scene.isLoaded ? prefabStage.scene.rootCount : 0
                },
                selection = BuildSelectionContext(activeObject, activeGameObject, selectionEntry, selectedAssetPath)
            });
        }

        private CommandResult GetDiagnostics(CommandRequest request)
        {
            var bridgeDirectory = AIBridge.BridgeDirectory;
            var commandsDir = Path.Combine(bridgeDirectory, "commands");
            var resultsDir = Path.Combine(bridgeDirectory, "results");
            var controlDir = Path.Combine(bridgeDirectory, "control");

            var recentResultFiles = Directory.Exists(resultsDir)
                ? Directory.GetFiles(resultsDir, "*.json")
                    .Select(path => new FileInfo(path))
                    .OrderByDescending(info => info.LastWriteTimeUtc)
                    .Take(5)
                    .Select(info => (object)new
                    {
                        name = info.Name,
                        lastWriteUtc = info.LastWriteTimeUtc.ToString("O"),
                        size = info.Length
                    })
                    .ToArray()
                : Array.Empty<object>();

            return CommandResult.Success(request.id, new
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating,
                domainReloadPending = EditorApplication.isCompiling || EditorApplication.isUpdating,
                watcherBackend = AIBridge.WatcherBackend,
                watcher = AIBridge.WatcherDiagnostics,
                bridgeDirectory = bridgeDirectory,
                directories = new
                {
                    commands = new
                    {
                        path = commandsDir,
                        exists = Directory.Exists(commandsDir),
                        jsonCount = Directory.Exists(commandsDir) ? Directory.GetFiles(commandsDir, "*.json").Length : 0,
                        errorCount = Directory.Exists(commandsDir) ? Directory.GetFiles(commandsDir, "*.error").Length : 0
                    },
                    results = new
                    {
                        path = resultsDir,
                        exists = Directory.Exists(resultsDir),
                        jsonCount = Directory.Exists(resultsDir) ? Directory.GetFiles(resultsDir, "*.json").Length : 0
                    },
                    control = new
                    {
                        path = controlDir,
                        exists = Directory.Exists(controlDir),
                        jsonCount = Directory.Exists(controlDir) ? Directory.GetFiles(controlDir, "*.json").Length : 0,
                        errorCount = Directory.Exists(controlDir) ? Directory.GetFiles(controlDir, "*.error").Length : 0
                    }
                },
                recentResults = recentResultFiles
            });
        }

        private CommandResult Log(CommandRequest request)
        {
            var message = request.GetParam<string>("message");
            if (string.IsNullOrEmpty(message))
            {
                return CommandResult.Failure(request.id, "Parameter 'message' is required");
            }

            var logType = request.GetParam("logType", "Log");

            switch (logType.ToLower())
            {
                case "warning":
                    UnityEngine.Debug.LogWarning($"[AIBridge] {message}");
                    break;
                case "error":
                    UnityEngine.Debug.LogError($"[AIBridge] {message}");
                    break;
                default:
                    UnityEngine.Debug.Log($"[AIBridge] {message}");
                    break;
            }

            return CommandResult.Success(request.id, new
            {
                action = "log",
                message = message,
                logType = logType
            });
        }

        private object BuildSelectionContext(UnityEngine.Object activeObject, GameObject activeGameObject, SceneGameObjectResolver.SceneGameObjectEntry selectionEntry, string selectedAssetPath)
        {
            if (activeObject == null)
            {
                return new
                {
                    count = Selection.objects.Length,
                    activeObject = (string)null,
                    activeType = (string)null,
                    instanceId = 0,
                    scopeKind = "none",
                    scopePath = (string)null,
                    scenePath = (string)null,
                    hierarchyPath = (string)null,
                    globalId = (string)null,
                    assetPath = (string)null
                };
            }

            if (activeGameObject != null)
            {
                var scopeKind = selectionEntry != null && selectionEntry.IsPrefabStageObject
                    ? "prefabStage"
                    : selectionEntry != null && selectionEntry.IsDontDestroyOnLoadObject
                        ? "ddol"
                        : "scene";

                var scopePath = selectionEntry != null && selectionEntry.IsPrefabStageObject
                    ? selectionEntry.ScenePath
                    : selectionEntry != null && selectionEntry.IsDontDestroyOnLoadObject
                        ? "DontDestroyOnLoad"
                        : selectionEntry?.ScenePath ?? activeGameObject.scene.path;

                return new
                {
                    count = Selection.objects.Length,
                    activeObject = activeObject.name,
                    activeType = activeObject.GetType().Name,
                    instanceId = activeObject.GetInstanceID(),
                    scopeKind = scopeKind,
                    scopePath = scopePath,
                    scenePath = selectionEntry?.ScenePath ?? activeGameObject.scene.path,
                    hierarchyPath = selectionEntry?.Path ?? SceneGameObjectResolver.GetHierarchyPath(activeGameObject),
                    globalId = selectionEntry?.GlobalId ?? SceneGameObjectResolver.GetGlobalId(activeGameObject),
                    assetPath = string.IsNullOrWhiteSpace(selectedAssetPath) ? null : selectedAssetPath
                };
            }

            return new
            {
                count = Selection.objects.Length,
                activeObject = activeObject.name,
                activeType = activeObject.GetType().Name,
                instanceId = activeObject.GetInstanceID(),
                scopeKind = string.IsNullOrWhiteSpace(selectedAssetPath) ? "editorObject" : "asset",
                scopePath = string.IsNullOrWhiteSpace(selectedAssetPath) ? activeObject.GetType().Name : selectedAssetPath,
                scenePath = (string)null,
                hierarchyPath = (string)null,
                globalId = (string)null,
                assetPath = string.IsNullOrWhiteSpace(selectedAssetPath) ? null : selectedAssetPath
            };
        }

        private static CommandActionMetadata Action(string name, string description, bool isAsync = false, bool destructive = false)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                isAsync = isAsync,
                destructive = destructive
            };
        }
    }
}
