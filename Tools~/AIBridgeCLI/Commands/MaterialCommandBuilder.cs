using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Material command builder: query and edit materials/shaders.
    /// </summary>
    public class MaterialCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "material";
        public override string Description => "Material and shader authoring operations";

        public override string[] Actions => new[]
        {
            "get_materials", "assign_material", "set_shader", "get_properties", "set_property"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["get_materials"] = SharedTargetParams(),
            ["assign_material"] = WithSharedTargetParams(
                new ParameterInfo("materialAssetPath", "Material asset path to assign", false),
                new ParameterInfo("materialGuid", "Material asset GUID to assign", false),
                new ParameterInfo("materialIndex", "Renderer material slot index", false, "0"),
                new ParameterInfo("targetScope", "Renderer material scope: shared or instance", false, "shared")),
            ["set_shader"] = WithSharedTargetParams(
                new ParameterInfo("materialAssetPath", "Material asset path target", false),
                new ParameterInfo("materialGuid", "Material asset GUID target", false),
                new ParameterInfo("materialIndex", "Renderer material slot index", false, "0"),
                new ParameterInfo("targetScope", "Renderer material scope: shared or instance", false, "shared"),
                new ParameterInfo("shaderName", "Shader name", false),
                new ParameterInfo("shaderAssetPath", "Shader asset path", false),
                new ParameterInfo("shaderGuid", "Shader asset GUID", false)),
            ["get_properties"] = WithSharedTargetParams(
                new ParameterInfo("materialAssetPath", "Material asset path target", false),
                new ParameterInfo("materialGuid", "Material asset GUID target", false),
                new ParameterInfo("materialIndex", "Renderer material slot index", false, "0"),
                new ParameterInfo("targetScope", "Renderer material scope: shared or instance", false, "shared"),
                new ParameterInfo("propertyName", "Optional single shader property name to inspect", false),
                new ParameterInfo("includeValues", "Include current property values (heavier than metadata-only listing)", false, "false"),
                new ParameterInfo("includeHidden", "Include hidden shader properties", false, "false"),
                new ParameterInfo("maxProperties", "Maximum number of properties to return", false, "128")),
            ["set_property"] = WithSharedTargetParams(
                new ParameterInfo("materialAssetPath", "Material asset path target", false),
                new ParameterInfo("materialGuid", "Material asset GUID target", false),
                new ParameterInfo("materialIndex", "Renderer material slot index", false, "0"),
                new ParameterInfo("targetScope", "Renderer material scope: shared or instance", false, "shared"),
                new ParameterInfo("propertyName", "Shader property name", true),
                new ParameterInfo("value", "Float/range numeric value", false),
                new ParameterInfo("colorHex", "Color value like #RRGGBB or #RRGGBBAA", false),
                new ParameterInfo("r", "Color/vector X or R", false),
                new ParameterInfo("g", "Color/vector Y or G", false),
                new ParameterInfo("b", "Color/vector Z or B", false),
                new ParameterInfo("a", "Color alpha", false),
                new ParameterInfo("x", "Vector X", false),
                new ParameterInfo("y", "Vector Y", false),
                new ParameterInfo("z", "Vector Z", false),
                new ParameterInfo("w", "Vector W", false),
                new ParameterInfo("textureAssetPath", "Texture asset path for texture properties", false),
                new ParameterInfo("textureGuid", "Texture asset GUID for texture properties", false))
        };

        private static List<ParameterInfo> SharedTargetParams()
        {
            return new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            };
        }

        private static List<ParameterInfo> WithSharedTargetParams(params ParameterInfo[] extras)
        {
            var list = SharedTargetParams();
            list.AddRange(extras);
            return list;
        }
    }
}
