using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// Inspector command builder: get_components, get_properties, set_property, add_component, remove_component
    /// </summary>
    public class InspectorCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "inspector";
        public override string Description => "Component/Inspector operations (get, set, add, remove)";

        public override string[] Actions => new[]
        {
            "get_components", "get_properties", "set_property", "set_properties", "add_component", "ensure_component", "remove_component", "set_component_enabled"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["get_components"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["get_properties"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("componentName", "Name of the component", false),
                new ParameterInfo("componentIndex", "Index of the component", false)
            },
            ["set_property"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("componentName", "Name of the component", false),
                new ParameterInfo("componentIndex", "Index of the component", false),
                new ParameterInfo("propertyName", "Name of the property to set", true),
                new ParameterInfo("value", "Literal value to set for non-object-reference properties", false),
                new ParameterInfo("valueGlobalId", "GlobalObjectId to assign to an ObjectReference property", false),
                new ParameterInfo("valueAssetPath", "Asset path to assign to an ObjectReference property", false),
                new ParameterInfo("valueComponentName", "When assigning from a GameObject/prefab, pick a component by type/name", false),
                new ParameterInfo("valueComponentIndex", "When assigning from a GameObject/prefab, pick a component by component index", false),
                new ParameterInfo("clearReference", "Clear an ObjectReference property to null", false, "false")
            },
            ["add_component"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("typeName", "Type name of the component (e.g., BoxCollider, Rigidbody)", true)
            },
            ["ensure_component"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("typeName", "Type name of the component to ensure", true)
            },
            ["remove_component"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("componentName", "Name of the component", false),
                new ParameterInfo("componentIndex", "Index of the component", false),
                new ParameterInfo("componentInstanceId", "Instance ID of the component", false)
            },
            ["set_properties"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("componentName", "Name of the component", false),
                new ParameterInfo("componentIndex", "Index of the component", false),
                new ParameterInfo("json", "JSON object passed via global --json containing a properties map", false)
            },
            ["set_component_enabled"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("componentName", "Name of the component", false),
                new ParameterInfo("componentIndex", "Index of the component", false),
                new ParameterInfo("enabled", "Target enabled state", true)
            }
        };
    }
}
