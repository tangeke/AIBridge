using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace AIBridge.Runtime
{
    /// <summary>
    /// AIBridge Runtime MonoBehaviour singleton.
    /// Receives and processes commands from AI Code assistants during Play mode.
    ///
    /// Usage:
    /// 1. Add this component to a GameObject in your scene, or create it via code:
    ///    <code>
    ///    if (AIBridgeRuntime.Instance == null)
    ///    {
    ///        var go = new GameObject("AIBridgeRuntime");
    ///        go.AddComponent&lt;AIBridgeRuntime&gt;();
    ///    }
    ///    </code>
    ///
    /// 2. Register custom handlers to extend functionality:
    ///    <code>
    ///    AIBridgeRuntime.Instance.RegisterHandler(new MyUIHandler());
    ///    </code>
    /// </summary>
    public class AIBridgeRuntime : MonoBehaviour
    {
        private static readonly TimeSpan PollingFallbackInterval = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Singleton instance
        /// </summary>
        public static AIBridgeRuntime Instance { get; private set; }

        /// <summary>
        /// Polling interval in seconds
        /// </summary>
        [Tooltip("How often to check for new commands (in seconds)")]
        public float pollIntervalSeconds = 0.1f;

        /// <summary>
        /// Maximum commands to process per frame
        /// </summary>
        [Tooltip("Maximum number of commands to process per frame")]
        public int maxCommandsPerFrame = 5;

        /// <summary>
        /// Enable debug logging
        /// </summary>
        [Tooltip("Enable debug logging")]
        public bool enableDebugLog = false;

        // Paths
        private string _commandsPath;
        private string _resultsPath;

        // Command queue
        private readonly Queue<AIBridgeRuntimeCommand> _commandQueue = new Queue<AIBridgeRuntimeCommand>();

        // Handlers
        private readonly List<IAIBridgeHandler> _handlers = new List<IAIBridgeHandler>();
        private readonly List<IAIBridgeAsyncHandler> _asyncHandlers = new List<IAIBridgeAsyncHandler>();
        private readonly Dictionary<string, List<IAIBridgeHandler>> _handlersByAction =
            new Dictionary<string, List<IAIBridgeHandler>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<IAIBridgeAsyncHandler>> _asyncHandlersByAction =
            new Dictionary<string, List<IAIBridgeAsyncHandler>>(StringComparer.OrdinalIgnoreCase);

        // Timing
        private float _lastPollTime;
        private DateTime _lastFallbackScanUtc = DateTime.MinValue;

        // File watching
        private readonly object _pendingLock = new object();
        private readonly HashSet<string> _pendingCommandFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private FileSystemWatcher _commandsWatcher;
        private bool _watcherInitialized;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[AIBridgeRuntime] Duplicate instance detected, destroying...");
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            Initialize();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                DisposeWatcher();
                Instance = null;
                LogDebug("Destroyed");
            }
        }

        private void Update()
        {
            // Poll for new commands
            if (Time.time - _lastPollTime >= pollIntervalSeconds)
            {
                _lastPollTime = Time.time;
                ScanForCommands();
            }

            // Process queued commands
            var processed = 0;
            while (processed < maxCommandsPerFrame && _commandQueue.Count > 0)
            {
                var cmd = _commandQueue.Dequeue();
                ProcessCommand(cmd);
                processed++;
            }
        }

        /// <summary>
        /// Register a command handler.
        /// Handlers are called in registration order until one returns a non-null result.
        /// </summary>
        public void RegisterHandler(IAIBridgeHandler handler)
        {
            if (handler != null && !_handlers.Contains(handler))
            {
                _handlers.Add(handler);
                IndexHandler(handler);
                LogDebug($"Registered handler: {handler.GetType().Name}");
            }
        }

        /// <summary>
        /// Unregister a command handler.
        /// </summary>
        public void UnregisterHandler(IAIBridgeHandler handler)
        {
            if (_handlers.Remove(handler))
            {
                UnindexHandler(handler);
                LogDebug($"Unregistered handler: {handler.GetType().Name}");
            }
        }

        /// <summary>
        /// Register an async command handler.
        /// </summary>
        public void RegisterAsyncHandler(IAIBridgeAsyncHandler handler)
        {
            if (handler != null && !_asyncHandlers.Contains(handler))
            {
                _asyncHandlers.Add(handler);
                IndexAsyncHandler(handler);
                LogDebug($"Registered async handler: {handler.GetType().Name}");
            }
        }

        /// <summary>
        /// Unregister an async command handler.
        /// </summary>
        public void UnregisterAsyncHandler(IAIBridgeAsyncHandler handler)
        {
            if (_asyncHandlers.Remove(handler))
            {
                UnindexAsyncHandler(handler);
                LogDebug($"Unregistered async handler: {handler.GetType().Name}");
            }
        }

        private void Initialize()
        {
            var projectRoot = Application.dataPath.Replace("/Assets", "");
            var exchangePath = Path.Combine(projectRoot, "AIBridgeCache");

            _commandsPath = Path.Combine(exchangePath, "commands");
            _resultsPath = Path.Combine(exchangePath, "results");

            try
            {
                if (!Directory.Exists(_commandsPath))
                {
                    Directory.CreateDirectory(_commandsPath);
                }

                if (!Directory.Exists(_resultsPath))
                {
                    Directory.CreateDirectory(_resultsPath);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[AIBridgeRuntime] Failed to create directories: {e.Message}");
            }

            InitializeWatcher();
            QueueExistingCommandFiles();
            LogDebug($"Initialized - Commands: {_commandsPath}");
            LogDebug($"Initialized - Results: {_resultsPath}");
        }

        private void ScanForCommands()
        {
            if (string.IsNullOrEmpty(_commandsPath) || !Directory.Exists(_commandsPath))
            {
                return;
            }

            foreach (var file in DrainPendingFiles())
            {
                try
                {
                    if (!File.Exists(file) || !IsProtocolJsonFile(file))
                    {
                        continue;
                    }

                    var json = File.ReadAllText(file);
                    var cmd = JsonConvert.DeserializeObject<AIBridgeRuntimeCommand>(json);

                    if (cmd != null)
                    {
                        _commandQueue.Enqueue(cmd);
                        File.Delete(file);
                        LogDebug($"Queued command: {cmd.Action} - {cmd.Id}");
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[AIBridgeRuntime] Failed to parse command: {file}\n{e.Message}");

                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                        // Ignore deletion errors
                    }
                }
            }

            var nowUtc = DateTime.UtcNow;
            if (!_watcherInitialized || nowUtc - _lastFallbackScanUtc >= PollingFallbackInterval)
            {
                QueueExistingCommandFiles();
                _lastFallbackScanUtc = nowUtc;
            }
        }

        private void ProcessCommand(AIBridgeRuntimeCommand cmd)
        {
            LogDebug($"Processing command: {cmd.Action} - {cmd.Id}");

            AIBridgeRuntimeCommandResult result = null;
            var action = cmd.Action ?? string.Empty;

            // Try async handlers first
            if (_asyncHandlersByAction.TryGetValue(action, out var asyncHandlers))
            {
                foreach (var handler in asyncHandlers)
                {
                    if (handler.HandleCommandAsync(cmd, WriteResult))
                    {
                        LogDebug($"Command handled by async handler: {handler.GetType().Name}");
                        return; // Async handler will call WriteResult when done
                    }
                }
            }

            // Try sync handlers
            if (_handlersByAction.TryGetValue(action, out var handlers))
            {
                foreach (var handler in handlers)
                {
                    result = handler.HandleCommand(cmd);
                    if (result != null)
                    {
                        LogDebug($"Command handled by handler: {handler.GetType().Name}");
                        break;
                    }
                }
            }

            // If no handler processed the command, return an error
            if (result == null)
            {
                result = AIBridgeRuntimeCommandResult.FromFailure(
                    cmd.Id,
                    $"No handler found for action: {cmd.Action}. Register a handler using AIBridgeRuntime.Instance.RegisterHandler()");
            }

            WriteResult(result);
        }

        private void WriteResult(AIBridgeRuntimeCommandResult result)
        {
            if (result == null || string.IsNullOrEmpty(_resultsPath))
            {
                return;
            }

            try
            {
                var fileName = $"{result.CommandId}.json";
                var filePath = Path.Combine(_resultsPath, fileName);
            var json = JsonConvert.SerializeObject(result, Formatting.None, new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                });
                WriteTextAtomically(filePath, json);
                LogDebug($"Wrote result: {fileName}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[AIBridgeRuntime] Failed to write result: {e.Message}");
            }
        }

        private void LogDebug(string message)
        {
            if (enableDebugLog)
            {
                Debug.Log($"[AIBridgeRuntime] {message}");
            }
        }

        private void InitializeWatcher()
        {
            try
            {
                _commandsWatcher = new FileSystemWatcher(_commandsPath, "*.json")
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
                };

                FileSystemEventHandler onChange = (_, e) => QueueCommandFile(e.FullPath);
                RenamedEventHandler onRename = (_, e) => QueueCommandFile(e.FullPath);

                _commandsWatcher.Created += onChange;
                _commandsWatcher.Changed += onChange;
                _commandsWatcher.Renamed += onRename;
                _commandsWatcher.EnableRaisingEvents = true;
                _watcherInitialized = true;
            }
            catch (Exception e)
            {
                _watcherInitialized = false;
                Debug.LogWarning($"[AIBridgeRuntime] FileSystemWatcher unavailable, using polling fallback only: {e.Message}");
            }
        }

        private void QueueExistingCommandFiles()
        {
            if (!Directory.Exists(_commandsPath))
            {
                return;
            }

            try
            {
                foreach (var file in Directory.GetFiles(_commandsPath, "*.json"))
                {
                    QueueCommandFile(file);
                }
            }
            catch
            {
                // Ignore fallback enumeration errors.
            }
        }

        private void QueueCommandFile(string filePath)
        {
            if (!IsProtocolJsonFile(filePath))
            {
                return;
            }

            lock (_pendingLock)
            {
                _pendingCommandFiles.Add(filePath);
            }
        }

        private List<string> DrainPendingFiles()
        {
            lock (_pendingLock)
            {
                var files = new List<string>(_pendingCommandFiles);
                _pendingCommandFiles.Clear();
                return files;
            }
        }

        private static bool IsProtocolJsonFile(string filePath)
        {
            return filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                   && !filePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                   && filePath.IndexOf(".tmp.", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static void WriteTextAtomically(string filePath, string contents)
        {
            var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, contents);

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

        private void DisposeWatcher()
        {
            if (_commandsWatcher == null)
            {
                return;
            }

            try
            {
                _commandsWatcher.EnableRaisingEvents = false;
                _commandsWatcher.Dispose();
            }
            catch
            {
                // Ignore dispose errors.
            }

            _commandsWatcher = null;
        }

        private void IndexHandler(IAIBridgeHandler handler)
        {
            foreach (var action in GetSupportedActions(handler.SupportedActions))
            {
                if (!_handlersByAction.TryGetValue(action, out var handlers))
                {
                    handlers = new List<IAIBridgeHandler>();
                    _handlersByAction[action] = handlers;
                }

                if (!handlers.Contains(handler))
                {
                    handlers.Add(handler);
                }
            }
        }

        private void UnindexHandler(IAIBridgeHandler handler)
        {
            foreach (var action in GetSupportedActions(handler.SupportedActions))
            {
                if (_handlersByAction.TryGetValue(action, out var handlers))
                {
                    handlers.Remove(handler);
                    if (handlers.Count == 0)
                    {
                        _handlersByAction.Remove(action);
                    }
                }
            }
        }

        private void IndexAsyncHandler(IAIBridgeAsyncHandler handler)
        {
            foreach (var action in GetSupportedActions(handler.SupportedActions))
            {
                if (!_asyncHandlersByAction.TryGetValue(action, out var handlers))
                {
                    handlers = new List<IAIBridgeAsyncHandler>();
                    _asyncHandlersByAction[action] = handlers;
                }

                if (!handlers.Contains(handler))
                {
                    handlers.Add(handler);
                }
            }
        }

        private void UnindexAsyncHandler(IAIBridgeAsyncHandler handler)
        {
            foreach (var action in GetSupportedActions(handler.SupportedActions))
            {
                if (_asyncHandlersByAction.TryGetValue(action, out var handlers))
                {
                    handlers.Remove(handler);
                    if (handlers.Count == 0)
                    {
                        _asyncHandlersByAction.Remove(action);
                    }
                }
            }
        }

        private static IEnumerable<string> GetSupportedActions(string[] actions)
        {
            if (actions == null)
            {
                yield break;
            }

            foreach (var action in actions.Where(a => !string.IsNullOrWhiteSpace(a)))
            {
                yield return action;
            }
        }
    }
}
