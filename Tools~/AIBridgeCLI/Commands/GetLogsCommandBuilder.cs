using System.Collections.Generic;
using AIBridgeCLI.Core;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// GetLogs command builder: retrieve Unity console logs
    /// </summary>
    public class GetLogsCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "get_logs";
        public override string Description => "Get, summarize, or clear Unity console logs";

        public override string[] Actions => new[] { "get", "clear", "summary" };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["get"] = new List<ParameterInfo>
            {
                new ParameterInfo("count", "Maximum number of log entries", false, "50"),
                new ParameterInfo("logType", "Filter by type: all, Log, Warning, Error", false, "all")
            },
            ["clear"] = new List<ParameterInfo>(),
            ["summary"] = new List<ParameterInfo>
            {
                new ParameterInfo("count", "Maximum number of latest log entries to summarize", false, "50")
            },
            [""] = new List<ParameterInfo>
            {
                new ParameterInfo("count", "Maximum number of log entries", false, "50"),
                new ParameterInfo("logType", "Filter by type: all, Log, Warning, Error", false, "all")
            }
        };

        public override CommandRequest Build(string action, Dictionary<string, string> options)
        {
            var request = new CommandRequest
            {
                id = PathHelper.GenerateCommandId(),
                type = Type,
                @params = new Dictionary<string, object>()
            };

            if (!string.IsNullOrWhiteSpace(action) && !string.Equals(action, "get", System.StringComparison.OrdinalIgnoreCase))
            {
                request.@params["action"] = action;
            }

            foreach (var kvp in options)
            {
                if (kvp.Key == "json" || kvp.Key == "stdin" || kvp.Key == "timeout" || kvp.Key == "no-wait" || kvp.Key == "raw" || kvp.Key == "quiet" || kvp.Key == "help" || kvp.Key == "client-id" || kvp.Key == "session-id") continue;
                request.@params[kvp.Key] = ParseValue(kvp.Value);
            }

            return request;
        }
    }
}
