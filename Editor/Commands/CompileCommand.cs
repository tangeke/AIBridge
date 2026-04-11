using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AIBridge.Shared;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Compilation command: trigger Unity compilation, query status, or run dotnet build.
    /// Supports async compilation with status polling.
    /// </summary>
    public class CompileCommand : ICommand
    {
        private static readonly object UnityCompileLock = new object();
        private static readonly List<PendingUnityCompile> PendingUnityCompiles = new List<PendingUnityCompile>();
        private static readonly TimeSpan UnityCompileStartGrace = TimeSpan.FromSeconds(1);
        private static bool _unityCompileHooksRegistered;
        private static bool _unityCompileRequested;

        public string Type => "compile";
        public bool RequiresRefresh => false;

        private sealed class PendingUnityCompile
        {
            public CommandRequest Request;
            public bool IncludeDetails;
            public bool CompilationSeen;
            public DateTime RequestedAtUtc;
            public DateTime LastHeartbeatWriteUtc;
        }

        public CompileCommand()
        {
            EnsureUnityCompileHooks();
            LoadPendingUnityCompilesFromDisk();
        }

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "start");

            try
            {
                switch (action.ToLowerInvariant())
                {
                    case "unity":
                        return RunUnityCompilation(request);
                    case "start":
                        return StartCompilation(request);
                    case "status":
                        return GetCompilationStatus(request);
                    case "dotnet":
                        return RunDotnetBuild(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: unity, start, status, dotnet");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        private static void EnsureUnityCompileHooks()
        {
            if (_unityCompileHooksRegistered)
            {
                return;
            }

            EditorApplication.update -= PollPendingUnityCompiles;
            EditorApplication.update += PollPendingUnityCompiles;
            CompilationPipeline.compilationStarted -= OnUnityCompilationStarted;
            CompilationPipeline.compilationStarted += OnUnityCompilationStarted;
            _unityCompileHooksRegistered = true;
        }

        private static void OnUnityCompilationStarted(object context)
        {
            PendingUnityCompile[] snapshot;
            lock (UnityCompileLock)
            {
                foreach (var pending in PendingUnityCompiles)
                {
                    pending.CompilationSeen = true;
                }

                snapshot = PendingUnityCompiles.ToArray();
            }

            foreach (var pending in snapshot)
            {
                WriteRunningStatus(pending, "compiling", 0.5d, "Unity compilation in progress");
            }
        }

        private CommandResult RunUnityCompilation(CommandRequest request)
        {
            EnsureUnityCompileHooks();

            var pending = new PendingUnityCompile
            {
                Request = CloneRequest(request),
                IncludeDetails = request.GetParam("includeDetails", true),
                CompilationSeen = EditorApplication.isCompiling,
                RequestedAtUtc = DateTime.UtcNow
            };

            var shouldRequestCompilation = false;

            lock (UnityCompileLock)
            {
                PendingUnityCompiles.Add(pending);
                if (!_unityCompileRequested && !EditorApplication.isCompiling)
                {
                    _unityCompileRequested = true;
                    shouldRequestCompilation = true;
                }
            }

            try
            {
                SavePendingUnityCompile(pending);
                WriteRunningStatus(pending, "queued_for_compilation", 0.15d, "Waiting for Unity compilation to start");
            }
            catch
            {
                lock (UnityCompileLock)
                {
                    PendingUnityCompiles.Remove(pending);
                    if (PendingUnityCompiles.Count == 0)
                    {
                        _unityCompileRequested = false;
                    }
                }

                throw;
            }

            if (shouldRequestCompilation)
            {
                try
                {
                    CompilationTracker.Reset();
                    CompilationTracker.StartTracking();
                    CompilationPipeline.RequestScriptCompilation();
                }
                catch
                {
                    lock (UnityCompileLock)
                    {
                        PendingUnityCompiles.Remove(pending);
                        if (PendingUnityCompiles.Count == 0)
                        {
                            _unityCompileRequested = false;
                        }
                    }
                    DeletePendingUnityCompile(pending.Request.id);

                    throw;
                }
            }

            return null;
        }

        private static void PollPendingUnityCompiles()
        {
            PendingUnityCompile[] snapshot;

            lock (UnityCompileLock)
            {
                if (PendingUnityCompiles.Count == 0)
                {
                    _unityCompileRequested = false;
                    return;
                }

                snapshot = PendingUnityCompiles.ToArray();
            }

            if (EditorApplication.isCompiling)
            {
                var heartbeatNowUtc = DateTime.UtcNow;
                lock (UnityCompileLock)
                {
                    foreach (var pending in PendingUnityCompiles)
                    {
                        pending.CompilationSeen = true;
                        if (heartbeatNowUtc - pending.LastHeartbeatWriteUtc >= TimeSpan.FromSeconds(1))
                        {
                            pending.LastHeartbeatWriteUtc = heartbeatNowUtc;
                            WriteRunningStatus(pending, "compiling", 0.5d, "Unity compilation in progress");
                        }
                    }
                }

                return;
            }

            var nowUtc = DateTime.UtcNow;
            var completed = new List<PendingUnityCompile>();
            var trackerResult = CompilationTracker.GetResult();

            foreach (var pending in snapshot)
            {
                if (pending.CompilationSeen)
                {
                    completed.Add(pending);
                    continue;
                }

                if (nowUtc - pending.RequestedAtUtc >= UnityCompileStartGrace)
                {
                    completed.Add(pending);
                }
            }

            if (completed.Count == 0)
            {
                return;
            }

            lock (UnityCompileLock)
            {
                foreach (var pending in completed)
                {
                    PendingUnityCompiles.Remove(pending);
                }

                if (PendingUnityCompiles.Count == 0)
                {
                    _unityCompileRequested = false;
                }
            }

            foreach (var pending in completed)
            {
                try
                {
                    var result = pending.CompilationSeen
                        ? CreateUnityCompilationResult(pending.Request, trackerResult, pending.IncludeDetails)
                        : CreateUnityIdleResult(pending.Request, pending.IncludeDetails);
                    if (WriteAsyncResult(pending.Request, result))
                    {
                        DeletePendingUnityCompile(pending.Request.id);
                    }
                }
                catch (Exception ex)
                {
                    if (WriteAsyncResult(pending.Request, CommandResult.FromException(pending.Request.id, ex)))
                    {
                        DeletePendingUnityCompile(pending.Request.id);
                    }
                }
            }
        }

        /// <summary>
        /// Start Unity script compilation asynchronously
        /// </summary>
        private CommandResult StartCompilation(CommandRequest request)
        {
            if (EditorApplication.isCompiling)
            {
                return CommandResult.Success(request.id, new
                {
                    action = "start",
                    compilationStarted = false,
                    alreadyCompiling = true,
                    message = "Compilation is already in progress. Use action=status to poll for results."
                });
            }

            CompilationTracker.Reset();
            CompilationTracker.StartTracking();
            CompilationPipeline.RequestScriptCompilation();

            return CommandResult.Success(request.id, new
            {
                action = "start",
                compilationStarted = true,
                message = "Compilation started. Use action=status to poll for results."
            });
        }

        /// <summary>
        /// Get current compilation status and results
        /// </summary>
        private CommandResult GetCompilationStatus(CommandRequest request)
        {
            var result = CompilationTracker.GetResult();
            var isCompiling = EditorApplication.isCompiling;
            var statusStr = ToCompilationStatus(result.status);

            if (isCompiling)
            {
                return CommandResult.Success(request.id, new
                {
                    action = "status",
                    status = "compiling",
                    isCompiling = true
                });
            }

            return CommandResult.Success(request.id, BuildCompilationPayload("status", statusStr, result, request.GetParam("includeDetails", true)));
        }

        /// <summary>
        /// Run dotnet build on specified solution
        /// </summary>
        private CommandResult RunDotnetBuild(CommandRequest request)
        {
            var solution = request.GetParam("solution", string.Empty);
            var configuration = request.GetParam("configuration", "Debug");
            var verbosity = request.GetParam("verbosity", "minimal");
            var timeoutMs = request.GetParam("timeout", 120000);

            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var shared = SharedDotnetBuildRunner.Execute(new SharedDotnetBuildOptions
            {
                Solution = solution,
                Configuration = configuration,
                Verbosity = verbosity,
                TimeoutMs = timeoutMs,
                EnableFilter = false,
                HideWarnings = false,
                SearchDirectories = new[] { projectRoot }
            });

            if (!shared.Success && !string.IsNullOrEmpty(shared.Error) && shared.SolutionPath == null)
            {
                return CommandResult.Failure(request.id, shared.Error);
            }

            return shared.Success
                ? CommandResult.Success(request.id, new
                {
                    action = "dotnet",
                    solution = Path.GetFileName(shared.SolutionPath),
                    solutionPath = shared.SolutionPath,
                    configuration,
                    exitCode = shared.ExitCode,
                    success = true,
                    errorCount = shared.Errors.Count,
                    warningCount = shared.Warnings.Count,
                    duration = shared.Duration,
                    errors = ConvertMessages(shared.Errors),
                    warnings = ConvertMessages(shared.Warnings),
                    output = shared.RawOutput
                })
                : CommandResult.Failure(request.id, shared.Error ?? $"dotnet build failed with {shared.Errors.Count} error(s)")
                    .WithData(new
                    {
                        action = "dotnet",
                        solution = Path.GetFileName(shared.SolutionPath),
                        solutionPath = shared.SolutionPath,
                        configuration,
                        exitCode = shared.ExitCode,
                        success = false,
                        errorCount = shared.Errors.Count,
                        warningCount = shared.Warnings.Count,
                        duration = shared.Duration,
                        errors = ConvertMessages(shared.Errors),
                        warnings = ConvertMessages(shared.Warnings),
                        output = shared.RawOutput
                    });
        }

        private static CommandResult CreateUnityCompilationResult(CommandRequest request, CompilationTracker.CompilationResult compilationResult, bool includeDetails)
        {
            var payload = BuildCompilationPayload("unity", ToCompilationStatus(compilationResult.status), compilationResult, includeDetails);
            var success = compilationResult.errorCount == 0;
            var result = success
                ? CommandResult.Success(request.id, payload)
                : CommandResult.Failure(request.id, $"Unity compilation failed with {compilationResult.errorCount} error(s)").WithData(payload);

            result.executionTime = (long)Math.Round(Math.Max(0, compilationResult.durationSeconds) * 1000d);
            return result;
        }

        private static CommandResult CreateUnityIdleResult(CommandRequest request, bool includeDetails)
        {
            object payload;
            if (includeDetails)
            {
                payload = new
                {
                    action = "unity",
                    status = "idle",
                    isCompiling = false,
                    errorCount = 0,
                    warningCount = 0,
                    duration = 0d,
                    errors = new List<object>(),
                    warnings = new List<object>()
                };
            }
            else
            {
                payload = new
                {
                    action = "unity",
                    status = "idle",
                    isCompiling = false,
                    errorCount = 0,
                    warningCount = 0,
                    duration = 0d
                };
            }

            return CommandResult.Success(request.id, payload);
        }

        private static object BuildCompilationPayload(string action, string status, CompilationTracker.CompilationResult compilationResult, bool includeDetails)
        {
            if (includeDetails)
            {
                return new
                {
                    action,
                    status,
                    isCompiling = false,
                    errorCount = compilationResult.errorCount,
                    warningCount = compilationResult.warningCount,
                    duration = compilationResult.durationSeconds,
                    errors = ConvertErrors(compilationResult.errors),
                    warnings = ConvertErrors(compilationResult.warnings)
                };
            }

            return new
            {
                action,
                status,
                isCompiling = false,
                errorCount = compilationResult.errorCount,
                warningCount = compilationResult.warningCount,
                duration = compilationResult.durationSeconds
            };
        }

        private static string ToCompilationStatus(CompilationTracker.CompilationStatus status)
        {
            switch (status)
            {
                case CompilationTracker.CompilationStatus.Compiling:
                    return "compiling";
                case CompilationTracker.CompilationStatus.Success:
                    return "success";
                case CompilationTracker.CompilationStatus.Failed:
                    return "failed";
                default:
                    return "idle";
            }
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
                AIBridgeLogger.LogError($"Failed to write async compile result for {request.id}: {ex.Message}");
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

        private static void WriteRunningStatus(PendingUnityCompile pending, string phase, double progress, string message)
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

        private static void LoadPendingUnityCompilesFromDisk()
        {
            var pendingDir = GetPendingUnityCompileDirectory();
            if (string.IsNullOrEmpty(pendingDir) || !Directory.Exists(pendingDir))
            {
                return;
            }

            try
            {
                foreach (var file in Directory.GetFiles(pendingDir, "*.json"))
                {
                    PendingUnityCompile pending;
                    try
                    {
                        pending = JsonConvert.DeserializeObject<PendingUnityCompile>(File.ReadAllText(file, Encoding.UTF8));
                    }
                    catch
                    {
                        continue;
                    }

                    if (pending?.Request == null || string.IsNullOrEmpty(pending.Request.id))
                    {
                        continue;
                    }

                    lock (UnityCompileLock)
                    {
                        if (PendingUnityCompiles.Exists(existing => existing.Request != null && existing.Request.id == pending.Request.id))
                        {
                            continue;
                        }

                        PendingUnityCompiles.Add(pending);
                        _unityCompileRequested = true;
                    }
                }
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogWarning($"Failed to restore pending compile commands: {ex.Message}");
            }
        }

        private static void SavePendingUnityCompile(PendingUnityCompile pending)
        {
            var pendingDir = GetPendingUnityCompileDirectory();
            if (string.IsNullOrEmpty(pendingDir))
            {
                return;
            }

            Directory.CreateDirectory(pendingDir);
            var filePath = GetPendingUnityCompilePath(pending.Request.id);
            var json = JsonConvert.SerializeObject(pending, Formatting.None, new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore
            });
            WriteTextAtomically(filePath, json);
        }

        private static void DeletePendingUnityCompile(string commandId)
        {
            try
            {
                var filePath = GetPendingUnityCompilePath(commandId);
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch
            {
                // Ignore cleanup failures.
            }
        }

        private static string GetPendingUnityCompileDirectory()
        {
            if (string.IsNullOrEmpty(AIBridge.BridgeDirectory))
            {
                return null;
            }

            return Path.Combine(AIBridge.BridgeDirectory, "control", "compile-pending");
        }

        private static string GetPendingUnityCompilePath(string commandId)
        {
            if (string.IsNullOrEmpty(commandId))
            {
                return null;
            }

            var directory = GetPendingUnityCompileDirectory();
            return string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, $"{commandId}.json");
        }

        /// <summary>
        /// Parse MSBuild output line for errors/warnings
        /// </summary>
        private static List<object> ConvertMessages(List<SharedBuildMessage> messages)
        {
            var results = new List<object>();
            foreach (var message in messages)
            {
                results.Add(new
                {
                    file = message.File,
                    line = message.Line,
                    column = message.Column,
                    code = message.Code,
                    message = message.Message,
                    project = message.Project
                });
            }

            return results;
        }

        /// <summary>
        /// Convert CompilerError list to anonymous objects for JSON serialization
        /// </summary>
        private static List<object> ConvertErrors(List<CompilationTracker.CompilerError> errorList)
        {
            var result = new List<object>();
            if (errorList == null)
            {
                return result;
            }

            foreach (var error in errorList)
            {
                result.Add(new
                {
                    file = error.file,
                    line = error.line,
                    column = error.column,
                    message = error.message,
                    code = error.errorCode,
                    assembly = error.assemblyName
                });
            }

            return result;
        }
    }
}
