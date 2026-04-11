using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace AIBridge.Editor
{
    /// <summary>
    /// Watches the commands directory and processes incoming commands
    /// </summary>
    public class CommandWatcher : IDisposable
    {
        /// <summary>
        /// Timeout for stale command/result files (10 minutes)
        /// </summary>
        private static readonly TimeSpan StaleFileTimeout = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan ScreenshotCleanupInterval = TimeSpan.FromHours(1);
        private static readonly TimeSpan WatcherHealthScanInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan PollingFallbackInterval = TimeSpan.FromSeconds(1);

        private readonly string _commandsDir;
        private readonly string _resultsDir;
        private readonly string _controlDir;
        private readonly CommandQueue _queue;
        private readonly object _pendingLock = new object();
        private readonly HashSet<string> _pendingCommandFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pendingControlFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _cancellationReasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _queuedAtUtc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private FileSystemWatcher _commandsWatcher;
        private FileSystemWatcher _controlWatcher;
        private bool _watcherInitialized;
        private DateTime _lastCleanupTimeUtc = DateTime.MinValue;
        private DateTime _lastScreenshotCleanupTimeUtc = DateTime.MinValue;
        private DateTime _lastFallbackScanUtc = DateTime.MinValue;
        private bool _watcherHealthy = true;
        private long _watcherEventCount;
        private long _watcherErrorCount;
        private long _fallbackScanCount;

        public bool HasPendingWork
        {
            get
            {
                if (_queue.Count > 0)
                {
                    return true;
                }

                lock (_pendingLock)
                {
                    return _pendingCommandFiles.Count > 0 || _pendingControlFiles.Count > 0;
                }
            }
        }

        public string BackendDescription => _watcherInitialized ? "watcher+polling_fallback" : "polling_only";

        public CommandWatcher(string baseDir)
        {
            _commandsDir = Path.Combine(baseDir, "commands");
            _resultsDir = Path.Combine(baseDir, "results");
            _controlDir = Path.Combine(baseDir, "control");
            _queue = new CommandQueue();

            EnsureDirectoriesExist();
            InitializeWatchers();
            QueueExistingFilesForProcessing();
        }

        public void Dispose()
        {
            DisposeWatcher(_commandsWatcher);
            DisposeWatcher(_controlWatcher);
            _watcherInitialized = false;
        }

        /// <summary>
        /// Scan for new command files and enqueue them
        /// </summary>
        public void ScanForCommands()
        {
            if (!Directory.Exists(_commandsDir))
            {
                return;
            }

            ProcessPendingControlFiles();
            ProcessPendingCommandFiles();

            var nowUtc = DateTime.UtcNow;
            var fallbackInterval = _watcherInitialized && _watcherHealthy
                ? WatcherHealthScanInterval
                : PollingFallbackInterval;
            if (!_watcherInitialized || nowUtc - _lastFallbackScanUtc >= fallbackInterval)
            {
                QueueFilesFromDirectory(_controlDir, _pendingControlFiles, "*.json");
                QueueFilesFromDirectory(_commandsDir, _pendingCommandFiles, "*.json");
                _lastFallbackScanUtc = nowUtc;
                _fallbackScanCount++;

                ProcessPendingControlFiles();
                ProcessPendingCommandFiles();
            }

            RunMaintenanceIfNeeded();
        }

        private void InitializeWatchers()
        {
            try
            {
                _commandsWatcher = CreateWatcher(_commandsDir, path => QueuePendingFile(_pendingCommandFiles, path));
                _controlWatcher = CreateWatcher(_controlDir, path => QueuePendingFile(_pendingControlFiles, path));
                _watcherInitialized = _commandsWatcher != null && _controlWatcher != null;
            }
            catch (Exception ex)
            {
                _watcherInitialized = false;
                AIBridgeLogger.LogWarning($"FileSystemWatcher unavailable, falling back to polling only: {ex.Message}");
            }
        }

        private FileSystemWatcher CreateWatcher(string directory, Action<string> onFileReady)
        {
            var watcher = new FileSystemWatcher(directory, "*.json")
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
            };

            FileSystemEventHandler onChange = (_, e) =>
            {
                _watcherHealthy = true;
                _watcherEventCount++;
                onFileReady(e.FullPath);
            };
            RenamedEventHandler onRename = (_, e) =>
            {
                _watcherHealthy = true;
                _watcherEventCount++;
                onFileReady(e.FullPath);
            };

            watcher.Created += onChange;
            watcher.Changed += onChange;
            watcher.Renamed += onRename;
            watcher.Error += (_, e) =>
            {
                _watcherHealthy = false;
                _watcherErrorCount++;
                AIBridgeLogger.LogWarning($"FileSystemWatcher error, increasing fallback scans: {e.GetException()?.Message}");
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        private void RunMaintenanceIfNeeded()
        {
            var nowUtc = DateTime.UtcNow;

            if (nowUtc - _lastCleanupTimeUtc >= CleanupInterval)
            {
                CleanupStaleFiles();
                _lastCleanupTimeUtc = nowUtc;
            }

            if (nowUtc - _lastScreenshotCleanupTimeUtc >= ScreenshotCleanupInterval)
            {
                ScreenshotCacheManager.CleanupOldScreenshots();
                _lastScreenshotCleanupTimeUtc = nowUtc;
            }
        }

        private void ProcessPendingCommandFiles()
        {
            foreach (var file in DrainPendingFiles(_pendingCommandFiles))
            {
                if (!File.Exists(file) || !IsProtocolJsonFile(file))
                {
                    continue;
                }

                try
                {
                    var fileInfo = new FileInfo(file);
                    var fileAge = DateTime.UtcNow - fileInfo.LastWriteTimeUtc;
                    if (fileAge > StaleFileTimeout)
                    {
                        AIBridgeLogger.LogWarning($"Cleaning up stale command file: {Path.GetFileName(file)} (age: {fileAge.TotalMinutes:F1} minutes)");
                        File.Delete(file);
                        continue;
                    }

                    var request = ParseCommandRequest(file);
                    if (request == null || string.IsNullOrEmpty(request.id))
                    {
                        throw new InvalidDataException("Command request is missing an id.");
                    }

                    if (_queue.Enqueue(request))
                    {
                        _queuedAtUtc[request.id] = DateTime.UtcNow.ToString("O");
                        var queued = CommandResult.CreateStatus(request, CommandStatus.Queued);
                        queued.queuedAtUtc = _queuedAtUtc[request.id];
                        queued.phase = CommandStatus.Queued;
                        queued.progress = 0d;
                        queued.lastHeartbeatUtc = DateTime.UtcNow.ToString("O");
                        queued.lastMessage = "Command queued";
                        queued.cancellationRequested = IsCancellationRequested(request.id);
                        queued.cancellationReason = GetCancellationReason(request.id);
                        WriteResult(queued);
                        AIBridgeLogger.LogDebug($"Enqueued command: {request.id} ({request.type})");
                    }

                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    AIBridgeLogger.LogError($"Failed to parse command file {file}: {ex.Message}");
                    TryMoveToErrorFile(file);
                }
            }
        }

        private void ProcessPendingControlFiles()
        {
            foreach (var file in DrainPendingFiles(_pendingControlFiles))
            {
                if (!File.Exists(file) || !IsProtocolJsonFile(file))
                {
                    continue;
                }

                try
                {
                    var json = File.ReadAllText(file, System.Text.Encoding.UTF8);
                    var control = JsonConvert.DeserializeObject<CommandControlRequest>(json);
                    if (control == null || string.IsNullOrEmpty(control.commandId))
                    {
                        throw new InvalidDataException("Control request is missing commandId.");
                    }

                    if (string.Equals(control.action, "cancel", StringComparison.OrdinalIgnoreCase))
                    {
                        _cancellationReasons[control.commandId] = string.IsNullOrWhiteSpace(control.reason)
                            ? "Cancellation requested"
                            : control.reason;
                        MarkCancellationRequested(control.commandId, _cancellationReasons[control.commandId]);
                    }

                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    AIBridgeLogger.LogError($"Failed to parse control file {file}: {ex.Message}");
                    TryMoveToErrorFile(file);
                }
            }
        }

        /// <summary>
        /// Clean up stale result files and error command files
        /// </summary>
        private void CleanupStaleFiles()
        {
            // Cleanup stale result files
            if (Directory.Exists(_resultsDir))
            {
                try
                {
                    var resultFiles = Directory.GetFiles(_resultsDir, "*.json");
                    foreach (var file in resultFiles)
                    {
                        var fileInfo = new FileInfo(file);
                        var fileAge = DateTime.UtcNow - fileInfo.LastWriteTimeUtc;
                        if (fileAge > StaleFileTimeout)
                        {
                            File.Delete(file);
                            AIBridgeLogger.LogDebug($"Cleaned up stale result file: {Path.GetFileName(file)}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    AIBridgeLogger.LogError($"Failed to cleanup stale result files: {ex.Message}");
                }
            }

            // Cleanup stale error files in commands directory
            if (Directory.Exists(_commandsDir))
            {
                try
                {
                    var errorFiles = Directory.GetFiles(_commandsDir, "*.error");
                    foreach (var file in errorFiles)
                    {
                        var fileInfo = new FileInfo(file);
                        var fileAge = DateTime.UtcNow - fileInfo.LastWriteTimeUtc;
                        if (fileAge > StaleFileTimeout)
                        {
                            File.Delete(file);
                            AIBridgeLogger.LogDebug($"Cleaned up stale error file: {Path.GetFileName(file)}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    AIBridgeLogger.LogError($"Failed to cleanup stale error files: {ex.Message}");
                }
            }

            if (Directory.Exists(_controlDir))
            {
                try
                {
                    var errorFiles = Directory.GetFiles(_controlDir, "*.error");
                    foreach (var file in errorFiles)
                    {
                        var fileInfo = new FileInfo(file);
                        var fileAge = DateTime.UtcNow - fileInfo.LastWriteTimeUtc;
                        if (fileAge > StaleFileTimeout)
                        {
                            File.Delete(file);
                            AIBridgeLogger.LogDebug($"Cleaned up stale control error file: {Path.GetFileName(file)}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    AIBridgeLogger.LogError($"Failed to cleanup stale control error files: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Process one pending command
        /// </summary>
        /// <returns>True if a command was processed</returns>
        public bool ProcessOneCommand()
        {
            if (!_queue.TryDequeue(out var request))
            {
                return false;
            }

            if (IsCancellationRequested(request.id))
            {
                WriteResult(CreateCancelledResult(request));
                CleanupTracking(request.id);
                return true;
            }

            var stopwatch = Stopwatch.StartNew();
            CommandResult result;

            try
            {
                if (!CommandRegistry.TryGetCommand(request.type, out var command))
                {
                    result = CommandResult.Failure(request.id, $"Unknown command type: {request.type}");
                }
                else
                {
                    var running = CommandResult.CreateStatus(request, CommandStatus.Running);
                    running.queuedAtUtc = GetQueuedAtUtc(request.id);
                    running.startedAtUtc = DateTime.UtcNow.ToString("O");
                    running.phase = "executing";
                    running.progress = 0.1d;
                    running.lastHeartbeatUtc = DateTime.UtcNow.ToString("O");
                    running.lastMessage = $"Executing {request.type}";
                    running.cancellationRequested = IsCancellationRequested(request.id);
                    running.cancellationReason = GetCancellationReason(request.id);
                    WriteResult(running);

                    CommandExecution.SetCurrent(new CommandExecutionContext
                    {
                        Request = request,
                        IsCancellationRequested = () => IsCancellationRequested(request.id),
                        GetCancellationReason = () => GetCancellationReason(request.id)
                    });

                    result = command.Execute(request);

                    // If result is null, the command handles its own result writing (async commands)
                    if (result == null)
                    {
                        AIBridgeLogger.LogDebug($"Command {request.id} ({request.type}) started async processing");
                        return true;
                    }

                    // Refresh AssetDatabase only when the command/action requires it
                    if (RequiresRefresh(command, request))
                    {
                        AssetDatabase.Refresh();
                    }
                }
            }
            catch (Exception ex)
            {
                result = CommandResult.FromException(request.id, ex);
            }
            finally
            {
                CommandExecution.Clear();
            }

            stopwatch.Stop();
            CompleteResult(request, result, stopwatch.ElapsedMilliseconds);
            WriteResult(result);
            CleanupTracking(request.id);
            AIBridgeLogger.LogDebug($"Processed command {request.id} in {result.executionTime}ms, status={result.status}, success={result.success}");

            return true;
        }

        /// <summary>
        /// Write command result to file
        /// </summary>
        private void WriteResult(CommandResult result)
        {
            EnsureDirectoriesExist();

            var filePath = Path.Combine(_resultsDir, $"{result.id}.json");

            try
            {
                // Use Newtonsoft.Json for proper object serialization (supports anonymous types)
                var json = JsonConvert.SerializeObject(result, Formatting.None, new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                });
                WriteTextAtomically(filePath, json);
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogError($"Failed to write result for {result.id}: {ex.Message}");
            }
        }

        /// <summary>
        /// Ensure communication directories exist
        /// </summary>
        private void EnsureDirectoriesExist()
        {
            try
            {
                if (!Directory.Exists(_commandsDir))
                {
                    Directory.CreateDirectory(_commandsDir);
                }

                if (!Directory.Exists(_resultsDir))
                {
                    Directory.CreateDirectory(_resultsDir);
                }

                if (!Directory.Exists(_controlDir))
                {
                    Directory.CreateDirectory(_controlDir);
                }

                // Create .gitignore if not exists
                var gitignorePath = Path.Combine(Path.GetDirectoryName(_commandsDir), ".gitignore");
                if (!File.Exists(gitignorePath))
                {
                    File.WriteAllText(gitignorePath, "*\n!.gitignore\n");
                }
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogError($"Failed to create directories: {ex.Message}");
            }
        }

        private void MarkCancellationRequested(string commandId, string reason)
        {
            var result = ReadResult(commandId);
            if (result == null || CommandStatus.IsTerminal(result.status))
            {
                return;
            }

            result.cancellationRequested = true;
            result.cancellationReason = reason;
            WriteResult(result);
        }

        private static bool RequiresRefresh(ICommand command, CommandRequest request)
        {
            if (command is IRefreshAwareCommand refreshAwareCommand)
            {
                return refreshAwareCommand.ShouldRefresh(request);
            }

            return command.RequiresRefresh;
        }

        private CommandRequest ParseCommandRequest(string file)
        {
            var json = File.ReadAllText(file, System.Text.Encoding.UTF8);
            var jObject = JObject.Parse(json);
            var request = new CommandRequest
            {
                id = jObject["id"]?.ToString(),
                type = jObject["type"]?.ToString(),
                clientId = jObject["clientId"]?.ToString(),
                sessionId = jObject["sessionId"]?.ToString(),
                batchId = jObject["batchId"]?.ToString(),
                parentId = jObject["parentId"]?.ToString(),
                submittedAtUtc = jObject["submittedAtUtc"]?.ToString(),
                cancellable = jObject["cancellable"]?.Value<bool?>() ?? true,
                timeout = jObject["timeout"]?.Value<int?>() ?? 60000,
                @params = new Dictionary<string, object>(),
                metadata = ParseDictionary(jObject["metadata"] as JObject)
            };

            var paramsObj = jObject["params"] as JObject;
            if (paramsObj != null)
            {
                foreach (var prop in paramsObj.Properties())
                {
                    request.@params[prop.Name] = ConvertJTokenToObject(prop.Value);
                }
            }

            return request;
        }

        public Dictionary<string, object> GetDiagnosticsSnapshot()
        {
            Dictionary<string, object> pending;
            lock (_pendingLock)
            {
                pending = new Dictionary<string, object>
                {
                    ["pendingCommandFiles"] = _pendingCommandFiles.Count,
                    ["pendingControlFiles"] = _pendingControlFiles.Count
                };
            }

            return new Dictionary<string, object>
            {
                ["backend"] = BackendDescription,
                ["watcherInitialized"] = _watcherInitialized,
                ["watcherHealthy"] = _watcherHealthy,
                ["watcherEventCount"] = _watcherEventCount,
                ["watcherErrorCount"] = _watcherErrorCount,
                ["fallbackScanCount"] = _fallbackScanCount,
                ["lastFallbackScanUtc"] = _lastFallbackScanUtc == DateTime.MinValue ? null : _lastFallbackScanUtc.ToString("O"),
                ["queueCount"] = _queue.Count,
                ["pending"] = pending
            };
        }

        private void CompleteResult(CommandRequest request, CommandResult result, long executionTimeMs)
        {
            result.id = request.id;
            result.type = string.IsNullOrEmpty(result.type) ? request.type : result.type;
            result.clientId = string.IsNullOrEmpty(result.clientId) ? request.clientId : result.clientId;
            result.sessionId = string.IsNullOrEmpty(result.sessionId) ? request.sessionId : result.sessionId;
            result.batchId = string.IsNullOrEmpty(result.batchId) ? request.batchId : result.batchId;
            result.parentId = string.IsNullOrEmpty(result.parentId) ? request.parentId : result.parentId;
            result.submittedAtUtc = string.IsNullOrEmpty(result.submittedAtUtc) ? request.submittedAtUtc : result.submittedAtUtc;
            result.queuedAtUtc = string.IsNullOrEmpty(result.queuedAtUtc) ? GetQueuedAtUtc(request.id) : result.queuedAtUtc;
            result.startedAtUtc = string.IsNullOrEmpty(result.startedAtUtc) ? DateTime.UtcNow.ToString("O") : result.startedAtUtc;
            result.completedAtUtc = string.IsNullOrEmpty(result.completedAtUtc) ? DateTime.UtcNow.ToString("O") : result.completedAtUtc;
            result.lastHeartbeatUtc = string.IsNullOrEmpty(result.lastHeartbeatUtc) ? result.completedAtUtc : result.lastHeartbeatUtc;
            result.executionTime = executionTimeMs;
            result.cancellable = request.cancellable;
            result.cancellationRequested = result.cancellationRequested || IsCancellationRequested(request.id);
            result.cancellationReason = string.IsNullOrEmpty(result.cancellationReason) ? GetCancellationReason(request.id) : result.cancellationReason;
            result.metadata = result.metadata ?? (request.metadata != null ? new Dictionary<string, object>(request.metadata) : null);

            if (string.IsNullOrEmpty(result.status) || result.status == CommandStatus.Created)
            {
                result.status = result.success ? CommandStatus.Succeeded : CommandStatus.Failed;
            }

            if (string.IsNullOrEmpty(result.phase))
            {
                result.phase = result.status;
            }

            if (!result.progress.HasValue)
            {
                result.progress = CommandStatus.IsTerminal(result.status) ? 1d : 0.1d;
            }

            if (string.IsNullOrEmpty(result.lastMessage))
            {
                result.lastMessage = result.success
                    ? "Command completed successfully"
                    : (string.IsNullOrEmpty(result.error) ? "Command failed" : result.error);
            }
        }

        private CommandResult CreateCancelledResult(CommandRequest request)
        {
            var result = CommandResult.Cancelled(request.id, GetCancellationReason(request.id));
            result.type = request.type;
            result.clientId = request.clientId;
            result.sessionId = request.sessionId;
            result.batchId = request.batchId;
            result.parentId = request.parentId;
            result.submittedAtUtc = request.submittedAtUtc;
            result.queuedAtUtc = GetQueuedAtUtc(request.id);
            result.cancellable = request.cancellable;
            result.metadata = request.metadata != null ? new Dictionary<string, object>(request.metadata) : null;
            return result;
        }

        private CommandResult ReadResult(string commandId)
        {
            var filePath = Path.Combine(_resultsDir, $"{commandId}.json");
            if (!File.Exists(filePath))
            {
                return null;
            }

            try
            {
                return JsonConvert.DeserializeObject<CommandResult>(File.ReadAllText(filePath, System.Text.Encoding.UTF8));
            }
            catch
            {
                return null;
            }
        }

        private void QueueExistingFilesForProcessing()
        {
            QueueFilesFromDirectory(_controlDir, _pendingControlFiles, "*.json");
            QueueFilesFromDirectory(_commandsDir, _pendingCommandFiles, "*.json");
        }

        private void QueueFilesFromDirectory(string directory, HashSet<string> target, string searchPattern)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            try
            {
                foreach (var file in Directory.GetFiles(directory, searchPattern))
                {
                    QueuePendingFile(target, file);
                }
            }
            catch (Exception ex)
            {
                AIBridgeLogger.LogWarning($"Failed to enumerate {directory}: {ex.Message}");
            }
        }

        private void QueuePendingFile(HashSet<string> target, string filePath)
        {
            if (!IsProtocolJsonFile(filePath))
            {
                return;
            }

            lock (_pendingLock)
            {
                target.Add(filePath);
            }
        }

        private List<string> DrainPendingFiles(HashSet<string> source)
        {
            lock (_pendingLock)
            {
                var files = new List<string>(source);
                source.Clear();
                return files;
            }
        }

        private bool IsCancellationRequested(string commandId)
        {
            return !string.IsNullOrEmpty(commandId) && _cancellationReasons.ContainsKey(commandId);
        }

        private string GetCancellationReason(string commandId)
        {
            return commandId != null && _cancellationReasons.TryGetValue(commandId, out var reason) ? reason : null;
        }

        private string GetQueuedAtUtc(string commandId)
        {
            return commandId != null && _queuedAtUtc.TryGetValue(commandId, out var value) ? value : null;
        }

        private void CleanupTracking(string commandId)
        {
            if (string.IsNullOrEmpty(commandId))
            {
                return;
            }

            _cancellationReasons.Remove(commandId);
            _queuedAtUtc.Remove(commandId);
        }

        private void TryMoveToErrorFile(string file)
        {
            try
            {
                if (!File.Exists(file))
                {
                    return;
                }

                var errorPath = file + ".error";
                if (File.Exists(errorPath))
                {
                    File.Delete(errorPath);
                }
                File.Move(file, errorPath);
            }
            catch
            {
                // Ignore secondary cleanup failures.
            }
        }

        private static bool IsProtocolJsonFile(string filePath)
        {
            return filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                   && !filePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                   && filePath.IndexOf(".tmp.", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static void DisposeWatcher(FileSystemWatcher watcher)
        {
            if (watcher == null)
            {
                return;
            }

            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            catch
            {
                // Ignore watcher disposal issues.
            }
        }

        private static void WriteTextAtomically(string filePath, string contents)
        {
            var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, contents, System.Text.Encoding.UTF8);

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

        private static Dictionary<string, object> ParseDictionary(JObject obj)
        {
            if (obj == null)
            {
                return null;
            }

            var dict = new Dictionary<string, object>();
            foreach (var prop in obj.Properties())
            {
                dict[prop.Name] = ConvertStaticJTokenToObject(prop.Value);
            }

            return dict;
        }

        /// <summary>
        /// Convert JToken to appropriate .NET object
        /// </summary>
        private object ConvertJTokenToObject(JToken token)
        {
            return ConvertStaticJTokenToObject(token);
        }

        private static object ConvertStaticJTokenToObject(JToken token)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                    var dict = new Dictionary<string, object>();
                    foreach (var prop in ((JObject)token).Properties())
                    {
                        dict[prop.Name] = ConvertStaticJTokenToObject(prop.Value);
                    }
                    return dict;

                case JTokenType.Array:
                    var list = new List<object>();
                    foreach (var item in (JArray)token)
                    {
                        list.Add(ConvertStaticJTokenToObject(item));
                    }
                    return list;

                case JTokenType.Integer:
                    return token.Value<long>();

                case JTokenType.Float:
                    return token.Value<double>();

                case JTokenType.String:
                    return token.Value<string>();

                case JTokenType.Boolean:
                    return token.Value<bool>();

                case JTokenType.Null:
                    return null;

                default:
                    return token.ToString();
            }
        }
    }
}
