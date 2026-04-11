using System;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace AIBridgeCLI.Core
{
    /// <summary>
    /// Handles sending commands and receiving results
    /// </summary>
    public class CommandSender
    {
        private readonly string _commandsDir;
        private readonly string _resultsDir;
        private readonly string _controlDir;
        private readonly int _timeout;
        private readonly int _pollInterval;
        private readonly string _clientId;
        private readonly string _sessionId;

        /// <summary>
        /// Create a new CommandSender
        /// </summary>
        /// <param name="timeout">Timeout in milliseconds (default: 30000)</param>
        /// <param name="pollInterval">Poll interval in milliseconds (default: 50)</param>
        public CommandSender(int timeout = 30000, int pollInterval = 50, string clientId = null, string sessionId = null)
        {
            _commandsDir = PathHelper.GetCommandsDirectory();
            _resultsDir = PathHelper.GetResultsDirectory();
            _controlDir = PathHelper.GetControlDirectory();
            _timeout = timeout;
            _pollInterval = pollInterval;
            _clientId = string.IsNullOrWhiteSpace(clientId) ? PathHelper.GetDefaultClientId() : clientId;
            _sessionId = string.IsNullOrWhiteSpace(sessionId) ? PathHelper.GetDefaultSessionId() : sessionId;

            PathHelper.EnsureDirectoriesExist();
        }

        /// <summary>
        /// Send a command and wait for result
        /// </summary>
        public CommandResult SendCommand(CommandRequest request)
        {
            PrepareRequest(request);
            var resultFile = Path.Combine(_resultsDir, $"{request.id}.json");

            WriteJsonAtomically(Path.Combine(_commandsDir, $"{request.id}.json"), request);

            return WaitForTerminalResult(
                request.id,
                request.type,
                request.clientId,
                request.sessionId,
                request.submittedAtUtc,
                () => TryReadCommandResult(resultFile));
        }

        private CommandResult WaitForTerminalResult(
            string commandId,
            string commandType,
            string clientId,
            string sessionId,
            string submittedAtUtc,
            Func<CommandResult> readResult)
        {
            var startTime = DateTime.UtcNow;
            CommandResult lastSeen = null;

            using (var watcher = CreateResultWatcher(commandId))
            {
                while ((DateTime.UtcNow - startTime).TotalMilliseconds < _timeout)
                {
                    var result = readResult();
                    if (result != null)
                    {
                        lastSeen = result;
                        if (CommandStatus.IsTerminal(result.status))
                        {
                            return result;
                        }
                    }

                    var elapsedMs = (int)Math.Max(0d, (DateTime.UtcNow - startTime).TotalMilliseconds);
                    var remainingMs = _timeout - elapsedMs;
                    if (remainingMs <= 0)
                    {
                        break;
                    }

                    if (watcher != null && watcher.IsHealthy)
                    {
                        watcher.Wait(Math.Min(remainingMs, Math.Max(_pollInterval, 250)));
                    }
                    else
                    {
                        Thread.Sleep(Math.Min(remainingMs, _pollInterval));
                    }
                }
            }

            return new CommandResult
            {
                id = commandId,
                success = false,
                type = commandType,
                clientId = clientId,
                sessionId = sessionId,
                status = CommandStatus.Timeout,
                submittedAtUtc = submittedAtUtc,
                queuedAtUtc = lastSeen?.queuedAtUtc,
                startedAtUtc = lastSeen?.startedAtUtc,
                error = lastSeen == null
                    ? $"Timeout waiting for result after {_timeout}ms. Make sure Unity Editor is running and AIBridge is active."
                    : $"Timeout waiting for terminal result after {_timeout}ms. Last known status: {lastSeen.status}.",
                data = lastSeen?.data
            };
        }

        /// <summary>
        /// Send a command without waiting for result
        /// </summary>
        public string SendCommandNoWait(CommandRequest request)
        {
            PrepareRequest(request);
            WriteJsonAtomically(Path.Combine(_commandsDir, $"{request.id}.json"), request);

            return request.id;
        }

        /// <summary>
        /// Check if a result is available for a given command ID
        /// </summary>
        public CommandResult TryGetResult(string commandId)
        {
            var resultFile = Path.Combine(_resultsDir, $"{commandId}.json");
            return TryReadCommandResult(resultFile);
        }

        public CommandResult GetStatus(string commandId)
        {
            var resultFile = Path.Combine(_resultsDir, $"{commandId}.json");
            var result = TryReadCommandResult(resultFile);
            if (result != null)
            {
                return result;
            }

            var commandFile = Path.Combine(_commandsDir, $"{commandId}.json");
            if (File.Exists(commandFile))
            {
                return new CommandResult
                {
                    id = commandId,
                    success = false,
                    status = CommandStatus.Created,
                    error = null
                };
            }

            return null;
        }

        public CommandResult WaitForCommand(string commandId)
        {
            return WaitForTerminalResult(commandId, null, null, null, null, () => GetStatus(commandId));
        }

        public bool RequestCancellation(string commandId, string reason = null)
        {
            var control = new CommandControlRequest
            {
                action = "cancel",
                commandId = commandId,
                clientId = _clientId,
                sessionId = _sessionId,
                createdAtUtc = DateTime.UtcNow.ToString("O"),
                reason = reason
            };

            WriteJsonAtomically(Path.Combine(_controlDir, $"{commandId}.cancel.json"), control);
            return true;
        }

        private void PrepareRequest(CommandRequest request)
        {
            if (string.IsNullOrEmpty(request.id))
            {
                request.id = PathHelper.GenerateCommandId();
            }

            if (string.IsNullOrWhiteSpace(request.clientId))
            {
                request.clientId = _clientId;
            }

            if (string.IsNullOrWhiteSpace(request.sessionId))
            {
                request.sessionId = _sessionId;
            }

            if (string.IsNullOrWhiteSpace(request.submittedAtUtc))
            {
                request.submittedAtUtc = DateTime.UtcNow.ToString("O");
            }

            request.metadata ??= new System.Collections.Generic.Dictionary<string, object>();
            if (!request.metadata.ContainsKey("workingDirectory"))
            {
                request.metadata["workingDirectory"] = Directory.GetCurrentDirectory();
            }
            if (!request.metadata.ContainsKey("transport"))
            {
                request.metadata["transport"] = "file";
            }
            if (!request.metadata.ContainsKey("sender"))
            {
                request.metadata["sender"] = "AIBridgeCLI";
            }
            if (!request.metadata.ContainsKey("processId"))
            {
                request.metadata["processId"] = Environment.ProcessId;
            }
        }

        private CommandResult TryReadCommandResult(string resultFile)
        {
            if (!File.Exists(resultFile))
            {
                return null;
            }

            try
            {
                var resultJson = File.ReadAllText(resultFile, Encoding.UTF8);
                var result = JsonConvert.DeserializeObject<CommandResult>(resultJson);
                if (result == null)
                {
                    return null;
                }

                return result;
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static void WriteJsonAtomically(string filePath, object value)
        {
            var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonConvert.SerializeObject(value, Formatting.None);
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));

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
                    Thread.Sleep(10 * (attempt + 1));
                }
                catch (UnauthorizedAccessException) when (attempt < 4)
                {
                    Thread.Sleep(10 * (attempt + 1));
                }
            }

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            File.Move(tempPath, filePath);
        }

        private ResultWatcher CreateResultWatcher(string commandId)
        {
            try
            {
                return new ResultWatcher(_resultsDir, $"{commandId}.json");
            }
            catch
            {
                return null;
            }
        }

        private sealed class ResultWatcher : IDisposable
        {
            private readonly AutoResetEvent _signal = new AutoResetEvent(false);
            private readonly FileSystemWatcher _watcher;

            public bool IsHealthy { get; private set; } = true;

            public ResultWatcher(string resultsDir, string fileName)
            {
                _watcher = new FileSystemWatcher(resultsDir, fileName)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
                };

                FileSystemEventHandler onChange = (_, __) => _signal.Set();
                RenamedEventHandler onRename = (_, __) => _signal.Set();

                _watcher.Created += onChange;
                _watcher.Changed += onChange;
                _watcher.Renamed += onRename;
                _watcher.Error += (_, __) =>
                {
                    IsHealthy = false;
                    _signal.Set();
                };
                _watcher.EnableRaisingEvents = true;
            }

            public void Wait(int timeoutMs)
            {
                _signal.WaitOne(timeoutMs);
            }

            public void Dispose()
            {
                _watcher?.Dispose();
                _signal.Dispose();
            }
        }

    }
}
