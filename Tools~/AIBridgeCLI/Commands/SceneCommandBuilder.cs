using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Scene command builder: load, save, get_hierarchy, get_active, wait_loaded, new
    /// </summary>
    public class SceneCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "scene";
        public override string Description => "Scene operations (load, save, hierarchy, new)";

        public override string[] Actions => new[]
        {
            "load", "save", "get_hierarchy", "get_active", "wait_loaded", "new"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["load"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Path to the scene file", true),
                new ParameterInfo("mode", "Load mode: single or additive", false, "single")
            },
            ["save"] = new List<ParameterInfo>
            {
                new ParameterInfo("saveAs", "Path to save as (optional, saves current if not specified)", false)
            },
            ["get_hierarchy"] = new List<ParameterInfo>
            {
                new ParameterInfo("depth", "Max depth to traverse", false, "3"),
                new ParameterInfo("includeInactive", "Include inactive GameObjects", false, "true")
            },
            ["get_active"] = new List<ParameterInfo>(),
            ["wait_loaded"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Path to the scene file to wait for", true),
                new ParameterInfo("loaded", "Wait until the scene loaded state matches this boolean", false, "true"),
                new ParameterInfo("active", "Also require the scene to be active", false, "false"),
                new ParameterInfo("timeoutMs", "Internal wait timeout in milliseconds", false, "60000"),
                new ParameterInfo("pollMs", "Minimum polling interval in milliseconds", false, "100")
            },
            ["new"] = new List<ParameterInfo>
            {
                new ParameterInfo("setup", "Scene setup: default or empty", false, "default")
            }
        };
    }
}
