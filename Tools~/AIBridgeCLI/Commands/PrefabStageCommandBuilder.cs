using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Prefab Stage command builder: open, close, get_state, wait_opened
    /// </summary>
    public class PrefabStageCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "prefab_stage";
        public override string Description => "Prefab Stage operations (open, close, inspect stage state)";

        public override string[] Actions => new[]
        {
            "open", "close", "get_state", "wait_opened"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["open"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Path to the prefab asset to open", false),
                new ParameterInfo("assetPath", "Alias of prefabPath; also accepts selected prefab asset fallback", false)
            },
            ["close"] = new List<ParameterInfo>(),
            ["get_state"] = new List<ParameterInfo>(),
            ["wait_opened"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Optional prefab path to wait for", false),
                new ParameterInfo("assetPath", "Alias of prefabPath", false),
                new ParameterInfo("opened", "Wait until Prefab Stage open state matches this boolean", false, "true"),
                new ParameterInfo("timeoutMs", "Internal wait timeout in milliseconds", false, "60000"),
                new ParameterInfo("pollMs", "Minimum polling interval in milliseconds", false, "100")
            }
        };
    }
}
