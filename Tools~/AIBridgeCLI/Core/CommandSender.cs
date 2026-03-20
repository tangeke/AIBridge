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

            // Wait for result
            var startTime = DateTime.Now;
            CommandResult lastSeen = null;

            while ((DateTime.Now - startTime).TotalMilliseconds < _timeout)
            {
                if (File.Exists(resultFile))
                {
                    var result = TryReadCommandResult(resultFile);
                    if (result != null)
                    {
                        lastSeen = result;
                        if (CommandStatus.IsTerminal(result.status))
                        {
                            return result;
                        }
                    }
                }

                Thread.Sleep(_pollInterval);
            }

            return new CommandResult
            {
                id = request.id,
                success = false,
                type = request.type,
                clientId = request.clientId,
                sessionId = request.sessionId,
                status = CommandStatus.Timeout,
                submittedAtUtc = request.submittedAtUtc,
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
            var startTime = DateTime.Now;
            CommandResult lastSeen = null;

            while ((DateTime.Now - startTime).TotalMilliseconds < _timeout)
            {
                var result = GetStatus(commandId);
                if (result != null)
                {
                    lastSeen = result;
                    if (CommandStatus.IsTerminal(result.status))
                    {
                        return result;
                    }
                }

                Thread.Sleep(_pollInterval);
            }

            return new CommandResult
            {
                id = commandId,
                success = false,
                status = CommandStatus.Timeout,
                error = lastSeen == null
                    ? $"Timeout waiting for command {commandId}."
                    : $"Timeout waiting for command {commandId}. Last known status: {lastSeen.status}.",
                data = lastSeen?.data,
                startedAtUtc = lastSeen?.startedAtUtc,
                queuedAtUtc = lastSeen?.queuedAtUtc
            };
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
            }
            catch
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }

                File.Move(tempPath, filePath);
            }
        }

    }
}
