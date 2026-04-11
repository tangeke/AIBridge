using System;
using System.Collections.Generic;

namespace AIBridge.Editor
{
    /// <summary>
    /// Batch command execution.
    /// Supports executing multiple commands in a single request.
    /// </summary>
    public class BatchCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "batch";
        public bool RequiresRefresh => false;

        public bool ShouldRefresh(CommandRequest request)
        {
            var commandsParam = request.GetParam<object>("commands");
            var commands = commandsParam as List<object>;
            if (commands == null || commands.Count == 0)
            {
                return false;
            }

            foreach (var cmdObj in commands)
            {
                if (!(cmdObj is Dictionary<string, object> cmdDict))
                {
                    continue;
                }

                var type = cmdDict.ContainsKey("type") ? cmdDict["type"]?.ToString() : null;
                if (string.IsNullOrWhiteSpace(type) || !CommandRegistry.TryGetCommand(type, out var command))
                {
                    continue;
                }

                var commandParams = cmdDict.ContainsKey("params")
                    ? cmdDict["params"] as Dictionary<string, object>
                    : null;
                var sharedParams = request.GetParam<object>("sharedParams") as Dictionary<string, object>;
                var mergedParams = MergeParams(sharedParams, commandParams);
                var subRequest = new CommandRequest
                {
                    id = request.id,
                    type = type,
                    @params = mergedParams
                };

                if (command is IRefreshAwareCommand refreshAwareCommand)
                {
                    if (refreshAwareCommand.ShouldRefresh(subRequest))
                    {
                        return true;
                    }
                }
                else if (command.RequiresRefresh)
                {
                    return true;
                }
            }

            return false;
        }

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "workflow",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    new CommandActionMetadata { name = "execute", description = "Execute multiple commands in one request.", destructive = true },
                    new CommandActionMetadata { name = "from_file", description = "Execute batch commands from a JSON file.", destructive = true },
                    new CommandActionMetadata { name = "from_lines", description = "CLI convenience: expand line-based commands into a batch request.", destructive = true },
                    new CommandActionMetadata { name = "checkpointed", description = "CLI convenience: create a scene/prefab checkpoint, then execute a batch request.", destructive = true }
                }
            };
        }

        public CommandResult Execute(CommandRequest request)
        {
            var commandsParam = request.GetParam<object>("commands");
            if (commandsParam == null)
            {
                return CommandResult.Failure(request.id, "Missing 'commands' parameter");
            }

            var commands = commandsParam as List<object>;
            if (commands == null || commands.Count == 0)
            {
                return CommandResult.Failure(request.id, "'commands' must be a non-empty array");
            }

            var continueOnError = request.GetParam("continueOnError", true);
            var sharedParams = request.GetParam<object>("sharedParams") as Dictionary<string, object>;
            var results = new List<object>();
            var successCount = 0;
            var failureCount = 0;
            var cancelled = false;

            foreach (var cmdObj in commands)
            {
                if (CommandExecution.CancellationRequested)
                {
                    cancelled = true;
                    results.Add(new
                    {
                        success = false,
                        status = CommandStatus.Cancelled,
                        error = CommandExecution.CancellationReason ?? "Batch cancelled"
                    });
                    break;
                }

                try
                {
                    var cmdDict = cmdObj as Dictionary<string, object>;
                    if (cmdDict == null)
                    {
                        results.Add(new { success = false, error = "Invalid command format" });
                        failureCount++;
                        continue;
                    }

                    var subRequest = new CommandRequest
                    {
                        id = $"{request.id}_{results.Count}",
                        type = cmdDict.ContainsKey("type") ? cmdDict["type"]?.ToString() : null,
                        @params = cmdDict.ContainsKey("params")
                            ? MergeParams(sharedParams, cmdDict["params"] as Dictionary<string, object>)
                            : MergeParams(sharedParams, null),
                        clientId = request.clientId,
                        sessionId = request.sessionId,
                        batchId = string.IsNullOrEmpty(request.batchId) ? request.id : request.batchId,
                        parentId = request.id,
                        submittedAtUtc = request.submittedAtUtc,
                        cancellable = request.cancellable,
                        metadata = request.metadata != null ? new Dictionary<string, object>(request.metadata) : null
                    };
                    var label = cmdDict.ContainsKey("label") ? cmdDict["label"]?.ToString() : null;
                    var action = subRequest.GetParam<string>("action", null);

                    if (string.IsNullOrEmpty(subRequest.type))
                    {
                        results.Add(new { label = label, success = false, status = CommandStatus.Failed, error = "Missing 'type' in command" });
                        failureCount++;
                        if (!continueOnError) break;
                        continue;
                    }

                    if (!CommandRegistry.TryGetCommand(subRequest.type, out var command))
                    {
                        results.Add(new { label = label, type = subRequest.type, action = action, success = false, status = CommandStatus.Failed, error = $"Unknown command: {subRequest.type}" });
                        failureCount++;
                        if (!continueOnError) break;
                        continue;
                    }

                    var startedAt = DateTime.UtcNow;
                    var result = command.Execute(subRequest);
                    var status = result?.status;
                    if (string.IsNullOrEmpty(status))
                    {
                        status = result != null && result.success ? CommandStatus.Succeeded : CommandStatus.Failed;
                    }

                    results.Add(new
                    {
                        id = subRequest.id,
                        label = label,
                        type = subRequest.type,
                        action = action,
                        success = result != null && result.success,
                        status = status,
                        startedAtUtc = startedAt.ToString("O"),
                        data = result?.data,
                        error = result?.error,
                        executionTime = result?.executionTime ?? 0
                    });

                    if (result != null && result.success) successCount++;
                    else failureCount++;

                    if ((!continueOnError && (result == null || !result.success)) || status == CommandStatus.Cancelled)
                    {
                        if (status == CommandStatus.Cancelled)
                        {
                            cancelled = true;
                        }
                        break;
                    }
                }
                catch (Exception ex)
                {
                    results.Add(new { success = false, status = CommandStatus.Failed, error = ex.Message });
                    failureCount++;
                    if (!continueOnError) break;
                }
            }

            if (cancelled)
            {
                return CommandResult.Cancelled(request.id, CommandExecution.CancellationReason ?? "Batch cancelled")
                    .WithData(new
                    {
                        totalCommands = commands.Count,
                        processedCommands = results.Count,
                        successCount = successCount,
                        failureCount = failureCount,
                        results = results
                    });
            }

            var summary = new
            {
                totalCommands = commands.Count,
                processedCommands = results.Count,
                successCount = successCount,
                failureCount = failureCount,
                continueOnError = continueOnError,
                results = results
            };

            return failureCount == 0
                ? CommandResult.Success(request.id, summary)
                : CommandResult.Failure(request.id, $"Batch completed with {failureCount} failed command(s)").WithData(summary);
        }

        private Dictionary<string, object> MergeParams(Dictionary<string, object> sharedParams, Dictionary<string, object> commandParams)
        {
            var merged = sharedParams != null
                ? new Dictionary<string, object>(sharedParams)
                : new Dictionary<string, object>();

            if (commandParams == null)
            {
                return merged;
            }

            foreach (var entry in commandParams)
            {
                merged[entry.Key] = entry.Value;
            }

            return merged;
        }
    }
}
