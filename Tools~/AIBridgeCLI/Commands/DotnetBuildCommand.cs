using System;
using System.Collections.Generic;
using System.IO;
using AIBridge.Shared;
using Newtonsoft.Json;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Dotnet build command - CLI-only command that executes dotnet build directly.
    /// Does not require Unity Editor to be running.
    /// Supports intelligent error filtering to show only relevant errors.
    /// Filter configuration is loaded from compile-filter.json (hot-reload on each execution).
    /// </summary>
    public static class DotnetBuildCommand
    {
        private const string CONFIG_FILE_NAME = "compile-filter.json";

        /// <summary>
        /// Execute dotnet build and return filtered results
        /// </summary>
        public static DotnetBuildResult Execute(DotnetBuildOptions options)
        {
            var shared = SharedDotnetBuildRunner.Execute(new SharedDotnetBuildOptions
            {
                Solution = options.Solution,
                Configuration = options.Configuration,
                Verbosity = options.Verbosity,
                TimeoutMs = options.TimeoutMs,
                EnableFilter = options.EnableFilter,
                ExcludePaths = options.ExcludePaths,
                ExcludeCodes = options.ExcludeCodes,
                HideWarnings = options.HideWarnings,
                FilterConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, CONFIG_FILE_NAME),
                SearchDirectories = GetSearchDirectories()
            });

            return new DotnetBuildResult
            {
                Success = shared.Success,
                Error = shared.Error,
                ExitCode = shared.ExitCode,
                Duration = shared.Duration,
                SolutionPath = shared.SolutionPath,
                ProjectRoot = shared.ProjectRoot,
                Errors = ConvertMessages(shared.Errors),
                Warnings = ConvertMessages(shared.Warnings),
                TotalErrorCount = shared.TotalErrorCount,
                TotalWarningCount = shared.TotalWarningCount,
                FilteredErrorCount = shared.FilteredErrorCount,
                FilteredWarningCount = shared.FilteredWarningCount,
                RawOutput = shared.RawOutput
            };
        }

        private static string[] GetSearchDirectories()
        {
            var directories = new List<string>();
            var currentDir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 10 && currentDir != null; i++)
            {
                directories.Add(currentDir.FullName);
                currentDir = currentDir.Parent;
            }

            return directories.ToArray();
        }

        private static List<BuildError> ConvertMessages(List<SharedBuildMessage> messages)
        {
            var results = new List<BuildError>();
            foreach (var message in messages)
            {
                results.Add(new BuildError
                {
                    File = message.File,
                    Line = message.Line,
                    Column = message.Column,
                    Code = message.Code,
                    Message = message.Message,
                    Project = message.Project,
                    RawLine = message.RawLine
                });
            }

            return results;
        }
    }

    /// <summary>
    /// Options for dotnet build command
    /// </summary>
    public class DotnetBuildOptions
    {
        public string Solution { get; set; }
        public string Configuration { get; set; } = "Debug";
        public string Verbosity { get; set; } = "minimal";
        public int TimeoutMs { get; set; } = 300000; // 5 minutes default
        public bool EnableFilter { get; set; } = true;
        public string[] ExcludePaths { get; set; }
        public string[] ExcludeCodes { get; set; }
        public bool HideWarnings { get; set; } = true;
    }

    /// <summary>
    /// Result of dotnet build command
    /// </summary>
    public class DotnetBuildResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public int ExitCode { get; set; }
        public double Duration { get; set; }
        public string SolutionPath { get; set; }
        public string ProjectRoot { get; set; }

        // Filtered results (what AI sees)
        public List<BuildError> Errors { get; set; } = new List<BuildError>();
        public List<BuildError> Warnings { get; set; } = new List<BuildError>();

        // Statistics
        public int TotalErrorCount { get; set; }
        public int TotalWarningCount { get; set; }
        public int FilteredErrorCount { get; set; }
        public int FilteredWarningCount { get; set; }

        // Raw output (for debugging)
        public string RawOutput { get; set; }
    }

    /// <summary>
    /// Build error/warning information
    /// </summary>
    public class BuildError
    {
        public string File { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public string Project { get; set; }
        public string RawLine { get; set; }
    }

}
