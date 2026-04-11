using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Main entry point for AI Bridge.
    /// Manages polling loop and command processing.
    /// Auto-initialized via [InitializeOnLoad].
    /// </summary>
    [InitializeOnLoad]
    public static class AIBridge
    {
        /// <summary>
        /// Polling interval in seconds
        /// </summary>
        private const float IDLE_POLL_INTERVAL = 0.1f;
        private const float BUSY_POLL_INTERVAL = 0.02f;

        /// <summary>
        /// Maximum commands to process per frame
        /// </summary>
        private const int MAX_COMMANDS_PER_FRAME = 5;

        private static double _lastPollTime;
        private static CommandWatcher _watcher;
        private static bool _enabled = true;

        /// <summary>
        /// Communication directory path
        /// </summary>
        public static string BridgeDirectory { get; private set; }

        public static string WatcherBackend => _watcher?.BackendDescription ?? "uninitialized";
        public static Dictionary<string, object> WatcherDiagnostics => _watcher?.GetDiagnosticsSnapshot();

        /// <summary>
        /// Enable or disable the bridge
        /// </summary>
        public static bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                AIBridgeLogger.LogInfo($"AI Bridge {(_enabled ? "enabled" : "disabled")}");
            }
        }

        static AIBridge()
        {
            Initialize();
        }

        /// <summary>
        /// Initialize the bridge
        /// </summary>
        private static void Initialize()
        {
            // Get the exchange directory inside the package (Tools~/Exchange)
            BridgeDirectory = GetExchangeDirectory();

            // Initialize components
            CommandRegistry.Initialize();
            _watcher = new CommandWatcher(BridgeDirectory);

            // Subscribe to editor update
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            // Handle play mode changes
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            AIBridgeLogger.LogInfo($"AI Bridge initialized. Directory: {BridgeDirectory}");
            AIBridgeLogger.LogInfo($"Registered commands: {string.Join(", ", CommandRegistry.GetRegisteredTypes())}");
        }

        /// <summary>
        /// Editor update callback - main polling loop
        /// </summary>
        private static void OnEditorUpdate()
        {
            if (!_enabled)
            {
                return;
            }

            var currentTime = EditorApplication.timeSinceStartup;
            var pollInterval = _watcher != null && _watcher.HasPendingWork
                ? BUSY_POLL_INTERVAL
                : IDLE_POLL_INTERVAL;

            if (currentTime - _lastPollTime < pollInterval)
            {
                return;
            }
            _lastPollTime = currentTime;

            // Scan for new commands
            _watcher.ScanForCommands();

            // Process commands (limited per frame to prevent blocking)
            var processed = 0;
            while (processed < MAX_COMMANDS_PER_FRAME && _watcher.ProcessOneCommand())
            {
                processed++;
            }
        }

        /// <summary>
        /// Handle play mode state changes
        /// </summary>
        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            switch (state)
            {
                case PlayModeStateChange.ExitingEditMode:
                    // Entering play mode - continue processing
                    break;

                case PlayModeStateChange.EnteredPlayMode:
                    // In play mode - still process commands
                    break;

                case PlayModeStateChange.ExitingPlayMode:
                    // Exiting play mode
                    break;

                case PlayModeStateChange.EnteredEditMode:
                    // Back to edit mode - reinitialize if needed
                    break;
            }
        }

        /// <summary>
        /// Manually trigger a scan and process cycle
        /// </summary>
        [MenuItem("AIBridge/Process Commands Now")]
        public static void ProcessCommandsNow()
        {
            _watcher.ScanForCommands();
            while (_watcher.ProcessOneCommand())
            {
                // Process all pending commands
            }
        }

        /// <summary>
        /// Open the bridge directory in file explorer
        /// </summary>
        [MenuItem("AIBridge/Open Bridge Directory")]
        public static void OpenBridgeDirectory()
        {
            if (!Directory.Exists(BridgeDirectory))
            {
                Directory.CreateDirectory(BridgeDirectory);
            }
            EditorUtility.RevealInFinder(BridgeDirectory);
        }

        /// <summary>
        /// Toggle debug logging
        /// </summary>
        [MenuItem("AIBridge/Toggle Debug Logging")]
        public static void ToggleDebugLogging()
        {
            AIBridgeLogger.DebugEnabled = !AIBridgeLogger.DebugEnabled;
            AIBridgeLogger.LogInfo($"Debug logging {(AIBridgeLogger.DebugEnabled ? "enabled" : "disabled")}");
        }

        /// <summary>
        /// Get the exchange directory path in the Unity project root
        /// </summary>
        private static string GetExchangeDirectory()
        {
            // Use AIBridgeCache in Unity project root for better compatibility with git/UPM installation
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.Combine(projectRoot, "AIBridgeCache");
        }
    }
}
