using System;
using System.Collections.Generic;
using System.IO;
using AIBridgeCLI.Core;
using Newtonsoft.Json;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Batch command builder: execute multiple commands at once
    /// </summary>
    public class BatchCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "batch";
        public override string Description => "Execute multiple commands in a batch";

        public override string[] Actions => new[] { "execute", "from_file", "from_lines", "checkpointed" };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["execute"] = new List<ParameterInfo>
            {
                new ParameterInfo("commands", "JSON array of commands", true),
                new ParameterInfo("continueOnError", "Continue processing after a failed sub-command", false, "true"),
                new ParameterInfo("sharedParams", "JSON object merged into each command params", false)
            },
            ["from_file"] = new List<ParameterInfo>
            {
                new ParameterInfo("file", "Path to JSON file containing commands", true),
                new ParameterInfo("continueOnError", "Continue processing after a failed sub-command", false, "true"),
                new ParameterInfo("sharedParams", "JSON object merged into each command params", false)
            },
            ["from_lines"] = new List<ParameterInfo>
            {
                new ParameterInfo("file", "Path to text file containing one CLI command per line", true),
                new ParameterInfo("continueOnError", "Continue processing after a failed sub-command", false, "true")
            },
            ["checkpointed"] = new List<ParameterInfo>
            {
                new ParameterInfo("scope", "checkpoint scope: scene or prefab", true),
                new ParameterInfo("scenePath", "Scene path for scene scope", false),
                new ParameterInfo("prefabPath", "Prefab path for prefab scope", false),
                new ParameterInfo("file", "Path to text file containing one CLI command per line", true),
                new ParameterInfo("name", "Optional checkpoint name", false),
                new ParameterInfo("message", "Optional checkpoint message", false),
                new ParameterInfo("continueOnError", "Continue processing after a failed sub-command", false, "true")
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

            List<CommandRequest> commands = null;

            if (action == "from_lines")
            {
                if (!options.TryGetValue("file", out var filePath))
                {
                    throw new ArgumentException("Missing required parameter: --file");
                }

                if (!File.Exists(filePath))
                {
                    throw new ArgumentException($"File not found: {filePath}");
                }

                var lines = File.ReadAllLines(filePath);
                var multi = new MultiCommandBuilder();
                var built = multi.BuildFromCommands(lines, options);
                if (options.TryGetValue("continueOnError", out var continueOnErrorText))
                {
                    built.@params["continueOnError"] = bool.TryParse(continueOnErrorText, out var parsed) ? parsed : true;
                }
                return built;
            }

            if (action == "checkpointed")
            {
                return BuildCheckpointed(options);
            }

            if (action == "from_file")
            {
                if (!options.TryGetValue("file", out var filePath))
                {
                    throw new ArgumentException("Missing required parameter: --file");
                }

                if (!File.Exists(filePath))
                {
                    throw new ArgumentException($"File not found: {filePath}");
                }

                var json = File.ReadAllText(filePath);
                commands = JsonConvert.DeserializeObject<List<CommandRequest>>(json);
            }
            else if (options.TryGetValue("commands", out var commandsJson))
            {
                commands = JsonConvert.DeserializeObject<List<CommandRequest>>(commandsJson);
            }
            else if (options.TryGetValue("json", out var jsonValue))
            {
                var batchData = JsonConvert.DeserializeObject<Dictionary<string, object>>(jsonValue);
                if (batchData.TryGetValue("commands", out var cmds))
                {
                    commands = JsonConvert.DeserializeObject<List<CommandRequest>>(JsonConvert.SerializeObject(cmds));
                }
            }

            if (commands == null || commands.Count == 0)
            {
                throw new ArgumentException("No commands provided for batch execution");
            }

            // Ensure each command has an ID
            foreach (var cmd in commands)
            {
                if (string.IsNullOrEmpty(cmd.id))
                {
                    cmd.id = PathHelper.GenerateCommandId();
                }
            }

            request.@params["commands"] = commands;
            if (options.TryGetValue("continueOnError", out var continueOnError))
            {
                request.@params["continueOnError"] = bool.TryParse(continueOnError, out var parsed) ? parsed : true;
            }

            if (options.TryGetValue("sharedParams", out var sharedParamsJson))
            {
                request.@params["sharedParams"] = JsonConvert.DeserializeObject<Dictionary<string, object>>(sharedParamsJson);
            }

            return request;
        }

        private CommandRequest BuildCheckpointed(Dictionary<string, string> options)
        {
            if (!options.TryGetValue("scope", out var scope))
            {
                throw new ArgumentException("Missing required parameter: --scope");
            }

            if (!options.TryGetValue("file", out var filePath))
            {
                throw new ArgumentException("Missing required parameter: --file");
            }

            if (!File.Exists(filePath))
            {
                throw new ArgumentException($"File not found: {filePath}");
            }

            var normalizedScope = scope.ToLowerInvariant();
            if (normalizedScope != "scene" && normalizedScope != "prefab")
            {
                throw new ArgumentException("--scope must be 'scene' or 'prefab'");
            }

            var lines = File.ReadAllLines(filePath);
            var multi = new MultiCommandBuilder();
            var body = multi.BuildFromCommands(lines, options);
            var commands = body.@params["commands"] as List<object> ?? new List<object>();

            var checkpointParams = new Dictionary<string, object>();
            if (normalizedScope == "scene")
            {
                if (options.TryGetValue("scenePath", out var scenePath) && !string.IsNullOrWhiteSpace(scenePath)) checkpointParams["scenePath"] = scenePath;
            }
            else
            {
                if (options.TryGetValue("prefabPath", out var prefabPath) && !string.IsNullOrWhiteSpace(prefabPath)) checkpointParams["prefabPath"] = prefabPath;
            }

            if (options.TryGetValue("name", out var name) && !string.IsNullOrWhiteSpace(name)) checkpointParams["name"] = name;
            if (options.TryGetValue("message", out var message) && !string.IsNullOrWhiteSpace(message)) checkpointParams["message"] = message;
            checkpointParams["action"] = "checkpoint_create";

            commands.Insert(0, new Dictionary<string, object>
            {
                ["type"] = normalizedScope,
                ["label"] = $"{normalizedScope}:checkpoint_create",
                ["params"] = checkpointParams
            });

            return new CommandRequest
            {
                id = PathHelper.GenerateCommandId(),
                type = Type,
                @params = new Dictionary<string, object>
                {
                    ["commands"] = commands,
                    ["continueOnError"] = options.TryGetValue("continueOnError", out var continueOnErrorText) && bool.TryParse(continueOnErrorText, out var parsed) ? parsed : true
                }
            };
        }
    }
}
