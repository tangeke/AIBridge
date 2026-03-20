using System;
using System.Collections.Generic;

namespace AIBridge.Editor
{
    [Serializable]
    public class CommandControlRequest
    {
        public string action;
        public string commandId;
        public string clientId;
        public string sessionId;
        public string createdAtUtc;
        public string reason;
        public Dictionary<string, object> metadata;
    }
}
