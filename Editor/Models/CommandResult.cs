using System;
using System.Collections.Generic;

namespace AIBridge.Editor
{
    public static class CommandStatus
    {
        public const string Created = "created";
        public const string Queued = "queued";
        public const string Running = "running";
        public const string Succeeded = "succeeded";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";
        public const string Timeout = "timeout";

        public static bool IsTerminal(string status)
        {
            return status == Succeeded
                   || status == Failed
                   || status == Cancelled
                   || status == Timeout;
        }
    }

    /// <summary>
    /// Command execution result returned to AI Code assistant
    /// </summary>
    [Serializable]
    public class CommandResult
    {
        /// <summary>
        /// Command ID (matches request ID)
        /// </summary>
        public string id;

        /// <summary>
        /// Whether command executed successfully
        /// </summary>
        public bool success;

        /// <summary>
        /// Command lifecycle status.
        /// </summary>
        public string status = CommandStatus.Created;

        /// <summary>
        /// Result data (command-specific)
        /// </summary>
        public object data;

        /// <summary>
        /// Error message if failed
        /// </summary>
        public string error;

        /// <summary>
        /// Execution time in milliseconds
        /// </summary>
        public long executionTime;

        /// <summary>
        /// Command type for easier status queries.
        /// </summary>
        public string type;

        /// <summary>
        /// Client metadata echoed from the request.
        /// </summary>
        public string clientId;
        public string sessionId;
        public string batchId;
        public string parentId;
        public string submittedAtUtc;
        public string queuedAtUtc;
        public string startedAtUtc;
        public string completedAtUtc;
        public double? progress;
        public string phase;
        public string lastHeartbeatUtc;
        public string lastMessage;
        public bool cancellable;
        public bool cancellationRequested;
        public string cancellationReason;
        public Dictionary<string, object> metadata;

        public bool IsTerminal => CommandStatus.IsTerminal(status);

        /// <summary>
        /// Create a successful result
        /// </summary>
        public static CommandResult Success(string id, object data = null)
        {
            return new CommandResult
            {
                id = id,
                success = true,
                status = CommandStatus.Succeeded,
                data = data,
                error = null,
                progress = 1d,
                phase = CommandStatus.Succeeded,
                lastHeartbeatUtc = DateTime.UtcNow.ToString("O"),
                completedAtUtc = DateTime.UtcNow.ToString("O")
            };
        }

        /// <summary>
        /// Create a failed result
        /// </summary>
        public static CommandResult Failure(string id, string error)
        {
            return new CommandResult
            {
                id = id,
                success = false,
                status = CommandStatus.Failed,
                data = null,
                error = error,
                progress = 1d,
                phase = CommandStatus.Failed,
                lastHeartbeatUtc = DateTime.UtcNow.ToString("O"),
                completedAtUtc = DateTime.UtcNow.ToString("O")
            };
        }

        public static CommandResult Cancelled(string id, string reason = null)
        {
            return new CommandResult
            {
                id = id,
                success = false,
                status = CommandStatus.Cancelled,
                error = reason ?? "Command cancelled",
                progress = 1d,
                phase = CommandStatus.Cancelled,
                lastHeartbeatUtc = DateTime.UtcNow.ToString("O"),
                cancellationRequested = true,
                cancellationReason = reason,
                completedAtUtc = DateTime.UtcNow.ToString("O")
            };
        }

        /// <summary>
        /// Create a failed result from exception
        /// </summary>
        public static CommandResult FromException(string id, Exception ex)
        {
            return new CommandResult
            {
                id = id,
                success = false,
                status = CommandStatus.Failed,
                data = null,
                error = $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}",
                progress = 1d,
                phase = CommandStatus.Failed,
                lastHeartbeatUtc = DateTime.UtcNow.ToString("O"),
                completedAtUtc = DateTime.UtcNow.ToString("O")
            };
        }

        public static CommandResult CreateStatus(CommandRequest request, string status)
        {
            return new CommandResult
            {
                id = request.id,
                type = request.type,
                status = status,
                success = false,
                clientId = request.clientId,
                sessionId = request.sessionId,
                batchId = request.batchId,
                parentId = request.parentId,
                submittedAtUtc = request.submittedAtUtc,
                progress = status == CommandStatus.Queued ? 0d : 0.1d,
                phase = status,
                lastHeartbeatUtc = DateTime.UtcNow.ToString("O"),
                lastMessage = status == CommandStatus.Queued ? "Command queued" : "Command started",
                cancellable = request.cancellable,
                metadata = request.metadata != null
                    ? new Dictionary<string, object>(request.metadata)
                    : null
            };
        }

        public CommandResult WithData(object value)
        {
            data = value;
            return this;
        }
    }
}
