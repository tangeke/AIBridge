using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using AIBridgeCLI.Commands;
using AIBridgeCLI.Core;
using Newtonsoft.Json;

namespace AIBridgeCLI
{
    class Program
    {
        private const int DEFAULT_TIMEOUT = 30000;
        private const int MULTI_COMMAND_TIMEOUT = 30000;

        static int Main(string[] args)
        {
            // Set console output encoding to UTF-8
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.InputEncoding = System.Text.Encoding.UTF8;

            try
            {
                return Run(args);
            }
            catch (Exception ex)
            {
                OutputFormatter.PrintError(ex.Message);
                return 1;
            }
        }

        static int Run(string[] args)
        {
            // Initialize command registry
            CommandRegistry.Initialize();

            // Parse arguments
            var parsed = ParseArguments(args);

            // Handle global options
            var timeout = parsed.GetInt("timeout", DEFAULT_TIMEOUT);
            var noWait = parsed.GetBool("no-wait");
            var raw = parsed.GetBool("raw");
            var quiet = parsed.GetBool("quiet");
            var help = parsed.GetBool("help");
            var stdin = parsed.GetBool("stdin");
            var clientId = parsed.GetString("client-id");
            var sessionId = parsed.GetString("session-id");

            var outputMode = quiet ? OutputMode.Quiet : (raw ? OutputMode.Raw : OutputMode.Pretty);

            // Handle multi command (special case - executes multiple commands efficiently)
            if (parsed.CommandType != null && parsed.CommandType.Equals("multi", StringComparison.OrdinalIgnoreCase))
            {
                return HandleMultiCommand(parsed, stdin, timeout, noWait, outputMode);
            }

            // Handle help
            if (help || parsed.CommandType == null)
            {
                if (parsed.CommandType != null && CommandRegistry.TryGet(parsed.CommandType, out var cmdBuilder))
                {
                    Console.WriteLine(cmdBuilder.GetHelp(parsed.Action));
                }
                else
                {
                    Console.WriteLine(CommandRegistry.GetGlobalHelp());
                }
                return 0;
            }

            // Handle focus command (CLI-only, no Unity communication needed)
            if (parsed.CommandType.Equals("focus", StringComparison.OrdinalIgnoreCase))
            {
                var focusResult = FocusCommand.Execute();
                if (outputMode == OutputMode.Raw || outputMode == OutputMode.Quiet)
                {
                    Console.WriteLine(JsonConvert.SerializeObject(focusResult));
                }
                else
                {
                    if (focusResult.Success)
                    {
                        OutputFormatter.PrintSuccess($"Unity Editor focused: {focusResult.WindowTitle} (PID: {focusResult.ProcessId})");
                    }
                    else
                    {
                        OutputFormatter.PrintError(focusResult.Error);
                    }
                }
                return focusResult.Success ? 0 : 1;
            }

            // Handle command utility (status, wait, cancel)
            if (parsed.CommandType.Equals("command", StringComparison.OrdinalIgnoreCase))
            {
                return HandleCommandUtility(parsed, outputMode, timeout, clientId, sessionId);
            }

            // Handle compile dotnet command (CLI-only, no Unity communication needed)
            if (parsed.CommandType.Equals("compile", StringComparison.OrdinalIgnoreCase)
                && parsed.Action?.Equals("dotnet", StringComparison.OrdinalIgnoreCase) == true)
            {
                return HandleDotnetBuild(parsed, timeout, outputMode);
            }

            // Handle compile unity command (requires Unity Editor running)
            if (parsed.CommandType.Equals("compile", StringComparison.OrdinalIgnoreCase)
                && parsed.Action?.Equals("unity", StringComparison.OrdinalIgnoreCase) == true)
            {
                return HandleUnityCompile(parsed, outputMode, noWait, clientId, sessionId);
            }

            // Get command builder
            if (!CommandRegistry.TryGet(parsed.CommandType, out var builder))
            {
                OutputFormatter.PrintError($"Unknown command type: {parsed.CommandType}");
                Console.WriteLine();
                Console.WriteLine("Available commands:");
                foreach (var type in CommandRegistry.GetTypes())
                {
                    Console.WriteLine($"  {type}");
                }
                return 1;
            }

            // Handle action help
            if (parsed.Action == "help" || (parsed.Options.ContainsKey("help") && !string.IsNullOrEmpty(parsed.Action)))
            {
                Console.WriteLine(builder.GetHelp(parsed.Action == "help" ? null : parsed.Action));
                return 0;
            }

            // Handle stdin input
            if (stdin)
            {
                var stdinJson = Console.In.ReadToEnd();
                if (!string.IsNullOrWhiteSpace(stdinJson))
                {
                    try
                    {
                        var stdinParams = JsonConvert.DeserializeObject<Dictionary<string, string>>(stdinJson);
                        foreach (var kvp in stdinParams)
                        {
                            if (!parsed.Options.ContainsKey(kvp.Key))
                            {
                                parsed.Options[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                    catch
                    {
                        // If not a dictionary, treat as json parameter
                        parsed.Options["json"] = stdinJson;
                    }
                }
            }

            // Build command request
            CommandRequest request;
            try
            {
                request = builder.Build(parsed.Action, parsed.Options);
            }
            catch (ArgumentException ex)
            {
                OutputFormatter.PrintError(ex.Message);
                Console.WriteLine();
                Console.WriteLine(builder.GetHelp(parsed.Action));
                return 1;
            }

            // Send command
            var sender = new CommandSender(timeout, clientId: clientId, sessionId: sessionId);

            if (noWait)
            {
                var commandId = sender.SendCommandNoWait(request);
                if (outputMode == OutputMode.Pretty)
                {
                    OutputFormatter.PrintInfo($"Command sent with ID: {commandId}");
                }
                else
                {
                    Console.WriteLine(JsonConvert.SerializeObject(new { id = commandId, status = "sent" }));
                }
                return 0;
            }

            var result = sender.SendCommand(request);
            OutputFormatter.PrintResult(result, outputMode);

            return result.success ? 0 : 1;
        }

        static ParsedArgs ParseArguments(string[] args)
        {
            var result = new ParsedArgs();

            var i = 0;
            while (i < args.Length)
            {
                var arg = args[i];

                if (arg.StartsWith("--"))
                {
                    var key = arg.Substring(2);

                    // Check for boolean flags
                    if (key == "help" || key == "raw" || key == "quiet" || key == "no-wait" || key == "stdin" || key == "show-warnings")
                    {
                        result.Options[key] = "true";
                        i++;
                        continue;
                    }

                    // Key-value pair
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    {
                        result.Options[key] = args[i + 1];
                        i += 2;
                    }
                    else
                    {
                        result.Options[key] = "true";
                        i++;
                    }
                }
                else if (arg.StartsWith("-"))
                {
                    // Short form not supported, treat as error
                    throw new ArgumentException($"Short form arguments not supported: {arg}");
                }
                else
                {
                    // Positional argument
                    if (result.CommandType == null)
                    {
                        result.CommandType = arg;
                    }
                    else if (result.Action == null)
                    {
                        // For multi command, treat all extra args as commands
                        if (result.CommandType.Equals("multi", StringComparison.OrdinalIgnoreCase))
                        {
                            result.ExtraArgs.Add(arg);
                        }
                        else
                        {
                            result.Action = arg;
                        }
                    }
                    else
                    {
                        // For multi command, collect extra args
                        if (result.CommandType.Equals("multi", StringComparison.OrdinalIgnoreCase))
                        {
                            result.ExtraArgs.Add(arg);
                        }
                        else
                        {
                            throw new ArgumentException($"Unexpected argument: {arg}");
                        }
                    }
                    i++;
                }
            }

            return result;
        }

        class ParsedArgs
        {
            public string CommandType { get; set; }
            public string Action { get; set; }
            public List<string> ExtraArgs { get; } = new List<string>();
            public Dictionary<string, string> Options { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public bool GetBool(string key)
            {
                return Options.TryGetValue(key, out var value) &&
                       (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1");
            }

            public int GetInt(string key, int defaultValue)
            {
                if (Options.TryGetValue(key, out var value) && int.TryParse(value, out var intValue))
                {
                    return intValue;
                }
                return defaultValue;
            }

            public string GetString(string key)
            {
                return Options.TryGetValue(key, out var value) ? value : null;
            }
        }

        /// <summary>
        /// Handle multi command - execute multiple commands in one call
        /// </summary>
        static int HandleMultiCommand(ParsedArgs parsed, bool stdin, int timeout, bool noWait, OutputMode outputMode)
        {
            var commandLines = new List<string>();

            // Collect commands from stdin
            if (stdin)
            {
                var input = Console.In.ReadToEnd();
                var lines = input.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                commandLines.AddRange(lines);
            }

            // Collect commands from --cmd options
            if (parsed.Options.TryGetValue("cmd", out var cmdValue))
            {
                // Support & as separator
                var cmds = cmdValue.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
                commandLines.AddRange(cmds);
            }

            // Collect from extra positional arguments (each arg is a command)
            // Note: Due to shell quoting issues, prefer using --cmd with | separator
            commandLines.AddRange(parsed.ExtraArgs);

            // Show help if no commands
            if (commandLines.Count == 0)
            {
                Console.WriteLine(GetMultiCommandHelp());
                return 0;
            }

            // Filter empty lines and comments
            commandLines = commandLines
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l) && !l.StartsWith("#"))
                .ToList();

            if (commandLines.Count == 0)
            {
                OutputFormatter.PrintError("No valid commands provided");
                return 1;
            }

            // Build batch request
            var multiBuilder = new MultiCommandBuilder();
            CommandRequest request;
            try
            {
                request = multiBuilder.BuildFromCommands(commandLines.ToArray(), parsed.Options);
            }
            catch (Exception ex)
            {
                OutputFormatter.PrintError(ex.Message);
                return 1;
            }

            // Use longer timeout for multi commands
            var actualTimeout = timeout == DEFAULT_TIMEOUT ? MULTI_COMMAND_TIMEOUT : timeout;
            var sender = new CommandSender(actualTimeout, clientId: parsed.GetString("client-id"), sessionId: parsed.GetString("session-id"));

            if (noWait)
            {
                var commandId = sender.SendCommandNoWait(request);
                if (outputMode == OutputMode.Pretty)
                {
                    OutputFormatter.PrintInfo($"Batch command sent with ID: {commandId} ({commandLines.Count} commands)");
                }
                else
                {
                    Console.WriteLine(JsonConvert.SerializeObject(new { id = commandId, status = "sent", count = commandLines.Count }));
                }
                return 0;
            }

            var result = sender.SendCommand(request);
            OutputFormatter.PrintResult(result, outputMode);

            return result.success ? 0 : 1;
        }

        static string GetMultiCommandHelp()
        {
            return @"AIBridgeCLI multi - Execute multiple commands efficiently

Usage:
  AIBridgeCLI multi --cmd ""cmd1&cmd2&cmd3"" [options]
  echo ""cmd1\ncmd2\ncmd3"" | AIBridgeCLI multi --stdin [options]

Examples:
  # Using & separator
  AIBridgeCLI multi --cmd ""editor log --message 'Step 1'&editor log --message 'Step 2'""

  # From stdin (one command per line)
  echo ""editor log --message 'Hello'
gameobject create --name Cube --primitiveType Cube"" | AIBridgeCLI multi --stdin

Options:
  --cmd <commands>   Commands separated by &
  --stdin            Read commands from stdin (one per line)
  --timeout <ms>     Timeout in milliseconds (default: 30000)
  --raw              Output raw JSON
  --quiet            Quiet mode
  --no-wait          Don't wait for result
";
        }

        /// <summary>
        /// Handle dotnet build command - CLI-only, does not require Unity
        /// </summary>
        static int HandleDotnetBuild(ParsedArgs parsed, int timeout, OutputMode outputMode)
        {
            var options = new DotnetBuildOptions
            {
                Solution = parsed.Options.TryGetValue("solution", out var sol) ? sol : null,
                Configuration = parsed.Options.TryGetValue("configuration", out var cfg) ? cfg : "Debug",
                Verbosity = parsed.Options.TryGetValue("verbosity", out var verb) ? verb : "minimal",
                TimeoutMs = parsed.Options.TryGetValue("timeout", out var t) && int.TryParse(t, out var tVal) ? tVal : 300000,
                EnableFilter = !parsed.GetBool("no-filter"),
                HideWarnings = !parsed.GetBool("show-warnings")
            };

            // Parse custom exclude paths
            if (parsed.Options.TryGetValue("exclude", out var excludeStr))
            {
                options.ExcludePaths = excludeStr.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            }

            if (outputMode == OutputMode.Pretty)
            {
                var solutionLabel = string.IsNullOrWhiteSpace(options.Solution) ? "auto-detected solution" : options.Solution;
                OutputFormatter.PrintInfo($"Building {solutionLabel} (configuration: {options.Configuration})...");
            }

            var result = DotnetBuildCommand.Execute(options);
            var resolvedSolution = !string.IsNullOrEmpty(result.SolutionPath)
                ? Path.GetFileName(result.SolutionPath)
                : (string.IsNullOrWhiteSpace(options.Solution) ? "auto-detected solution" : options.Solution);

            if (outputMode == OutputMode.Raw || outputMode == OutputMode.Quiet)
            {
                // JSON output for AI consumption
                var errorsList = new List<object>();
                foreach (var e in result.Errors)
                {
                    errorsList.Add(new
                    {
                        file = e.File,
                        line = e.Line,
                        column = e.Column,
                        code = e.Code,
                        message = e.Message
                    });
                }

                var warningsList = new List<object>();
                if (result.Warnings.Count <= 20)
                {
                    foreach (var w in result.Warnings)
                    {
                        warningsList.Add(new
                        {
                            file = w.File,
                            line = w.Line,
                            column = w.Column,
                            code = w.Code,
                            message = w.Message
                        });
                    }
                }

                var jsonResult = new
                {
                    success = result.Success,
                    solution = resolvedSolution,
                    solutionPath = result.SolutionPath,
                    exitCode = result.ExitCode,
                    duration = Math.Round(result.Duration, 2),
                    errorCount = result.Errors.Count,
                    warningCount = result.Warnings.Count,
                    totalErrorCount = result.TotalErrorCount,
                    totalWarningCount = result.TotalWarningCount,
                    filteredErrorCount = result.FilteredErrorCount,
                    filteredWarningCount = result.FilteredWarningCount,
                    errors = errorsList,
                    warnings = warningsList,
                    error = result.Error
                };
                Console.WriteLine(JsonConvert.SerializeObject(jsonResult, Formatting.None));
            }
            else
            {
                // Pretty output for human consumption
                if (result.Success)
                {
                    OutputFormatter.PrintSuccess($"Build succeeded for {resolvedSolution} in {result.Duration:F1}s");
                }
                else if (!string.IsNullOrEmpty(result.Error))
                {
                    OutputFormatter.PrintError(result.Error);
                }
                else
                {
                    OutputFormatter.PrintError($"Build failed with {result.Errors.Count} error(s)");
                }

                if (result.FilteredErrorCount > 0 || result.FilteredWarningCount > 0)
                {
                    OutputFormatter.PrintInfo($"Filtered: {result.FilteredErrorCount} errors, {result.FilteredWarningCount} warnings (third-party/test code)");
                }

                // Show errors
                foreach (var error in result.Errors)
                {
                    Console.WriteLine($"  {error.File}({error.Line},{error.Column}): error {error.Code}: {error.Message}");
                }

                // Show warnings (limited)
                var warningsToShow = Math.Min(result.Warnings.Count, 10);
                for (int i = 0; i < warningsToShow; i++)
                {
                    var warning = result.Warnings[i];
                    Console.WriteLine($"  {warning.File}({warning.Line},{warning.Column}): warning {warning.Code}: {warning.Message}");
                }

                if (result.Warnings.Count > warningsToShow)
                {
                    Console.WriteLine($"  ... and {result.Warnings.Count - warningsToShow} more warnings");
                }
            }

            return result.Success ? 0 : 1;
        }

        static int HandleCommandUtility(ParsedArgs parsed, OutputMode outputMode, int timeout, string clientId, string sessionId)
        {
            var action = parsed.Action;
            if (parsed.GetBool("help") || string.IsNullOrEmpty(action))
            {
                Console.WriteLine(GetCommandUtilityHelp());
                return 0;
            }

            var commandId = parsed.GetString("id");
            if (string.IsNullOrWhiteSpace(commandId))
            {
                OutputFormatter.PrintError("Missing required parameter: --id");
                Console.WriteLine();
                Console.WriteLine(GetCommandUtilityHelp());
                return 1;
            }

            var sender = new CommandSender(timeout, clientId: clientId, sessionId: sessionId);

            switch (action.ToLowerInvariant())
            {
                case "status":
                    {
                        var result = sender.GetStatus(commandId);
                        if (result == null)
                        {
                            OutputFormatter.PrintError($"No command or status found for ID: {commandId}");
                            return 1;
                        }

                        OutputFormatter.PrintResult(result, outputMode);
                        return CommandStatus.IsTerminal(result.status) && !result.success ? 1 : 0;
                    }
                case "wait":
                    {
                        var result = sender.WaitForCommand(commandId);
                        OutputFormatter.PrintResult(result, outputMode);
                        return result.success ? 0 : 1;
                    }
                case "watch":
                case "tail":
                    {
                        return WatchCommand(sender, commandId, timeout, outputMode);
                    }
                case "cancel":
                    {
                        sender.RequestCancellation(commandId, parsed.GetString("reason"));
                        var response = new CommandResult
                        {
                            id = commandId,
                            success = true,
                            status = CommandStatus.Running,
                            data = new
                            {
                                cancellationRequested = true,
                                reason = parsed.GetString("reason")
                            }
                        };
                        OutputFormatter.PrintResult(response, outputMode);
                        return 0;
                    }
                default:
                    OutputFormatter.PrintError($"Unknown command utility action: {action}");
                    Console.WriteLine();
                    Console.WriteLine(GetCommandUtilityHelp());
                    return 1;
            }
        }

        static string GetCommandUtilityHelp()
        {
            return @"AIBridgeCLI command - Query or control an existing command

Usage:
  AIBridgeCLI command status --id <commandId> [options]
  AIBridgeCLI command wait --id <commandId> [--timeout <ms>] [options]
  AIBridgeCLI command watch --id <commandId> [--timeout <ms>] [options]
  AIBridgeCLI command cancel --id <commandId> [--reason <text>] [options]

Options:
  --id <commandId>      Command identifier to inspect or cancel
  --reason <text>       Optional cancellation reason
  --timeout <ms>        Wait timeout for `wait` (default: global timeout)
  --raw                 Output raw JSON
  --quiet               Quiet mode
";
        }

        static int WatchCommand(CommandSender sender, string commandId, int timeout, OutputMode outputMode)
        {
            var startedAtUtc = DateTime.UtcNow;
            var lastSeen = (CommandResult)null;
            var lastSnapshot = string.Empty;

            while ((DateTime.UtcNow - startedAtUtc).TotalMilliseconds < timeout)
            {
                var result = sender.GetStatus(commandId);
                if (result != null)
                {
                    var snapshot = JsonConvert.SerializeObject(new
                    {
                        result.status,
                        result.phase,
                        result.progress,
                        result.lastHeartbeatUtc,
                        result.lastMessage,
                        result.error,
                        result.data
                    });

                    if (!string.Equals(snapshot, lastSnapshot, StringComparison.Ordinal))
                    {
                        OutputFormatter.PrintResult(result, outputMode);
                        lastSnapshot = snapshot;
                    }

                    lastSeen = result;
                    if (CommandStatus.IsTerminal(result.status))
                    {
                        return result.success ? 0 : 1;
                    }
                }

                Thread.Sleep(200);
            }

            var timeoutResult = new CommandResult
            {
                id = commandId,
                success = false,
                status = CommandStatus.Timeout,
                phase = lastSeen?.phase,
                progress = lastSeen?.progress,
                lastHeartbeatUtc = lastSeen?.lastHeartbeatUtc,
                lastMessage = lastSeen?.lastMessage,
                queuedAtUtc = lastSeen?.queuedAtUtc,
                startedAtUtc = lastSeen?.startedAtUtc,
                error = lastSeen == null
                    ? $"Timeout waiting for command {commandId}."
                    : $"Timeout waiting for command {commandId}. Last known status: {lastSeen.status}.",
                data = lastSeen?.data
            };

            OutputFormatter.PrintResult(timeoutResult, outputMode);
            return 1;
        }

        /// <summary>
        /// Handle Unity internal compilation as a normal long-running command.
        /// This keeps --no-wait and command status/wait on the same command ID.
        /// </summary>
        static int HandleUnityCompile(ParsedArgs parsed, OutputMode outputMode, bool noWait, string clientId, string sessionId)
        {
            var compileTimeout = parsed.Options.TryGetValue("timeout", out var t) && int.TryParse(t, out var tVal) ? tVal : 120000;
            var sender = new CommandSender(compileTimeout, clientId: clientId, sessionId: sessionId);
            var request = new CommandRequest
            {
                id = PathHelper.GenerateCommandId(),
                type = "compile",
                cancellable = false,
                @params = new Dictionary<string, object>
                {
                    { "action", "unity" },
                    { "includeDetails", true }
                }
            };

            if (noWait)
            {
                var commandId = sender.SendCommandNoWait(request);
                if (outputMode == OutputMode.Pretty)
                {
                    OutputFormatter.PrintInfo($"Unity compile command sent with ID: {commandId}");
                }
                else
                {
                    Console.WriteLine(JsonConvert.SerializeObject(new
                    {
                        id = commandId,
                        status = "sent",
                        type = "compile",
                        action = "unity"
                    }));
                }

                return 0;
            }

            if (outputMode == OutputMode.Pretty)
            {
                OutputFormatter.PrintInfo("Starting Unity compilation...");
            }

            var result = sender.SendCommand(request);
            return PrintUnityCompileCommandResult(result, outputMode);
        }

        static int PrintUnityCompileCommandResult(CommandResult result, OutputMode outputMode)
        {
            var payload = result.data as Newtonsoft.Json.Linq.JObject;
            if (payload == null)
            {
                OutputUnityCompileResult(
                    outputMode,
                    result.success,
                    result.success ? "success" : "failed",
                    0,
                    0,
                    0,
                    new List<object>(),
                    new List<object>(),
                    result.error);
                return result.success ? 0 : 1;
            }

            var status = (string)payload["status"] ?? (result.success ? "success" : "failed");
            var duration = (double?)payload["duration"] ?? 0d;
            var errorCount = (int?)payload["errorCount"] ?? 0;
            var warningCount = (int?)payload["warningCount"] ?? 0;
            var errors = ConvertJsonArray(payload["errors"] as Newtonsoft.Json.Linq.JArray);
            var warnings = ConvertJsonArray(payload["warnings"] as Newtonsoft.Json.Linq.JArray);

            OutputUnityCompileResult(outputMode, result.success, status, duration, errorCount, warningCount, errors, warnings, result.error);
            return result.success ? 0 : 1;
        }

        static List<object> ConvertJsonArray(Newtonsoft.Json.Linq.JArray array)
        {
            var items = new List<object>();
            if (array == null)
            {
                return items;
            }

            foreach (var item in array)
            {
                items.Add(item);
            }

            return items;
        }

        /// <summary>
        /// Output Unity compile result in the appropriate format
        /// </summary>
        static void OutputUnityCompileResult(OutputMode outputMode, bool success, string status,
            double duration, int errorCount, int warningCount,
            List<object> errors, List<object> warnings, string error)
        {
            if (outputMode == OutputMode.Raw || outputMode == OutputMode.Quiet)
            {
                var jsonResult = new
                {
                    success = success,
                    status = status,
                    duration = Math.Round(duration, 2),
                    errorCount = errorCount,
                    warningCount = warningCount,
                    errors = errors,
                    warnings = warnings,
                    error = error
                };
                Console.WriteLine(JsonConvert.SerializeObject(jsonResult, Formatting.None));
            }
            else
            {
                if (success)
                {
                    OutputFormatter.PrintSuccess($"Unity compilation succeeded in {duration:F1}s");
                }
                else if (!string.IsNullOrEmpty(error))
                {
                    OutputFormatter.PrintError(error);
                }
                else
                {
                    OutputFormatter.PrintError($"Unity compilation failed with {errorCount} error(s)");
                }

                // Show errors
                foreach (var err in errors)
                {
                    var errObj = err as dynamic;
                    Console.WriteLine($"  {errObj.file}({errObj.line},{errObj.column}): error {errObj.code}: {errObj.message}");
                }

                // Show warnings (limited)
                var warningsToShow = Math.Min(warnings.Count, 10);
                for (int i = 0; i < warningsToShow; i++)
                {
                    var warn = warnings[i] as dynamic;
                    Console.WriteLine($"  {warn.file}({warn.line},{warn.column}): warning {warn.code}: {warn.message}");
                }

                if (warnings.Count > warningsToShow)
                {
                    Console.WriteLine($"  ... and {warnings.Count - warningsToShow} more warnings");
                }
            }
        }
    }
}
