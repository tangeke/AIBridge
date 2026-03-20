using System;

namespace AIBridge.Editor
{
    public sealed class CommandExecutionContext
    {
        public CommandRequest Request { get; set; }
        public Func<bool> IsCancellationRequested { get; set; }
        public Func<string> GetCancellationReason { get; set; }
    }

    public static class CommandExecution
    {
        [ThreadStatic]
        private static CommandExecutionContext _current;

        public static CommandExecutionContext Current => _current;

        public static bool CancellationRequested => _current?.IsCancellationRequested?.Invoke() == true;

        public static string CancellationReason => _current?.GetCancellationReason?.Invoke();

        public static void SetCurrent(CommandExecutionContext context)
        {
            _current = context;
        }

        public static void Clear()
        {
            _current = null;
        }
    }
}
