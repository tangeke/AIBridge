using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Scene command builder: load, save, get_hierarchy, get_active, wait_loaded, new
    /// </summary>
    public class SceneCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "scene";
        public override string Description => "Scene operations (load/save, hierarchy, active/loaded scenes, lifecycle)";

        public override string[] Actions => new[]
        {
            "load", "save", "save_all", "get_hierarchy", "get_active", "get_loaded", "set_active", "unload", "wait_loaded", "new", "validate", "find_missing_scripts", "find_missing_references", "checkpoint_create", "checkpoint_list", "checkpoint_diff", "checkpoint_restore"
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
            ["save_all"] = new List<ParameterInfo>
            {
                new ParameterInfo("dryRun", "Return the planned action without mutating", false, "false")
            },
            ["get_hierarchy"] = new List<ParameterInfo>
            {
                new ParameterInfo("depth", "Max depth to traverse", false, "3"),
                new ParameterInfo("includeInactive", "Include inactive GameObjects", false, "true")
            },
            ["get_active"] = new List<ParameterInfo>(),
            ["get_loaded"] = new List<ParameterInfo>(),
            ["set_active"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Loaded scene path", false),
                new ParameterInfo("sceneName", "Loaded scene name", false)
            },
            ["unload"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Loaded scene path", false),
                new ParameterInfo("sceneName", "Loaded scene name", false),
                new ParameterInfo("dryRun", "Return the planned action without mutating", false, "false")
            },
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
            },
            ["validate"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Optional saved scene path; defaults to active scene", false),
                new ParameterInfo("profile", "Validation profile: basic, ui, full", false, "basic"),
                new ParameterInfo("includeInactive", "Include inactive objects", false, "true"),
                new ParameterInfo("maxIssues", "Maximum number of issues to return", false, "100")
            },
            ["find_missing_scripts"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Optional saved scene path; defaults to active scene", false),
                new ParameterInfo("includeInactive", "Include inactive objects", false, "true"),
                new ParameterInfo("maxIssues", "Maximum number of issues to return", false, "100")
            },
            ["find_missing_references"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Optional saved scene path; defaults to active scene", false),
                new ParameterInfo("includeInactive", "Include inactive objects", false, "true"),
                new ParameterInfo("maxIssues", "Maximum number of issues to return", false, "100")
            },
            ["checkpoint_create"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Saved scene path; defaults to active scene path", false),
                new ParameterInfo("name", "Optional checkpoint name", false),
                new ParameterInfo("message", "Optional checkpoint message", false)
            },
            ["checkpoint_list"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Saved scene path; defaults to active scene path", false)
            },
            ["checkpoint_diff"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Saved scene path; defaults to active scene path", false),
                new ParameterInfo("checkpointId", "Checkpoint ID to compare against current scene asset", false),
                new ParameterInfo("leftCheckpointId", "Left checkpoint ID for checkpoint-to-checkpoint diff", false),
                new ParameterInfo("rightCheckpointId", "Right checkpoint ID for checkpoint-to-checkpoint diff", false),
                new ParameterInfo("againstCurrent", "Compare against current asset contents", false, "true")
            },
            ["checkpoint_restore"] = new List<ParameterInfo>
            {
                new ParameterInfo("scenePath", "Saved scene path; defaults to active scene path", false),
                new ParameterInfo("checkpointId", "Checkpoint ID to restore", true),
                new ParameterInfo("dryRun", "Return the planned restore without mutating", false, "false")
            }
        };
    }
}
