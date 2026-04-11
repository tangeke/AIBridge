using System.Collections.Generic;
using System.Text;
using AIBridgeCLI.Core;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Help command builder: query the Unity-side command catalog.
    /// </summary>
    public class HelpCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "help";
        public override string Description => "Get machine-readable help for available Unity commands";

        public override string[] Actions => new string[0];

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            [""] = new List<ParameterInfo>
            {
                new ParameterInfo("command", "Optional command type to describe", false),
                new ParameterInfo("query", "Optional search query over command names, descriptions, and actions", false),
                new ParameterInfo("category", "Optional category filter such as assets, scenes, editor, diagnostics, or project", false)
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

            if (!string.IsNullOrWhiteSpace(action))
            {
                request.@params["command"] = action;
            }

            if (options.TryGetValue("command", out var command) && !string.IsNullOrWhiteSpace(command))
            {
                request.@params["command"] = command;
            }

            if (options.TryGetValue("query", out var query) && !string.IsNullOrWhiteSpace(query))
            {
                request.@params["query"] = query;
            }

            if (options.TryGetValue("category", out var category) && !string.IsNullOrWhiteSpace(category))
            {
                request.@params["category"] = category;
            }

            return request;
        }

        public override string GetHelp(string action = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("help: Get machine-readable help for available Unity commands");
            sb.AppendLine();
            sb.AppendLine("Parameters:");
            sb.AppendLine("  --command             (optional) Specific Unity command type to describe");
            sb.AppendLine("  --query               (optional) Search command names, descriptions, and actions");
            sb.AppendLine("  --category            (optional) Filter by command category");
            sb.AppendLine();
            sb.AppendLine("Usage: AIBridgeCLI help");
            sb.AppendLine("       AIBridgeCLI help <command-type>");
            sb.AppendLine("       AIBridgeCLI help --command <command-type>");
            sb.AppendLine("       AIBridgeCLI help --query asset");
            sb.AppendLine("       AIBridgeCLI help --category scenes");
            return sb.ToString();
        }
    }
}
