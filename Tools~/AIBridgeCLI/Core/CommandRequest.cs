using System.Collections.Generic;

namespace AIBridgeCLI.Core
{
    /// <summary>
    /// Represents a command request to be sent to Unity
    /// </summary>
    public class CommandRequest
    {
        public string id { get; set; }
        public string type { get; set; }
        public Dictionary<string, object> @params { get; set; }
        public string clientId { get; set; }
        public string sessionId { get; set; }
        public string batchId { get; set; }
        public string parentId { get; set; }
        public string submittedAtUtc { get; set; }
        public bool cancellable { get; set; } = true;
        public Dictionary<string, object> metadata { get; set; }
    }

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
    /// Represents a command result from Unity
    /// </summary>
    public class CommandResult
    {
        public string id { get; set; }
        public bool success { get; set; }
        public string status { get; set; }
        public string error { get; set; }
        public object data { get; set; }
        public long executionTime { get; set; }
        public string type { get; set; }
        public string clientId { get; set; }
        public string sessionId { get; set; }
        public string batchId { get; set; }
        public string parentId { get; set; }
        public string submittedAtUtc { get; set; }
        public string queuedAtUtc { get; set; }
        public string startedAtUtc { get; set; }
        public string completedAtUtc { get; set; }
        public double? progress { get; set; }
        public string phase { get; set; }
        public string lastHeartbeatUtc { get; set; }
        public string lastMessage { get; set; }
        public bool cancellable { get; set; }
        public bool cancellationRequested { get; set; }
        public string cancellationReason { get; set; }
        public Dictionary<string, object> metadata { get; set; }
    }

    public class CommandControlRequest
    {
        public string action { get; set; }
        public string commandId { get; set; }
        public string clientId { get; set; }
        public string sessionId { get; set; }
        public string createdAtUtc { get; set; }
        public string reason { get; set; }
        public Dictionary<string, object> metadata { get; set; }
    }
}
