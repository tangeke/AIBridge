using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace AIBridge.Shared
{
    public sealed class SharedDotnetBuildOptions
    {
        public string Solution { get; set; }
        public string Configuration { get; set; } = "Debug";
        public string Verbosity { get; set; } = "minimal";
        public int TimeoutMs { get; set; } = 300000;
        public bool EnableFilter { get; set; } = true;
        public string[] ExcludePaths { get; set; }
        public string[] ExcludeCodes { get; set; }
        public bool HideWarnings { get; set; } = true;
        public string[] SearchDirectories { get; set; } = Array.Empty<string>();
        public string FilterConfigPath { get; set; }
    }

    public sealed class SharedBuildMessage
    {
        public string File { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public string Project { get; set; }
        public string RawLine { get; set; }
    }

    public sealed class SharedDotnetBuildResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public int ExitCode { get; set; }
        public double Duration { get; set; }
        public string SolutionPath { get; set; }
        public string ProjectRoot { get; set; }
        public List<SharedBuildMessage> Errors { get; set; } = new List<SharedBuildMessage>();
        public List<SharedBuildMessage> Warnings { get; set; } = new List<SharedBuildMessage>();
        public int TotalErrorCount { get; set; }
        public int TotalWarningCount { get; set; }
        public int FilteredErrorCount { get; set; }
        public int FilteredWarningCount { get; set; }
        public string RawOutput { get; set; }
    }

    internal sealed class SharedFilterConfig
    {
        public List<string> ExcludePaths { get; set; } = new List<string>();
        public List<string> ExcludeCodes { get; set; } = new List<string>();
        public bool HideWarnings { get; set; } = true;
    }

    public static class SharedDotnetBuildRunner
    {
        private static readonly Regex MsBuildErrorRegex = new Regex(
            @"^\s*(?<file>.+?)\((?<line>\d+),(?<column>\d+)\):\s*(?<type>error|warning)\s+(?<code>\w+):\s*(?<message>.+?)(?:\s*\[(?<project>.+?)\])?$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static SharedDotnetBuildResult Execute(SharedDotnetBuildOptions options)
        {
            var result = new SharedDotnetBuildResult();

            try
            {
                var resolution = ResolveSolution(options);
                if (!resolution.Success)
                {
                    result.Success = false;
                    result.Error = resolution.Error;
                    return result;
                }

                result.SolutionPath = resolution.SolutionPath;
                result.ProjectRoot = resolution.ProjectRoot;

                var outputBuilder = new StringBuilder();
                var allErrors = new List<SharedBuildMessage>();
                var allWarnings = new List<SharedBuildMessage>();
                var stopwatch = Stopwatch.StartNew();

                var startInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = $"build \"{resolution.SolutionPath}\" --configuration {options.Configuration} --verbosity {options.Verbosity} --no-incremental",
                    WorkingDirectory = resolution.ProjectRoot,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var process = new Process { StartInfo = startInfo })
                {
                    process.OutputDataReceived += (_, e) => CollectBuildLine(e.Data, outputBuilder, allErrors, allWarnings, resolution.ProjectRoot);
                    process.ErrorDataReceived += (_, e) => CollectBuildLine(e.Data, outputBuilder, allErrors, allWarnings, resolution.ProjectRoot);

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    if (!process.WaitForExit(options.TimeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        result.Success = false;
                        result.Error = $"Build timed out after {options.TimeoutMs}ms";
                        return result;
                    }

                    stopwatch.Stop();
                    result.ExitCode = process.ExitCode;
                    result.Duration = stopwatch.Elapsed.TotalSeconds;
                    result.RawOutput = outputBuilder.ToString();
                }

                ApplyFiltering(options, result, allErrors, allWarnings);
                result.TotalErrorCount = allErrors.Count;
                result.TotalWarningCount = allWarnings.Count;
                result.Success = result.Errors.Count == 0;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = $"Failed to run dotnet build: {ex.Message}";
            }

            return result;
        }

        private static void CollectBuildLine(string line, StringBuilder outputBuilder, List<SharedBuildMessage> errors, List<SharedBuildMessage> warnings, string projectRoot)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            outputBuilder.AppendLine(line);
            var match = MsBuildErrorRegex.Match(line);
            if (!match.Success)
            {
                return;
            }

            var filePath = match.Groups["file"].Value;
            if (projectRoot != null && filePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                filePath = filePath.Substring(projectRoot.Length).TrimStart('\\', '/');
            }

            var message = new SharedBuildMessage
            {
                File = filePath,
                Line = int.Parse(match.Groups["line"].Value),
                Column = int.Parse(match.Groups["column"].Value),
                Code = match.Groups["code"].Value,
                Message = match.Groups["message"].Value.Trim(),
                Project = match.Groups["project"].Success ? match.Groups["project"].Value : null,
                RawLine = line
            };

            if (match.Groups["type"].Value.Equals("error", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(message);
            }
            else
            {
                warnings.Add(message);
            }
        }

        private static void ApplyFiltering(SharedDotnetBuildOptions options, SharedDotnetBuildResult result, List<SharedBuildMessage> allErrors, List<SharedBuildMessage> allWarnings)
        {
            if (!options.EnableFilter)
            {
                result.Errors = allErrors;
                result.Warnings = options.HideWarnings ? new List<SharedBuildMessage>() : allWarnings;
                result.FilteredErrorCount = 0;
                result.FilteredWarningCount = options.HideWarnings ? allWarnings.Count : 0;
                return;
            }

            var config = LoadFilterConfig(options.FilterConfigPath);
            var excludePaths = options.ExcludePaths ?? config.ExcludePaths.ToArray();
            var excludeCodes = options.ExcludeCodes ?? config.ExcludeCodes.ToArray();
            var hideWarnings = options.HideWarnings && config.HideWarnings;

            result.Errors = FilterMessages(allErrors, excludePaths, excludeCodes);
            result.Warnings = hideWarnings ? new List<SharedBuildMessage>() : FilterMessages(allWarnings, excludePaths, excludeCodes);
            result.FilteredErrorCount = allErrors.Count - result.Errors.Count;
            result.FilteredWarningCount = hideWarnings ? allWarnings.Count : allWarnings.Count - result.Warnings.Count;
        }

        private static SharedFilterConfig LoadFilterConfig(string filterConfigPath)
        {
            if (!string.IsNullOrWhiteSpace(filterConfigPath) && File.Exists(filterConfigPath))
            {
                try
                {
                    return JsonConvert.DeserializeObject<SharedFilterConfig>(File.ReadAllText(filterConfigPath, Encoding.UTF8)) ?? GetDefaultFilterConfig();
                }
                catch
                {
                    return GetDefaultFilterConfig();
                }
            }

            return GetDefaultFilterConfig();
        }

        private static SharedFilterConfig GetDefaultFilterConfig()
        {
            return new SharedFilterConfig
            {
                ExcludePaths = new List<string> { "ThirdParty", "Plugins", "Tests", "Editor/Test" },
                ExcludeCodes = new List<string>(),
                HideWarnings = true
            };
        }

        private static List<SharedBuildMessage> FilterMessages(List<SharedBuildMessage> messages, string[] excludePaths, string[] excludeCodes)
        {
            var filtered = new List<SharedBuildMessage>();
            foreach (var message in messages)
            {
                if (MatchesExclude(message, excludePaths, excludeCodes))
                {
                    continue;
                }

                filtered.Add(message);
            }

            return filtered;
        }

        private static bool MatchesExclude(SharedBuildMessage message, string[] excludePaths, string[] excludeCodes)
        {
            foreach (var excludePath in excludePaths ?? Array.Empty<string>())
            {
                if ((message.File != null && message.File.IndexOf(excludePath, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (message.Project != null && message.Project.IndexOf(excludePath, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (message.RawLine != null && message.RawLine.IndexOf(excludePath, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
            }

            foreach (var excludeCode in excludeCodes ?? Array.Empty<string>())
            {
                if (message.Code != null && message.Code.Equals(excludeCode, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static (bool Success, string ProjectRoot, string SolutionPath, string Error) ResolveSolution(SharedDotnetBuildOptions options)
        {
            var requestedSolution = string.IsNullOrWhiteSpace(options.Solution) ? null : options.Solution.Trim();
            foreach (var directory in options.SearchDirectories ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(requestedSolution))
                {
                    var explicitPath = Path.GetFullPath(Path.Combine(directory, requestedSolution));
                    if (File.Exists(explicitPath))
                    {
                        return (true, directory, explicitPath, null);
                    }

                    continue;
                }

                var solutionFiles = Directory.GetFiles(directory, "*.sln", SearchOption.TopDirectoryOnly);
                if (solutionFiles.Length == 1)
                {
                    return (true, directory, solutionFiles[0], null);
                }

                foreach (var candidate in solutionFiles)
                {
                    if (Path.GetFileName(candidate).Equals("Assembly-CSharp.sln", StringComparison.OrdinalIgnoreCase))
                    {
                        return (true, directory, candidate, null);
                    }
                }

                if (solutionFiles.Length > 1)
                {
                    return (false, null, null, $"Multiple solution files found in {directory}: {string.Join(", ", Array.ConvertAll(solutionFiles, Path.GetFileName))}. Use --solution <path> to choose one.");
                }
            }

            return string.IsNullOrEmpty(requestedSolution)
                ? (false, null, null, "Could not auto-detect a solution file. Use --solution <path> to specify one.")
                : (false, null, null, $"Could not find solution file: {requestedSolution}");
        }
    }
}
