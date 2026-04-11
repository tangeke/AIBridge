using System.Collections.Generic;
using AIBridgeCLI.Core;

namespace AIBridgeCLI.Commands
{
    /// <summary>
    /// UGUI command builder: create common UI structures with sane defaults.
    /// </summary>
    public class UguiCommandBuilder : BaseCommandBuilder
    {
        public override string Type => "ugui";
        public override string Description => "UGUI authoring operations for canvas, elements, rects, images, text, and layouts";

        public override string[] Actions => new[]
        {
            "create_canvas", "create_element", "create_template", "create_screen", "create_modal", "create_list", "create_form", "set_rect", "set_text", "set_image", "set_layout"
        };

        protected override Dictionary<string, List<ParameterInfo>> ActionParameters => new Dictionary<string, List<ParameterInfo>>
        {
            ["create_canvas"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Canvas GameObject name", false, "Canvas"),
                new ParameterInfo("renderMode", "ScreenSpaceOverlay, ScreenSpaceCamera, or WorldSpace", false, "ScreenSpaceOverlay"),
                new ParameterInfo("parentPath", "Optional parent path", false),
                new ParameterInfo("ensureEventSystem", "Create EventSystem if missing", false, "true")
            },
            ["create_element"] = new List<ParameterInfo>
            {
                new ParameterInfo("kind", "panel, image, text, button", true),
                new ParameterInfo("name", "Element name", false),
                new ParameterInfo("parentPath", "Required parent path for the UI element", false),
                new ParameterInfo("text", "Initial text for text/button kinds", false)
            },
            ["create_template"] = new List<ParameterInfo>
            {
                new ParameterInfo("template", "screen, modal, list, form", true),
                new ParameterInfo("name", "Template root name", false),
                new ParameterInfo("parentPath", "Parent canvas or container path", false),
                new ParameterInfo("text", "Primary title text", false),
                new ParameterInfo("width", "Optional template width", false),
                new ParameterInfo("height", "Optional template height", false),
                new ParameterInfo("backgroundColorHex", "Optional template background color", false),
                new ParameterInfo("headerColorHex", "Optional template header color", false),
                new ParameterInfo("footerColorHex", "Optional template footer color", false),
                new ParameterInfo("backdropColorHex", "Optional modal backdrop color", false),
                new ParameterInfo("windowColorHex", "Optional modal window color", false)
            },
            ["create_screen"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Template root name", false),
                new ParameterInfo("parentPath", "Parent canvas or container path", false),
                new ParameterInfo("text", "Primary title text", false)
            },
            ["create_modal"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Template root name", false),
                new ParameterInfo("parentPath", "Parent canvas or container path", false),
                new ParameterInfo("text", "Primary title text", false),
                new ParameterInfo("width", "Modal width", false),
                new ParameterInfo("height", "Modal height", false)
            },
            ["create_list"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Template root name", false),
                new ParameterInfo("parentPath", "Parent canvas or container path", false),
                new ParameterInfo("text", "Primary title text", false)
            },
            ["create_form"] = new List<ParameterInfo>
            {
                new ParameterInfo("name", "Template root name", false),
                new ParameterInfo("parentPath", "Parent canvas or container path", false),
                new ParameterInfo("text", "Primary title text", false),
                new ParameterInfo("width", "Form width", false),
                new ParameterInfo("height", "Form height", false)
            },
            ["set_rect"] = SharedTargetParams(
                new ParameterInfo("anchorMinX", "Anchor min X", false),
                new ParameterInfo("anchorMinY", "Anchor min Y", false),
                new ParameterInfo("anchorMaxX", "Anchor max X", false),
                new ParameterInfo("anchorMaxY", "Anchor max Y", false),
                new ParameterInfo("pivotX", "Pivot X", false),
                new ParameterInfo("pivotY", "Pivot Y", false),
                new ParameterInfo("anchoredX", "Anchored position X", false),
                new ParameterInfo("anchoredY", "Anchored position Y", false),
                new ParameterInfo("width", "Width (sizeDelta.x)", false),
                new ParameterInfo("height", "Height (sizeDelta.y)", false),
                new ParameterInfo("offsetMinX", "offsetMin.x", false),
                new ParameterInfo("offsetMinY", "offsetMin.y", false),
                new ParameterInfo("offsetMaxX", "offsetMax.x", false),
                new ParameterInfo("offsetMaxY", "offsetMax.y", false)),
            ["set_text"] = SharedTargetParams(
                new ParameterInfo("text", "Text content", false),
                new ParameterInfo("fontSize", "Font size", false),
                new ParameterInfo("alignment", "TextAnchor enum name", false),
                new ParameterInfo("colorHex", "Text color as #RRGGBB or #RRGGBBAA", false)),
            ["set_image"] = SharedTargetParams(
                new ParameterInfo("spriteAssetPath", "Sprite asset path", false),
                new ParameterInfo("colorHex", "Image tint as #RRGGBB or #RRGGBBAA", false),
                new ParameterInfo("preserveAspect", "Preserve sprite aspect ratio", false)),
            ["set_layout"] = SharedTargetParams(
                new ParameterInfo("layout", "horizontal, vertical, or grid", true),
                new ParameterInfo("spacing", "Spacing for horizontal/vertical layouts", false),
                new ParameterInfo("paddingLeft", "Left padding", false),
                new ParameterInfo("paddingRight", "Right padding", false),
                new ParameterInfo("paddingTop", "Top padding", false),
                new ParameterInfo("paddingBottom", "Bottom padding", false),
                new ParameterInfo("childControlWidth", "Control child widths", false),
                new ParameterInfo("childControlHeight", "Control child heights", false),
                new ParameterInfo("childForceExpandWidth", "Force expand child widths", false),
                new ParameterInfo("childForceExpandHeight", "Force expand child heights", false),
                new ParameterInfo("cellWidth", "Grid cell width", false),
                new ParameterInfo("cellHeight", "Grid cell height", false),
                new ParameterInfo("spacingX", "Grid spacing X", false),
                new ParameterInfo("spacingY", "Grid spacing Y", false))
        };

        private static List<ParameterInfo> SharedTargetParams(params ParameterInfo[] extras)
        {
            var list = new List<ParameterInfo>
            {
                new ParameterInfo("path", "Path to the target GameObject", false),
                new ParameterInfo("instanceId", "Instance ID of the target GameObject", false),
                new ParameterInfo("globalId", "Stable GlobalObjectId of the target GameObject", false),
                new ParameterInfo("scene", "Scene name scope", false),
                new ParameterInfo("scenePath", "Scene path scope", false),
                new ParameterInfo("includePrefabStage", "Include current Prefab Stage objects", false, "false"),
                new ParameterInfo("includeDontDestroyOnLoad", "Include DontDestroyOnLoad objects", false, "false")
            };
            list.AddRange(extras);
            return list;
        }

        public override CommandRequest Build(string action, Dictionary<string, string> options)
        {
            if (action == "create_screen" || action == "create_modal" || action == "create_list" || action == "create_form")
            {
                options = new Dictionary<string, string>(options)
                {
                    ["template"] = action.Substring("create_".Length)
                };
                action = "create_template";
            }

            return base.Build(action, options);
        }
    }
}
