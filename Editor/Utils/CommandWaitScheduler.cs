using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    [InitializeOnLoad]
    internal static class CommandWaitScheduler
    {
        private static readonly object PendingLock = new object();
        private static readonly List<PendingWait> PendingWaits = new List<PendingWait>();

        static CommandWaitScheduler()
        {
            EditorApplication.update -= PollPendingWaits;
            EditorApplication.update += PollPendingWaits;
            LoadPendingWaitsFromDisk();
        }

        internal static CommandResult Register(CommandRequest request, string phase, string message)
        {
            if (request == null)
            {
                return CommandResult.Failure(null, "Wait request was null");
            }

            var pending = new PendingWait
            {
                Request = CloneRequest(request),
                RegisteredAtUtc = DateTime.UtcNow
            };

            lock (PendingLock)
            {
                PendingWaits.RemoveAll(item => item.Request != null && item.Request.id == request.id);
                PendingWaits.Add(pending);
            }

            SavePendingWait(pending);
            WriteRunningStatus(pending, phase, 0.1d, message);
            return null;
        }

        private static void PollPendingWaits()
        {
            PendingWait[] snapshot;

            lock (PendingLock)
            {
                if (PendingWaits.Count == 0)
                {
                    return;
                }

                snapshot = PendingWaits.ToArray();
            }

            var nowUtc = DateTime.UtcNow;
            var completed = new List<PendingWait>();

            foreach (var pending in snapshot)
            {
                if (pending?.Request == null)
                {
                    completed.Add(pending);
                    continue;
                }

                if (IsCancellationRequested(pending.Request.id, out var cancellationReason))
                {
                    var cancelled = CommandResult.Cancelled(pending.Request.id, cancellationReason ?? "Wait cancelled");
                    cancelled.type = pending.Request.type;
                    cancelled.phase = "cancelled";
                    cancelled.lastMessage = cancellationReason ?? "Wait cancelled";
                    cancelled.data = BuildCurrentStateSnapshot(pending.Request, nowUtc, false);
                    WriteAsyncResult(pending.Request, cancelled);
                    completed.Add(pending);
                    continue;
                }

                var pollMs = GetPollMs(pending.Request);
                if (pending.LastEvaluationUtc != default &&
                    (nowUtc - pending.LastEvaluationUtc).TotalMilliseconds < pollMs)
                {
                    continue;
                }

                pending.LastEvaluationUtc = nowUtc;
                var evaluation = Evaluate(pending.Request, nowUtc);
                if (!string.IsNullOrEmpty(evaluation.Error))
                {
                    WriteAsyncResult(pending.Request, CommandResult.Failure(pending.Request.id, evaluation.Error));
                    completed.Add(pending);
                    continue;
                }

                if (evaluation.Matched)
                {
                    var success = CommandResult.Success(pending.Request.id, evaluation.Data);
                    success.type = pending.Request.type;
                    success.phase = evaluation.Phase;
                    success.lastMessage = evaluation.Message;
                    WriteAsyncResult(pending.Request, success);
                    completed.Add(pending);
                    continue;
                }

                if ((nowUtc - pending.RegisteredAtUtc).TotalMilliseconds >= GetTimeoutMs(pending.Request))
                {
                    var timeout = new CommandResult
                    {
                        id = pending.Request.id,
                        type = pending.Request.type,
                        success = false,
                        status = CommandStatus.Timeout,
                        error = $"Timeout waiting for {pending.Request.type} {pending.Request.GetParam<string>("action", null)}",
                        data = evaluation.Data,
                        phase = "timeout",
                        progress = 1d,
                        lastMessage = evaluation.Message,
                        lastHeartbeatUtc = nowUtc.ToString("O"),
                        completedAtUtc = nowUtc.ToString("O")
                    };
                    WriteAsyncResult(pending.Request, timeout);
                    completed.Add(pending);
                    continue;
                }

                if ((nowUtc - pending.LastHeartbeatWriteUtc).TotalSeconds >= 1)
                {
                    pending.LastHeartbeatWriteUtc = nowUtc;
                    var timeoutMs = GetTimeoutMs(pending.Request);
                    var elapsedMs = Math.Max(0d, (nowUtc - pending.RegisteredAtUtc).TotalMilliseconds);
                    var progress = timeoutMs <= 0
                        ? 0.5d
                        : Math.Min(0.95d, Math.Max(0.05d, elapsedMs / timeoutMs));
                    WriteRunningStatus(pending, evaluation.Phase, progress, evaluation.Message);
                }
            }

            if (completed.Count == 0)
            {
                return;
            }

            lock (PendingLock)
            {
                foreach (var pending in completed)
                {
                    PendingWaits.Remove(pending);
                }
            }

            foreach (var pending in completed)
            {
                if (pending?.Request != null)
                {
                    DeletePendingWait(pending.Request.id);
                }
            }
        }

        private static WaitEvaluation Evaluate(CommandRequest request, DateTime nowUtc)
        {
            var action = request.GetParam<string>("action", null);
            switch (request.type)
            {
                case "editor":
                    if (string.Equals(action, "wait", StringComparison.OrdinalIgnoreCase))
                    {
                        return EvaluateEditorWait(request, nowUtc);
                    }
                    break;
                case "scene":
                    if (string.Equals(action, "wait_loaded", StringComparison.OrdinalIgnoreCase))
                    {
                        return EvaluateSceneWait(request, nowUtc);
                    }
                    break;
                case "prefab_stage":
                    if (string.Equals(action, "wait_opened", StringComparison.OrdinalIgnoreCase))
                    {
                        return EvaluatePrefabStageWait(request, nowUtc);
                    }
                    break;
            }

            return new WaitEvaluation
            {
                Error = $"Unsupported wait command: {request.type} {action}"
            };
        }

        private static WaitEvaluation EvaluateEditorWait(CommandRequest request, DateTime nowUtc)
        {
            var waitPlayMode = request.HasParam("playmode");
            var waitCompile = request.HasParam("compile");
            var waitDomainReload = request.HasParam("domainReload");

            if (!waitPlayMode && !waitCompile && !waitDomainReload)
            {
                return new WaitEvaluation
                {
                    Error = "editor wait requires at least one of 'playmode', 'compile', or 'domainReload'"
                };
            }

            var targetPlayMode = request.GetParam("playmode", false);
            var targetCompile = request.GetParam("compile", false);
            var targetDomainReload = request.GetParam("domainReload", false);
            var currentDomainReload = EditorApplication.isCompiling || EditorApplication.isUpdating;

            var matched = (!waitPlayMode || EditorApplication.isPlaying == targetPlayMode)
                          && (!waitCompile || EditorApplication.isCompiling == targetCompile)
                          && (!waitDomainReload || currentDomainReload == targetDomainReload);

            var data = new
            {
                action = "wait",
                elapsedMs = (long)Math.Max(0d, (nowUtc - GetRegisteredAtUtc(request.id, nowUtc)).TotalMilliseconds),
                conditions = new
                {
                    playmode = waitPlayMode ? (bool?)targetPlayMode : null,
                    compile = waitCompile ? (bool?)targetCompile : null,
                    domainReload = waitDomainReload ? (bool?)targetDomainReload : null
                },
                state = new
                {
                    isPlaying = EditorApplication.isPlaying,
                    isPaused = EditorApplication.isPaused,
                    isCompiling = EditorApplication.isCompiling,
                    isUpdating = EditorApplication.isUpdating,
                    domainReloadPending = currentDomainReload
                }
            };

            return new WaitEvaluation
            {
                Matched = matched,
                Phase = matched ? "wait_satisfied" : "waiting_editor_state",
                Message = matched
                    ? "Editor wait conditions satisfied"
                    : $"Waiting for editor state: playmode={EditorApplication.isPlaying}, compile={EditorApplication.isCompiling}, domainReload={currentDomainReload}",
                Data = data
            };
        }

        private static WaitEvaluation EvaluateSceneWait(CommandRequest request, DateTime nowUtc)
        {
            var scenePath = NormalizePath(request.GetParam<string>("scenePath", null));
            if (string.IsNullOrWhiteSpace(scenePath))
            {
                return new WaitEvaluation
                {
                    Error = "scene wait_loaded requires 'scenePath'"
                };
            }

            var targetLoaded = request.GetParam("loaded", true);
            var requireActive = request.GetParam("active", false);

            Scene matchedScene = default;
            var found = false;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid())
                {
                    continue;
                }

                if (string.Equals(NormalizePath(scene.path), scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    matchedScene = scene;
                    found = true;
                    break;
                }
            }

            var isLoaded = found && matchedScene.isLoaded;
            var isActive = found && matchedScene.handle == SceneManager.GetActiveScene().handle;
            var matched = targetLoaded
                ? isLoaded && (!requireActive || isActive)
                : (!found || !isLoaded);

            var data = new
            {
                action = "wait_loaded",
                scenePath = scenePath,
                elapsedMs = (long)Math.Max(0d, (nowUtc - GetRegisteredAtUtc(request.id, nowUtc)).TotalMilliseconds),
                target = new
                {
                    loaded = targetLoaded,
                    active = requireActive
                },
                state = new
                {
                    found = found,
                    isLoaded = isLoaded,
                    isActive = isActive,
                    name = found ? matchedScene.name : null,
                    path = found ? matchedScene.path : null,
                    handle = found ? matchedScene.handle : -1
                }
            };

            return new WaitEvaluation
            {
                Matched = matched,
                Phase = matched ? "wait_satisfied" : "waiting_scene_loaded",
                Message = matched
                    ? $"Scene wait satisfied: {scenePath}"
                    : $"Waiting for scene '{scenePath}' loaded={targetLoaded}, active={requireActive}",
                Data = data
            };
        }

        private static WaitEvaluation EvaluatePrefabStageWait(CommandRequest request, DateTime nowUtc)
        {
            var targetOpened = request.GetParam("opened", true);
            var requestedPrefabPath = NormalizePath(request.GetParam<string>("prefabPath", null) ?? request.GetParam<string>("assetPath", null));
            var stage = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            var currentStagePath = NormalizePath(stage?.assetPath);
            var isOpen = stage != null;
            var samePrefab = !string.IsNullOrWhiteSpace(requestedPrefabPath) &&
                             string.Equals(currentStagePath, requestedPrefabPath, StringComparison.OrdinalIgnoreCase);

            var matched = targetOpened
                ? (isOpen && (string.IsNullOrWhiteSpace(requestedPrefabPath) || samePrefab))
                : (!isOpen || (!string.IsNullOrWhiteSpace(requestedPrefabPath) && !samePrefab));

            var data = new
            {
                action = "wait_opened",
                prefabAssetPath = stage?.assetPath,
                requestedPrefabPath = requestedPrefabPath,
                elapsedMs = (long)Math.Max(0d, (nowUtc - GetRegisteredAtUtc(request.id, nowUtc)).TotalMilliseconds),
                target = new
                {
                    opened = targetOpened
                },
                state = new
                {
                    isOpen = isOpen,
                    stageSceneHandle = stage != null && stage.scene.IsValid() ? stage.scene.handle : -1,
                    stageSceneName = stage?.scene.name,
                    prefabContentsRootName = stage?.prefabContentsRoot != null ? stage.prefabContentsRoot.name : null,
                    matchesRequestedPrefab = samePrefab
                }
            };

            return new WaitEvaluation
            {
                Matched = matched,
                Phase = matched ? "wait_satisfied" : "waiting_prefab_stage",
                Message = matched
                    ? "Prefab Stage wait satisfied"
                    : $"Waiting for Prefab Stage opened={targetOpened}" + (string.IsNullOrWhiteSpace(requestedPrefabPath) ? string.Empty : $" prefab='{requestedPrefabPath}'"),
                Data = data
            };
        }

        private static object BuildCurrentStateSnapshot(CommandRequest request, DateTime nowUtc, bool includeMessage)
        {
            var evaluation = Evaluate(request, nowUtc);
            if (!includeMessage || evaluation.Data == null)
            {
                return evaluation.Data;
            }

            return new
            {
                current = evaluation.Data,
                message = evaluation.Message
            };
        }

        private static bool IsCancellationRequested(string commandId, out string reason)
        {
            reason = null;

            var existing = ReadExistingResult(commandId);
            if (existing?.cancellationRequested == true)
            {
                reason = existing.cancellationReason;
                return true;
            }

            return false;
        }

        private static int GetTimeoutMs(CommandRequest request)
        {
            var timeoutMs = request.GetParam("timeoutMs", request.timeout > 0 ? request.timeout : 60000);
            return Math.Max(100, timeoutMs);
        }

        private static int GetPollMs(CommandRequest request)
        {
            return Math.Max(10, request.GetParam("pollMs", 100));
        }

        private static DateTime GetRegisteredAtUtc(string commandId, DateTime fallback)
        {
            lock (PendingLock)
            {
                for (var i = 0; i < PendingWaits.Count; i++)
                {
                    var pending = PendingWaits[i];
                    if (pending?.Request != null && pending.Request.id == commandId)
                    {
                        return pending.RegisteredAtUtc;
                    }
                }
            }

            return fallback;
        }

        private static bool WriteAsyncResult(CommandRequest request, CommandResult result)
        {
            try
            {
                var existing = ReadExistingResult(request.id);
                var nowUtc = DateTime.UtcNow.ToString("O");

                result.id = request.id;
                result.type = string.IsNullOrEmpty(result.type) ? request.type : result.type;
                result.clientId = string.IsNullOrEmpty(result.clientId) ? request.clientId : result.clientId;
                result.sessionId = string.IsNullOrEmpty(result.sessionId) ? request.sessionId : result.sessionId;
                result.batchId = string.IsNullOrEmpty(result.batchId) ? request.batchId : result.batchId;
                result.parentId = string.IsNullOrEmpty(result.parentId) ? request.parentId : result.parentId;
                result.submittedAtUtc = string.IsNullOrEmpty(result.submittedAtUtc) ? request.submittedAtUtc : result.submittedAtUtc;
                result.queuedAtUtc = string.IsNullOrEmpty(result.queuedAtUtc) ? existing?.queuedAtUtc : result.queuedAtUtc;
                result.startedAtUtc = string.IsNullOrEmpty(result.startedAtUtc) ? existing?.startedAtUtc ?? nowUtc : result.startedAtUtc;
                result.completedAtUtc = CommandStatus.IsTerminal(result.status)
                    ? (string.IsNullOrEmpty(result.completedAtUtc) ? nowUtc : result.completedAtUtc)
                    : null;
                result.phase = string.IsNullOrEmpty(result.phase) ? result.status : result.phase;
                result.progress = result.progress ?? (CommandStatus.IsTerminal(result.status) ? 1d : 0.5d);
                result.lastHeartbeatUtc = string.IsNullOrEmpty(result.lastHeartbeatUtc) ? nowUtc : result.lastHeartbeatUtc;
                result.cancellable = request.cancellable;
                result.cancellationRequested = existing?.cancellationRequested == true || result.cancellationRequested;
                result.cancellationReason = string.IsNullOrEmpty(result.cancellationReason) ? existing?.cancellationReason : result.cancellationReason;
                result.metadata = result.metadata ?? (request.metadata != null ? new Dictionary<string, object>(request.metadata) : existing?.metadata);

                var resultsDir = Path.Combine(AIBridge.BridgeDirectory, "results");
                if (!Directory.Exists(resultsDir))
                {
                    Directory.CreateDirectory(resultsDir);
                }

                var filePath = Path.Combine(resultsDir, $"{request.id}.json");
            var json = JsonConvert.SerializeObject(result, Formatting.None, new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                });
                WriteTextAtomically(filePath, json);
                return true;
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogError($"Failed to write async wait result for {request.id}: {ex.Message}");
                return false;
            }
        }

        private static CommandResult ReadExistingResult(string commandId)
        {
            try
            {
                var path = Path.Combine(AIBridge.BridgeDirectory, "results", $"{commandId}.json");
                if (!File.Exists(path))
                {
                    return null;
                }

                return JsonConvert.DeserializeObject<CommandResult>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                return null;
            }
        }

        private static void WriteRunningStatus(PendingWait pending, string phase, double progress, string message)
        {
            if (pending?.Request == null)
            {
                return;
            }

            var status = ReadExistingResult(pending.Request.id) ?? CommandResult.CreateStatus(pending.Request, CommandStatus.Running);
            status.id = pending.Request.id;
            status.type = pending.Request.type;
            status.clientId = pending.Request.clientId;
            status.sessionId = pending.Request.sessionId;
            status.batchId = pending.Request.batchId;
            status.parentId = pending.Request.parentId;
            status.submittedAtUtc = pending.Request.submittedAtUtc;
            status.status = CommandStatus.Running;
            status.success = false;
            status.phase = phase;
            status.progress = progress;
            status.lastHeartbeatUtc = DateTime.UtcNow.ToString("O");
            status.lastMessage = message;
            status.queuedAtUtc = string.IsNullOrEmpty(status.queuedAtUtc) ? pending.Request.submittedAtUtc : status.queuedAtUtc;
            status.startedAtUtc = string.IsNullOrEmpty(status.startedAtUtc) ? DateTime.UtcNow.ToString("O") : status.startedAtUtc;
            status.cancellable = pending.Request.cancellable;
            status.metadata = status.metadata ?? (pending.Request.metadata != null ? new Dictionary<string, object>(pending.Request.metadata) : null);

            WriteAsyncResult(pending.Request, status);
        }

        private static void LoadPendingWaitsFromDisk()
        {
            try
            {
                var pendingDir = GetPendingWaitDirectory();
                if (!Directory.Exists(pendingDir))
                {
                    return;
                }

                foreach (var file in Directory.GetFiles(pendingDir, "*.json"))
                {
                    try
                    {
                        var pending = JsonConvert.DeserializeObject<PendingWait>(File.ReadAllText(file, Encoding.UTF8));
                        if (pending?.Request == null || string.IsNullOrWhiteSpace(pending.Request.id))
                        {
                            continue;
                        }

                        lock (PendingLock)
                        {
                            if (PendingWaits.Exists(item => item.Request != null && item.Request.id == pending.Request.id))
                            {
                                continue;
                            }

                            PendingWaits.Add(pending);
                        }
                    }
                    catch (Exception ex)
                    {
                        AIBridgeLogger.LogWarning($"Failed to load pending wait '{file}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogWarning($"Failed to restore pending waits: {ex.Message}");
            }
        }

        private static void SavePendingWait(PendingWait pending)
        {
            try
            {
                var pendingDir = GetPendingWaitDirectory();
                if (!Directory.Exists(pendingDir))
                {
                    Directory.CreateDirectory(pendingDir);
                }

                var filePath = Path.Combine(pendingDir, $"{pending.Request.id}.json");
            var json = JsonConvert.SerializeObject(pending, Formatting.None, new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                });
                WriteTextAtomically(filePath, json);
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogWarning($"Failed to persist pending wait for {pending?.Request?.id}: {ex.Message}");
            }
        }

        private static void DeletePendingWait(string commandId)
        {
            try
            {
                var path = Path.Combine(GetPendingWaitDirectory(), $"{commandId}.json");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogWarning($"Failed to delete pending wait for {commandId}: {ex.Message}");
            }
        }

        private static string GetPendingWaitDirectory()
        {
            return Path.Combine(AIBridge.BridgeDirectory, "control", "wait-pending");
        }

        private static CommandRequest CloneRequest(CommandRequest request)
        {
            return new CommandRequest
            {
                id = request.id,
                type = request.type,
                @params = request.@params != null ? new Dictionary<string, object>(request.@params) : new Dictionary<string, object>(),
                clientId = request.clientId,
                sessionId = request.sessionId,
                batchId = request.batchId,
                parentId = request.parentId,
                submittedAtUtc = request.submittedAtUtc,
                cancellable = request.cancellable,
                metadata = request.metadata != null ? new Dictionary<string, object>(request.metadata) : null,
                timeout = request.timeout
            };
        }

        private static void WriteTextAtomically(string filePath, string contents)
        {
            var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, contents, Encoding.UTF8);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Replace(tempPath, filePath, null, true);
                    }
                    else
                    {
                        File.Move(tempPath, filePath);
                    }

                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    System.Threading.Thread.Sleep(10 * (attempt + 1));
                }
                catch (UnauthorizedAccessException) when (attempt < 4)
                {
                    System.Threading.Thread.Sleep(10 * (attempt + 1));
                }
            }

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            File.Move(tempPath, filePath);
        }

        private static string NormalizePath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? null : path.Replace('\\', '/').Trim('/');
        }

        [Serializable]
        private sealed class PendingWait
        {
            public CommandRequest Request;
            public DateTime RegisteredAtUtc;
            public DateTime LastHeartbeatWriteUtc;
            public DateTime LastEvaluationUtc;
        }

        private sealed class WaitEvaluation
        {
            public bool Matched;
            public string Phase;
            public string Message;
            public object Data;
            public string Error;
        }
    }
}
