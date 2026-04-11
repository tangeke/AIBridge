using System.Collections.Generic;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// GameObject command builder: create, destroy, find, query, explain_query, resolver_diagnostics, set_active, rename, duplicate, get_info
    /// </summary>
    public class GameObjectCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "gameobject";
        public override string Description => "GameObject operations (create, destroy, query, diagnostics, etc.)";

        public override string[] Actions => new[]
        {
            "create", "destroy", "find", "query", "explain_query", "resolver_diagnostics", "set_active", "set_state", "rename", "duplicate", "get_info"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["create"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Name of the new GameObject", true),
                new ParameterInfo("primitiveType", "Primitive type: Cube, Sphere, Capsule, Cylinder, Plane, Quad", false),
                new ParameterInfo("parentPath", "Parent object path in hierarchy", false)
            },
            ["destroy"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject in hierarchy", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["find"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Name to search for", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("pathContains", "Filter by partial hierarchy path", false),
                new ParameterInfo("pathEquals", "Filter by exact hierarchy path", false),
                new ParameterInfo("parentPath", "Filter by exact parent hierarchy path", false),
                new ParameterInfo("tag", "Tag to search for", false),
                new ParameterInfo("withComponent", "Component type to filter by", false),
                new ParameterInfo("includeInactive", "Include objects under inactive parents", false, "true"),
                new ParameterInfo("directChildrenOnly", "When used with path filters, only return immediate children of that path", false, "false"),
                new ParameterInfo("depth", "Maximum absolute hierarchy depth (root = 0)", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("maxResults", "Maximum number of results", false, "10")
            },
            ["query"] = new List<ParameterInfo>
            {
                new ParameterInfo("nameContains", "Filter by partial object name", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("pathContains", "Filter by partial hierarchy path", false),
                new ParameterInfo("pathEquals", "Filter by exact hierarchy path", false),
                new ParameterInfo("parentPath", "Filter by exact parent hierarchy path", false),
                new ParameterInfo("tag", "Filter by tag", false),
                new ParameterInfo("layer", "Filter by layer name", false),
                new ParameterInfo("withComponent", "Filter by component type name", false),
                new ParameterInfo("includeInactive", "Include inactive objects", false, "true"),
                new ParameterInfo("rootOnly", "Only return root objects", false, "false"),
                new ParameterInfo("prefabOnly", "Only return prefab instances", false, "false"),
                new ParameterInfo("includeComponents", "Include component type names", false, "false"),
                new ParameterInfo("directChildrenOnly", "When used with path filters, only return immediate children of that path", false, "false"),
                new ParameterInfo("depth", "Maximum absolute hierarchy depth (root = 0)", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("limit", "Maximum number of results", false, "100")
            },
            ["explain_query"] = new List<ParameterInfo>
            {
                new ParameterInfo("nameContains", "Filter by partial object name", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("pathContains", "Filter by partial hierarchy path", false),
                new ParameterInfo("pathEquals", "Filter by exact hierarchy path", false),
                new ParameterInfo("parentPath", "Filter by exact parent hierarchy path", false),
                new ParameterInfo("tag", "Filter by tag", false),
                new ParameterInfo("layer", "Filter by layer name", false),
                new ParameterInfo("withComponent", "Filter by component type name", false),
                new ParameterInfo("includeInactive", "Include inactive objects", false, "true"),
                new ParameterInfo("rootOnly", "Only return root objects", false, "false"),
                new ParameterInfo("prefabOnly", "Only return prefab instances", false, "false"),
                new ParameterInfo("directChildrenOnly", "When used with path filters, only return immediate children of that path", false, "false"),
                new ParameterInfo("depth", "Maximum absolute hierarchy depth (root = 0)", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["resolver_diagnostics"] = new List<ParameterInfo>
            {
                new ParameterInfo("includeInactive", "Include inactive objects in scoped diagnostics", false, "true"),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["set_active"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("active", "Set active state", false),
                new ParameterInfo("toggle", "Toggle active state", false)
            },
            ["set_state"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("active", "Set active state", false),
                new ParameterInfo("tag", "Set tag", false),
                new ParameterInfo("layer", "Set layer by name", false),
                new ParameterInfo("isStatic", "Set static flag", false),
                new ParameterInfo("newName", "Rename in the same patch call", false)
            },
            ["rename"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false"),
                new ParameterInfo("newName", "New name for the GameObject", true)
            },
            ["duplicate"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject to duplicate", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            },
            ["get_info"] = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            }
        };
    }
}
