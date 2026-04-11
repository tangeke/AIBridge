using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AIBridge.Editor
{
    /// <summary>
    /// High-level UGUI authoring helpers.
    /// </summary>
    public class UguiCommand : ICommand, ICommandMetadataProvider
    {
        public string Type => "ugui";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "create_canvas");
            try
            {
                switch (action.ToLowerInvariant())
                {
                    case "create_canvas": return CreateCanvas(request);
                    case "create_element": return CreateElement(request);
                    case "create_template": return CreateTemplate(request);
                    case "set_rect": return SetRect(request);
                    case "set_text": return SetText(request);
                    case "set_image": return SetImage(request);
                    case "set_layout": return SetLayout(request);
                    default:
                        return CommandResult.Failure(request.id, "Unknown action: " + action + ". Supported: create_canvas, create_element, create_template, set_rect, set_text, set_image, set_layout");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "ui",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    Action("create_canvas", "Create a Canvas root with CanvasScaler, GraphicRaycaster, and optional EventSystem.", true),
                    Action("create_element", "Create a common UGUI element with sane defaults under a parent path.", true),
                    Action("create_template", "Create a higher-level UGUI template such as screen, modal, list, or form.", true),
                    Action("set_rect", "Patch RectTransform anchors, pivot, size, offsets, and anchored position.", true),
                    Action("set_text", "Set text, font size, alignment, and color on a UGUI Text.", true),
                    Action("set_image", "Set sprite, color, and preserveAspect on a UGUI Image.", true),
                    Action("set_layout", "Add or configure common UGUI layout helpers.", true)
                }
            };
        }

        private CommandResult CreateTemplate(CommandRequest request)
        {
            var template = request.GetParam<string>("template", null);
            if (string.IsNullOrWhiteSpace(template))
            {
                return CommandResult.Failure(request.id, "Missing 'template' parameter");
            }

            switch (template.ToLowerInvariant())
            {
                case "screen":
                    return CreateScreenTemplate(request);
                case "modal":
                    return CreateModalTemplate(request);
                case "list":
                    return CreateListTemplate(request);
                case "form":
                    return CreateFormTemplate(request);
                default:
                    return CommandResult.Failure(request.id, $"Unsupported UGUI template: {template}. Supported: screen, modal, list, form");
            }
        }

        private CommandResult CreateCanvas(CommandRequest request)
        {
            var name = request.GetParam("name", "Canvas");
            var parent = ResolveExplicitParent(request);

            var canvasGo = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Undo.RegisterCreatedObjectUndo(canvasGo, $"Create Canvas {name}");
            if (parent != null)
            {
                canvasGo.transform.SetParent(parent.transform, false);
            }

            var canvas = canvasGo.GetComponent<Canvas>();
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            canvas.renderMode = ParseRenderMode(request.GetParam("renderMode", "ScreenSpaceOverlay"));
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (request.GetParam("ensureEventSystem", true))
            {
                EnsureEventSystem();
            }

            Selection.activeGameObject = canvasGo;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, canvasGo, "canvasCreated");
        }

        private CommandResult CreateElement(CommandRequest request)
        {
            var kind = request.GetParam<string>("kind", null);
            if (string.IsNullOrWhiteSpace(kind))
            {
                return CommandResult.Failure(request.id, "Missing 'kind' parameter");
            }

            var parent = ResolveRequiredParent(request);
            if (parent == null)
            {
                return CommandResult.Failure(request.id, "UGUI element creation requires a valid parentPath or selected canvas object");
            }

            var name = request.GetParam("name", kind);
            GameObject go;
            switch (kind.ToLowerInvariant())
            {
                case "panel":
                    go = CreateUiObject(name, parent, typeof(Image));
                    var panelImage = go.GetComponent<Image>();
                    panelImage.color = new Color(1f, 1f, 1f, 0.75f);
                    StretchToParent(go.GetComponent<RectTransform>());
                    break;
                case "image":
                    go = CreateUiObject(name, parent, typeof(Image));
                    break;
                case "text":
                    go = CreateUiObject(name, parent, typeof(Text));
                    ConfigureText(go.GetComponent<Text>(), request.GetParam("text", name));
                    break;
                case "button":
                    go = CreateUiObject(name, parent, typeof(Image), typeof(Button));
                    ConfigureButton(go, request.GetParam("text", name));
                    break;
                default:
                    return CommandResult.Failure(request.id, $"Unsupported UGUI kind: {kind}. Supported: panel, image, text, button");
            }

            Selection.activeGameObject = go;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, go, "elementCreated");
        }

        private CommandResult SetRect(CommandRequest request)
        {
            var rect = ResolveRectTransform(request);
            if (rect == null)
            {
                return CommandResult.Failure(request.id, "RectTransform target not found");
            }

            Undo.RecordObject(rect, $"Set Rect {rect.name}");
            if (request.HasParam("anchorMinX") || request.HasParam("anchorMinY"))
            {
                rect.anchorMin = new Vector2(request.GetParam("anchorMinX", rect.anchorMin.x), request.GetParam("anchorMinY", rect.anchorMin.y));
            }
            if (request.HasParam("anchorMaxX") || request.HasParam("anchorMaxY"))
            {
                rect.anchorMax = new Vector2(request.GetParam("anchorMaxX", rect.anchorMax.x), request.GetParam("anchorMaxY", rect.anchorMax.y));
            }
            if (request.HasParam("pivotX") || request.HasParam("pivotY"))
            {
                rect.pivot = new Vector2(request.GetParam("pivotX", rect.pivot.x), request.GetParam("pivotY", rect.pivot.y));
            }
            if (request.HasParam("anchoredX") || request.HasParam("anchoredY"))
            {
                rect.anchoredPosition = new Vector2(request.GetParam("anchoredX", rect.anchoredPosition.x), request.GetParam("anchoredY", rect.anchoredPosition.y));
            }
            if (request.HasParam("width") || request.HasParam("height"))
            {
                rect.sizeDelta = new Vector2(request.GetParam("width", rect.sizeDelta.x), request.GetParam("height", rect.sizeDelta.y));
            }
            if (request.HasParam("offsetMinX") || request.HasParam("offsetMinY"))
            {
                rect.offsetMin = new Vector2(request.GetParam("offsetMinX", rect.offsetMin.x), request.GetParam("offsetMinY", rect.offsetMin.y));
            }
            if (request.HasParam("offsetMaxX") || request.HasParam("offsetMaxY"))
            {
                rect.offsetMax = new Vector2(request.GetParam("offsetMaxX", rect.offsetMax.x), request.GetParam("offsetMaxY", rect.offsetMax.y));
            }

            EditorUtility.SetDirty(rect);
            return DescribeResult(request.id, rect.gameObject, "rectUpdated");
        }

        private CommandResult SetText(CommandRequest request)
        {
            var go = ResolveUiGameObject(request);
            var text = go != null ? go.GetComponent<Text>() : null;
            if (text == null)
            {
                return CommandResult.Failure(request.id, "Target does not have a UnityEngine.UI.Text component");
            }

            Undo.RecordObject(text, $"Set Text {text.name}");
            if (request.HasParam("text")) text.text = request.GetParam("text", text.text);
            if (request.HasParam("fontSize")) text.fontSize = request.GetParam("fontSize", text.fontSize);
            if (request.HasParam("alignment")) text.alignment = ParseTextAnchor(request.GetParam("alignment", text.alignment.ToString()));
            if (request.HasParam("colorHex")) text.color = ParseColor(request.GetParam<string>("colorHex", "#FFFFFF"), text.color);
            EditorUtility.SetDirty(text);
            return DescribeResult(request.id, go, "textUpdated");
        }

        private CommandResult SetImage(CommandRequest request)
        {
            var go = ResolveUiGameObject(request);
            var image = go != null ? go.GetComponent<Image>() : null;
            if (image == null)
            {
                return CommandResult.Failure(request.id, "Target does not have a UnityEngine.UI.Image component");
            }

            Undo.RecordObject(image, $"Set Image {image.name}");
            var spritePath = request.GetParam<string>("spriteAssetPath", null);
            if (!string.IsNullOrWhiteSpace(spritePath))
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sprite == null)
                {
                    return CommandResult.Failure(request.id, $"Sprite not found at path: {spritePath}");
                }

                image.sprite = sprite;
            }

            if (request.HasParam("colorHex")) image.color = ParseColor(request.GetParam<string>("colorHex", "#FFFFFF"), image.color);
            if (request.HasParam("preserveAspect")) image.preserveAspect = request.GetParam("preserveAspect", image.preserveAspect);
            EditorUtility.SetDirty(image);
            return DescribeResult(request.id, go, "imageUpdated");
        }

        private CommandResult SetLayout(CommandRequest request)
        {
            var go = ResolveUiGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "Target GameObject not found");
            }

            var layout = request.GetParam<string>("layout", null);
            if (string.IsNullOrWhiteSpace(layout))
            {
                return CommandResult.Failure(request.id, "Missing 'layout' parameter");
            }

            Component created = null;
            switch (layout.ToLowerInvariant())
            {
                case "horizontal":
                    created = EnsureComponent<HorizontalLayoutGroup>(go);
                    ApplyHorizontalVerticalLayout((HorizontalOrVerticalLayoutGroup)created, request);
                    break;
                case "vertical":
                    created = EnsureComponent<VerticalLayoutGroup>(go);
                    ApplyHorizontalVerticalLayout((HorizontalOrVerticalLayoutGroup)created, request);
                    break;
                case "grid":
                    var grid = EnsureComponent<GridLayoutGroup>(go);
                    if (request.HasParam("cellWidth") || request.HasParam("cellHeight"))
                    {
                        grid.cellSize = new Vector2(request.GetParam("cellWidth", grid.cellSize.x), request.GetParam("cellHeight", grid.cellSize.y));
                    }
                    if (request.HasParam("spacingX") || request.HasParam("spacingY"))
                    {
                        grid.spacing = new Vector2(request.GetParam("spacingX", grid.spacing.x), request.GetParam("spacingY", grid.spacing.y));
                    }
                    created = grid;
                    break;
                default:
                    return CommandResult.Failure(request.id, $"Unsupported layout type: {layout}. Supported: horizontal, vertical, grid");
            }

            EditorUtility.SetDirty(created);
            return DescribeResult(request.id, go, "layoutUpdated");
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>();
            return existing != null ? existing : Undo.AddComponent<T>(go);
        }

        private static GameObject CreateUiObject(string name, GameObject parent, params Type[] extraComponents)
        {
            var componentList = new Type[extraComponents.Length + 1];
            componentList[0] = typeof(RectTransform);
            Array.Copy(extraComponents, 0, componentList, 1, extraComponents.Length);
            var go = new GameObject(name, componentList);
            Undo.RegisterCreatedObjectUndo(go, $"Create UI Element {name}");
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        private static void ConfigureText(Text text, string content)
        {
            text.text = content;
            text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.raycastTarget = false;
            var rect = text.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(160f, 30f);
        }

        private static void ConfigureButton(GameObject buttonGo, string label)
        {
            var image = buttonGo.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0.9f);
            var rect = buttonGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(160f, 36f);

            var labelGo = CreateUiObject("Label", buttonGo, typeof(Text));
            var text = labelGo.GetComponent<Text>();
            ConfigureText(text, label);
            StretchToParent(labelGo.GetComponent<RectTransform>());
        }

        private CommandResult CreateScreenTemplate(CommandRequest request)
        {
            var rootName = request.GetParam("name", "UIScreen");
            var parent = ResolveRequiredParent(request);
            if (parent == null)
            {
                return CommandResult.Failure(request.id, "screen template requires a parent canvas or selected canvas object");
            }

            var root = CreateUiObject(rootName, parent, typeof(Image));
            var rootRect = root.GetComponent<RectTransform>();
            StretchToParent(rootRect);
            root.GetComponent<Image>().color = ParseColor(request.GetParam<string>("backgroundColorHex", "#101820FF"), new Color(0.06f, 0.09f, 0.13f, 1f));

            var header = CreateUiObject("Header", root, typeof(Image));
            SetAnchors(header.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 0f, -80f, 0f, 0f);
            header.GetComponent<Image>().color = ParseColor(request.GetParam<string>("headerColorHex", "#1B2635FF"), new Color(0.11f, 0.15f, 0.21f, 1f));

            var title = CreateUiObject("Title", header, typeof(Text));
            ConfigureText(title.GetComponent<Text>(), request.GetParam("text", rootName));
            StretchToParent(title.GetComponent<RectTransform>());

            var body = CreateUiObject("Body", root, typeof(Image));
            SetAnchors(body.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 0f, 0f, 0f, -80f);
            body.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.02f);

            var footer = CreateUiObject("Footer", root, typeof(Image));
            SetAnchors(footer.GetComponent<RectTransform>(), 0f, 0f, 1f, 0f, 0f, 0f, 0f, 64f);
            footer.GetComponent<Image>().color = ParseColor(request.GetParam<string>("footerColorHex", "#1B2635FF"), new Color(0.11f, 0.15f, 0.21f, 1f));

            Selection.activeGameObject = root;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, root, "templateCreated");
        }

        private CommandResult CreateModalTemplate(CommandRequest request)
        {
            var rootName = request.GetParam("name", "Modal");
            var parent = ResolveRequiredParent(request);
            if (parent == null)
            {
                return CommandResult.Failure(request.id, "modal template requires a parent canvas or selected canvas object");
            }

            var blocker = CreateUiObject(rootName, parent, typeof(Image));
            StretchToParent(blocker.GetComponent<RectTransform>());
            blocker.GetComponent<Image>().color = ParseColor(request.GetParam<string>("backdropColorHex", "#00000099"), new Color(0f, 0f, 0f, 0.6f));

            var window = CreateUiObject("Window", blocker, typeof(Image));
            var windowRect = window.GetComponent<RectTransform>();
            windowRect.anchorMin = windowRect.anchorMax = windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.anchoredPosition = Vector2.zero;
            windowRect.sizeDelta = new Vector2(request.GetParam("width", 600f), request.GetParam("height", 400f));
            window.GetComponent<Image>().color = ParseColor(request.GetParam<string>("windowColorHex", "#FFFFFFFF"), Color.white);

            var header = CreateUiObject("Header", window, typeof(Image));
            SetAnchors(header.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 0f, -60f, 0f, 0f);
            header.GetComponent<Image>().color = ParseColor(request.GetParam<string>("headerColorHex", "#EEF2F6FF"), new Color(0.93f, 0.95f, 0.97f, 1f));

            var title = CreateUiObject("Title", header, typeof(Text));
            ConfigureText(title.GetComponent<Text>(), request.GetParam("text", "Modal Title"));
            StretchToParent(title.GetComponent<RectTransform>());

            var closeButton = CreateUiObject("CloseButton", header, typeof(Image), typeof(Button));
            var closeRect = closeButton.GetComponent<RectTransform>();
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 0.5f);
            closeRect.pivot = new Vector2(1f, 0.5f);
            closeRect.sizeDelta = new Vector2(40f, 40f);
            closeRect.anchoredPosition = new Vector2(-10f, 0f);
            ConfigureButton(closeButton, "X");

            var content = CreateUiObject("Content", window, typeof(Image));
            SetAnchors(content.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 20f, 20f, -20f, -80f);
            content.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.05f);

            Selection.activeGameObject = blocker;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, blocker, "templateCreated");
        }

        private CommandResult CreateListTemplate(CommandRequest request)
        {
            var rootName = request.GetParam("name", "List");
            var parent = ResolveRequiredParent(request);
            if (parent == null)
            {
                return CommandResult.Failure(request.id, "list template requires a parent canvas or selected canvas object");
            }

            var root = CreateUiObject(rootName, parent, typeof(Image));
            root.GetComponent<Image>().color = ParseColor(request.GetParam<string>("backgroundColorHex", "#FFFFFFFF"), Color.white);
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(request.GetParam("width", 420f), request.GetParam("height", 520f));

            var title = CreateUiObject("Title", root, typeof(Text));
            ConfigureText(title.GetComponent<Text>(), request.GetParam("text", rootName));
            SetAnchors(title.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 20f, -50f, -20f, -10f);

            var body = CreateUiObject("Items", root, typeof(Image));
            SetAnchors(body.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 20f, 20f, -20f, -70f);
            body.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.04f);
            var layout = EnsureComponent<VerticalLayoutGroup>(body);
            layout.spacing = 12f;
            layout.padding.left = 12;
            layout.padding.right = 12;
            layout.padding.top = 12;
            layout.padding.bottom = 12;
            layout.childControlWidth = true;
            layout.childControlHeight = false;

            for (var i = 1; i <= 3; i++)
            {
                var item = CreateUiObject($"Item{i}", body, typeof(Image), typeof(Button));
                item.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 48f);
                ConfigureButton(item, $"Item {i}");
            }

            Selection.activeGameObject = root;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, root, "templateCreated");
        }

        private CommandResult CreateFormTemplate(CommandRequest request)
        {
            var rootName = request.GetParam("name", "Form");
            var parent = ResolveRequiredParent(request);
            if (parent == null)
            {
                return CommandResult.Failure(request.id, "form template requires a parent canvas or selected canvas object");
            }

            var root = CreateUiObject(rootName, parent, typeof(Image));
            root.GetComponent<Image>().color = ParseColor(request.GetParam<string>("backgroundColorHex", "#FFFFFFFF"), Color.white);
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(request.GetParam("width", 480f), request.GetParam("height", 360f));

            var title = CreateUiObject("Title", root, typeof(Text));
            ConfigureText(title.GetComponent<Text>(), request.GetParam("text", rootName));
            SetAnchors(title.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 20f, -50f, -20f, -10f);

            var body = CreateUiObject("Fields", root, typeof(Image));
            SetAnchors(body.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 20f, 80f, -20f, -70f);
            body.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);
            var layout = EnsureComponent<VerticalLayoutGroup>(body);
            layout.spacing = 10f;
            layout.padding.left = 10;
            layout.padding.right = 10;
            layout.padding.top = 10;
            layout.padding.bottom = 10;
            layout.childControlWidth = true;
            layout.childControlHeight = false;

            CreateFormField(body, "Username");
            CreateFormField(body, "Password");

            var submit = CreateUiObject("SubmitButton", root, typeof(Image), typeof(Button));
            submit.GetComponent<RectTransform>().sizeDelta = new Vector2(180f, 42f);
            submit.GetComponent<RectTransform>().anchorMin = submit.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            submit.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            submit.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 20f);
            ConfigureButton(submit, "Submit");

            Selection.activeGameObject = root;
            SceneGameObjectResolver.MarkDirty();
            return DescribeResult(request.id, root, "templateCreated");
        }

        private static void CreateFormField(GameObject parent, string label)
        {
            var row = CreateUiObject(label + "Row", parent, typeof(Image));
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 72f);
            row.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.02f);

            var labelGo = CreateUiObject("Label", row, typeof(Text));
            ConfigureText(labelGo.GetComponent<Text>(), label);
            SetAnchors(labelGo.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 0f, -28f, 0f, 0f);

            var input = CreateUiObject("Input", row, typeof(Image), typeof(InputField));
            SetAnchors(input.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 0f, 0f, 0f, -34f);
            input.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.9f);
            var placeholder = CreateUiObject("Placeholder", input, typeof(Text));
            ConfigureText(placeholder.GetComponent<Text>(), label);
            placeholder.GetComponent<Text>().fontStyle = FontStyle.Italic;
            placeholder.GetComponent<Text>().color = new Color(0.4f, 0.4f, 0.4f, 0.7f);
            StretchToParent(placeholder.GetComponent<RectTransform>());
            var text = CreateUiObject("Text", input, typeof(Text));
            ConfigureText(text.GetComponent<Text>(), string.Empty);
            StretchToParent(text.GetComponent<RectTransform>());

            var inputField = input.GetComponent<InputField>();
            inputField.textComponent = text.GetComponent<Text>();
            inputField.placeholder = placeholder.GetComponent<Text>();
        }

        private static void SetAnchors(RectTransform rect, float anchorMinX, float anchorMinY, float anchorMaxX, float anchorMaxY, float offsetMinX, float offsetMinY, float offsetMaxX, float offsetMaxY)
        {
            rect.anchorMin = new Vector2(anchorMinX, anchorMinY);
            rect.anchorMax = new Vector2(anchorMaxX, anchorMaxY);
            rect.offsetMin = new Vector2(offsetMinX, offsetMinY);
            rect.offsetMax = new Vector2(offsetMaxX, offsetMaxY);
        }

        private static void StretchToParent(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private GameObject ResolveExplicitParent(CommandRequest request)
        {
            var parentPath = request.GetParam<string>("parentPath", null);
            if (!string.IsNullOrWhiteSpace(parentPath))
            {
                return SceneGameObjectResolver.FindByPath(parentPath);
            }

            return null;
        }

        private GameObject ResolveRequiredParent(CommandRequest request)
        {
            var parent = ResolveExplicitParent(request) ?? Selection.activeGameObject;
            if (parent != null)
            {
                return parent;
            }

            foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                return canvas.gameObject;
            }

            return null;
        }

        private GameObject ResolveUiGameObject(CommandRequest request)
        {
            return SceneGameObjectResolver.FindByRequest(request) ?? Selection.activeGameObject;
        }

        private RectTransform ResolveRectTransform(CommandRequest request)
        {
            return ResolveUiGameObject(request)?.GetComponent<RectTransform>();
        }

        private static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null)
            {
                return;
            }

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Undo.RegisterCreatedObjectUndo(eventSystem, "Create EventSystem");
        }

        private static RenderMode ParseRenderMode(string renderMode)
        {
            switch ((renderMode ?? string.Empty).ToLowerInvariant())
            {
                case "screenspacecamera":
                case "screen_space_camera":
                    return RenderMode.ScreenSpaceCamera;
                case "worldspace":
                case "world_space":
                    return RenderMode.WorldSpace;
                default:
                    return RenderMode.ScreenSpaceOverlay;
            }
        }

        private static TextAnchor ParseTextAnchor(string alignment)
        {
            if (Enum.TryParse(alignment, true, out TextAnchor anchor))
            {
                return anchor;
            }

            return TextAnchor.MiddleCenter;
        }

        private static Color ParseColor(string html, Color fallback)
        {
            return !string.IsNullOrWhiteSpace(html) && ColorUtility.TryParseHtmlString(html, out var parsed) ? parsed : fallback;
        }

        private static void ApplyHorizontalVerticalLayout(HorizontalOrVerticalLayoutGroup layout, CommandRequest request)
        {
            layout.spacing = request.GetParam("spacing", layout.spacing);
            if (request.HasParam("paddingLeft") || request.HasParam("paddingRight") || request.HasParam("paddingTop") || request.HasParam("paddingBottom"))
            {
                layout.padding.left = request.GetParam("paddingLeft", layout.padding.left);
                layout.padding.right = request.GetParam("paddingRight", layout.padding.right);
                layout.padding.top = request.GetParam("paddingTop", layout.padding.top);
                layout.padding.bottom = request.GetParam("paddingBottom", layout.padding.bottom);
            }

            if (request.HasParam("childControlWidth")) layout.childControlWidth = request.GetParam("childControlWidth", layout.childControlWidth);
            if (request.HasParam("childControlHeight")) layout.childControlHeight = request.GetParam("childControlHeight", layout.childControlHeight);
            if (request.HasParam("childForceExpandWidth")) layout.childForceExpandWidth = request.GetParam("childForceExpandWidth", layout.childForceExpandWidth);
            if (request.HasParam("childForceExpandHeight")) layout.childForceExpandHeight = request.GetParam("childForceExpandHeight", layout.childForceExpandHeight);
        }

        private CommandResult DescribeResult(string requestId, GameObject go, string operation)
        {
            var rect = go.GetComponent<RectTransform>();
            return CommandResult.Success(requestId, new
            {
                operation = operation,
                name = go.name,
                path = SceneGameObjectResolver.GetLiveHierarchyPath(go.transform),
                instanceId = go.GetInstanceID(),
                rect = rect != null ? new
                {
                    anchoredPosition = rect.anchoredPosition,
                    sizeDelta = rect.sizeDelta,
                    anchorMin = rect.anchorMin,
                    anchorMax = rect.anchorMax,
                    pivot = rect.pivot
                } : null
            });
        }

        private static CommandActionMetadata Action(string name, string description, bool destructive = false)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                destructive = destructive
            };
        }
    }
}
