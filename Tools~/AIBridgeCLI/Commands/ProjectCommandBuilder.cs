using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Project command builder: query project metadata and settings.
    /// </summary>
    public class ProjectCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "project";
        public override string Description => "Project metadata and settings queries";

        public override string[] Actions => new[]
        {
            "get_project_info", "get_layers", "get_tags", "get_sorting_layers", "get_build_settings", "get_packages", "get_player_settings", "get_quality_settings", "get_physics_settings", "get_audio_settings"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["get_project_info"] = new List<ParameterInfo>(),
            ["get_layers"] = new List<ParameterInfo>(),
            ["get_tags"] = new List<ParameterInfo>(),
            ["get_sorting_layers"] = new List<ParameterInfo>(),
            ["get_build_settings"] = new List<ParameterInfo>(),
            ["get_packages"] = new List<ParameterInfo>(),
            ["get_player_settings"] = new List<ParameterInfo>(),
            ["get_quality_settings"] = new List<ParameterInfo>(),
            ["get_physics_settings"] = new List<ParameterInfo>(),
            ["get_audio_settings"] = new List<ParameterInfo>()
        };
    }
}
