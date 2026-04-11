using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Registry for all available commands
    /// </summary>
    public static class CommandRegistry
    {
        private static readonly Dictionary<string, ICommandBuilder> _commands = new Dictionary<string, ICommandBuilder>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        /// <summary>
        /// Initialize the registry with all known commands
        /// </summary>
        public static void Initialize()
        {
            if (_initialized) return;

            _commands.Clear();

            var builders = typeof(CommandRegistry).Assembly
                .GetTypes()
                .Where(type => typeof(ICommandBuilder).IsAssignableFrom(type)
                               && !type.IsInterface
                               && !type.IsAbstract
                               && type.GetConstructor(Type.EmptyTypes) != null)
                .Select(type =>
                {
                    try
                    {
                        return (ICommandBuilder)Activator.CreateInstance(type);
                    }
                    catch
                    {
                        return null;
                    }
                })
                .Where(builder => builder != null)
                .OrderBy(builder => builder.Type, StringComparer.OrdinalIgnoreCase);

            foreach (var builder in builders)
            {
                Register(builder);
            }

            _initialized = true;
        }

        /// <summary>
        /// Register a command builder
        /// </summary>
        public static void Register(ICommandBuilder builder)
        {
            _commands[builder.Type] = builder;
        }

        /// <summary>
        /// Try to get a command builder by type
        /// </summary>
        public static bool TryGet(string type, out ICommandBuilder builder)
        {
            if (!_initialized) Initialize();
            return _commands.TryGetValue(type, out builder);
        }

        /// <summary>
        /// Get all registered command types
        /// </summary>
        public static IEnumerable<string> GetTypes()
        {
            if (!_initialized) Initialize();
            return _commands.Keys;
        }

        /// <summary>
        /// Get all registered command builders
        /// </summary>
        public static IEnumerable<ICommandBuilder> GetAll()
        {
            if (!_initialized) Initialize();
            return _commands.Values;
        }

        /// <summary>
        /// Generate global help text
        /// </summary>
        public static string GetGlobalHelp()
        {
            if (!_initialized) Initialize();

            var sb = new StringBuilder();
            sb.AppendLine("AIBridgeCLI - Command line interface for AI Bridge");
            sb.AppendLine();
            sb.AppendLine("Usage: AIBridgeCLI <command> <action> [options]");
            sb.AppendLine();
            sb.AppendLine("Commands:");

            var maxLen = _commands.Keys.Max(k => k.Length);
            maxLen = Math.Max(maxLen, "focus".Length);
            maxLen = Math.Max(maxLen, "command".Length);

            // Add focus command (CLI-only)
            sb.AppendLine($"  {"focus".PadRight(maxLen + 2)} Bring Unity Editor window to foreground (CLI-only, no Unity needed)");
            sb.AppendLine($"  {"command".PadRight(maxLen + 2)} Query status, wait, or cancel an existing command (CLI-only)");

            foreach (var cmd in _commands.Values.OrderBy(c => c.Type))
            {
                sb.AppendLine($"  {cmd.Type.PadRight(maxLen + 2)} {cmd.Description}");
            }

            sb.AppendLine();
            sb.AppendLine("Global Options:");
            sb.AppendLine("  --timeout <ms>     Timeout in milliseconds (default: 30000)");
            sb.AppendLine("  --no-wait          Don't wait for result, return command ID immediately");
            sb.AppendLine("  --raw              Output raw JSON (single line)");
            sb.AppendLine("  --quiet            Quiet mode, minimal output");
            sb.AppendLine("  --json <json>      Pass complex parameters as JSON string");
            sb.AppendLine("  --stdin            Read parameters from stdin (JSON format)");
            sb.AppendLine("  --client-id <id>   Override client identifier for multi-client metadata");
            sb.AppendLine("  --session-id <id>  Override session identifier");
            sb.AppendLine("  --help             Show help");
            sb.AppendLine();
            sb.AppendLine("Examples:");
            sb.AppendLine("  AIBridgeCLI editor log --message \"Hello World\"");
            sb.AppendLine("  AIBridgeCLI gameobject create --name \"MyCube\" --primitiveType Cube");
            sb.AppendLine("  AIBridgeCLI transform set_position --path \"Player\" --x 1 --y 2 --z 3");
            sb.AppendLine("  AIBridgeCLI editor ping --raw");
            sb.AppendLine("  AIBridgeCLI help prefab");
            sb.AppendLine("  AIBridgeCLI command status --id cmd_xxx");
            sb.AppendLine("  AIBridgeCLI --help");
            sb.AppendLine("  AIBridgeCLI editor --help");
            sb.AppendLine("  AIBridgeCLI editor log --help");

            return sb.ToString();
        }
    }
}
