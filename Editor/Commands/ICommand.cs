using System;

namespace AIBridge.Editor
{
    /// <summary>
    /// Command handler interface.
    /// Implement this interface to add custom commands to AI Bridge.
    /// Commands are auto-discovered via reflection.
    /// </summary>
    public interface ICommand
    {
        /// <summary>
        /// Command type identifier (e.g., "execute_code", "menu_item").
        /// This must match the "type" field in the command request JSON.
        /// </summary>
        string Type { get; }

        /// <summary>
        /// Whether to call AssetDatabase.Refresh() after command execution.
        /// Set to true for commands that modify assets (prefabs, scenes, etc.).
        /// </summary>
        bool RequiresRefresh { get; }

        /// <summary>
        /// Execute the command and return result.
        /// This method is called on the main thread.
        /// </summary>
        /// <param name="request">The command request containing parameters</param>
        /// <returns>Command execution result</returns>
        CommandResult Execute(CommandRequest request);
    }

    /// <summary>
    /// Optional interface for commands whose AssetDatabase refresh requirement
    /// depends on the specific action being executed.
    /// </summary>
    public interface IRefreshAwareCommand
    {
        bool ShouldRefresh(CommandRequest request);
    }

    [Serializable]
    public sealed class CommandParameterMetadata
    {
        public string name;
        public string description;
        public bool required;
        public string defaultValue;
    }

    [Serializable]
    public sealed class CommandActionMetadata
    {
        public string name;
        public string description;
        public bool isAsync;
        public bool destructive;
        public CommandParameterMetadata[] parameters;
    }

    [Serializable]
    public sealed class CommandMetadata
    {
        public string category;
        public bool supportsAsync;
        public bool destructive;
        public CommandActionMetadata[] actions;
    }

    public interface ICommandMetadataProvider
    {
        CommandMetadata GetMetadata();
    }
}
