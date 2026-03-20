using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Prefab command builder: instantiate, save, unpack, get_info, get_hierarchy, apply, get_overrides, revert
    /// </summary>
    public class PrefabCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "prefab";
        public override string Description => "Prefab operations (instantiate, inspect, save, unpack, apply)";

        public override string[] Actions => new[]
        {
            "instantiate", "save", "unpack", "get_info", "get_hierarchy", "open_stage", "close_stage", "get_stage_state", "wait_stage_opened", "apply", "get_overrides", "revert"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["instantiate"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Path to the prefab asset", true),
                new ParameterInfo("posX", "X position", false, "0"),
                new ParameterInfo("posY", "Y position", false, "0"),
                new ParameterInfo("posZ", "Z position", false, "0")
            },
            ["save"] = new List<ParameterInfo>
            {
                new ParameterInfo("gameObjectPath", "Path to the GameObject (uses selection if not specified)", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("savePath", "Path to save the prefab", true)
            },
            ["unpack"] = new List<ParameterInfo>
            {
                new ParameterInfo("gameObjectPath", "Path to the prefab instance (uses selection if not specified)", false),
                new ParameterInfo("instanceId", "Instance ID of the prefab instance", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the prefab instance", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("completely", "Unpack completely (recursive)", false, "false")
            },
            ["get_info"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Path to the prefab asset", false),
                new ParameterInfo("gameObjectPath", "Path to the prefab instance", false),
                new ParameterInfo("instanceId", "Instance ID of the prefab instance", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the prefab instance", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["get_hierarchy"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Path to the prefab asset", true),
                new ParameterInfo("depth", "Max depth to traverse", false, "5"),
                new ParameterInfo("includeInactive", "Include inactive GameObjects", false, "true"),
                new ParameterInfo("includeComponents", "Include component type names", false, "true")
            },
            ["open_stage"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Path to the prefab asset to open in Prefab Stage", false),
                new ParameterInfo("assetPath", "Alias of prefabPath; can use selected prefab asset or instance as fallback", false)
            },
            ["close_stage"] = new List<ParameterInfo>(),
            ["get_stage_state"] = new List<ParameterInfo>(),
            ["wait_stage_opened"] = new List<ParameterInfo>
            {
                new ParameterInfo("prefabPath", "Optional prefab path to wait for in Prefab Stage", false),
                new ParameterInfo("assetPath", "Alias of prefabPath", false),
                new ParameterInfo("opened", "Wait until Prefab Stage open state matches this boolean", false, "true"),
                new ParameterInfo("timeoutMs", "Internal wait timeout in milliseconds", false, "60000"),
                new ParameterInfo("pollMs", "Minimum polling interval in milliseconds", false, "100")
            },
            ["apply"] = new List<ParameterInfo>
            {
                new ParameterInfo("gameObjectPath", "Path to the prefab instance (uses selection if not specified)", false),
                new ParameterInfo("instanceId", "Instance ID of the prefab instance", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the prefab instance", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["get_overrides"] = new List<ParameterInfo>
            {
                new ParameterInfo("gameObjectPath", "Path to the prefab instance (uses selection if not specified)", false),
                new ParameterInfo("instanceId", "Instance ID of the prefab instance", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the prefab instance", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["revert"] = new List<ParameterInfo>
            {
                new ParameterInfo("gameObjectPath", "Path to the prefab instance (uses selection if not specified)", false),
                new ParameterInfo("instanceId", "Instance ID of the prefab instance", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the prefab instance", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            }
        };
    }
}
