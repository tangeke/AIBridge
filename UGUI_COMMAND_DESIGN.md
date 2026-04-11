# UGUI Command Set Design Proposal for AIBridge

## 1. The Problem with Raw APIs
Currently, an AI agent using AIBridge must execute 8-12 low-level commands (`gameobject create`, `inspector add_component`, `inspector set_property`, `transform set_parent`) just to create a functional UGUI Button. Furthermore, manipulating `RectTransform` via raw properties (`anchorMin`, `anchorMax`, `sizeDelta`, `offsetMin`, `offsetMax`) requires complex mental math that LLMs struggle with, often resulting in broken layouts.

To align with UI/UX design principles, the AI needs **ergonomic, intent-based workflows** rather than raw property dumping.

## 2. Proposed Command: `ugui`
Introduce a dedicated `ugui` command category that abstracts component assembly and RectTransform math into high-level semantic actions.

### Core Actions

#### `create_canvas`
Creates the root UI hierarchy.
- **Params**: `name`
- **Sane Defaults**: 
  - Adds `Canvas` (Screen Space - Overlay).
  - Adds `CanvasScaler` (Scale With Screen Size, Reference Resolution: 1920x1080).
  - Adds `GraphicRaycaster`.
  - Adds an `EventSystem` to the scene if one doesn't exist.

#### `create_panel`
Creates a background container.
- **Params**: `name`, `parentPath`, `color` (hex)
- **Sane Defaults**: 
  - Adds `Image` component.
  - Sets `RectTransform` to stretch fully across its parent (`anchorMin=0,0`, `anchorMax=1,1`, zero offsets).
  - Default color: `#FFFFFF` with standard background sprite if available.

#### `create_text`
Creates a text element (preferring TextMeshProUGUI).
- **Params**: `name`, `parentPath`, `text`, `fontSize`, `alignment` (Left, Center, Right), `color`
- **Sane Defaults**: 
  - Adds `TextMeshProUGUI`.
  - Disables raycast target (performance best practice).
  - Default alignment: `Center` or `Left`.

#### `create_image`
Creates a visual element.
- **Params**: `name`, `parentPath`, `spritePath` (or GUID), `color`, `preserveAspect`
- **Sane Defaults**: 
  - Adds `Image`.
  - Raycast target disabled by default unless it's interactive.

#### `create_button`
Assembles a complete, interactive button.
- **Params**: `name`, `parentPath`, `text`, `width`, `height`
- **Sane Defaults**: 
  - Creates root GO with `Image` and `Button` components.
  - Auto-links the `Image` to the `Button.targetGraphic`.
  - Creates a child GO named "Text" with `TextMeshProUGUI`.
  - Sets child text to stretch fully across the button.
  - Default size: 160x30.

#### `create_layout`
Applies layout groups to a container.
- **Params**: `name`, `parentPath`, `type` (Vertical, Horizontal, Grid), `spacing`, `padding` (top, bottom, left, right), `childAlignment`
- **Sane Defaults**: 
  - Adds `VerticalLayoutGroup` / `HorizontalLayoutGroup`.
  - `Child Controls Size` enabled for width/height.
  - `Child Force Expand` disabled (prevents weird stretching).

#### `set_rect` (The Most Critical Command)
Abstracts RectTransform math into semantic presets.
- **Params**: `path`, `preset`, `width`, `height`, `posX`, `posY`
- **Presets**: `TopLeft`, `TopCenter`, `TopRight`, `MiddleLeft`, `MiddleCenter`, `MiddleRight`, `BottomLeft`, `BottomCenter`, `BottomRight`, `StretchAll`, `StretchHorizontal`, `StretchVertical`.
- **Behavior**: The backend translates the preset into the correct `anchorMin`, `anchorMax`, and `pivot`, then applies the width/height/positions via `sizeDelta` and `anchoredPosition`.

#### `set_style`
A unified way to change visual properties without knowing component specifics.
- **Params**: `path`, `color`, `text`, `fontSize`, `spritePath`
- **Behavior**: The backend detects if the object has an `Image`, `Text`, or `TextMeshProUGUI` and applies the relevant properties automatically.

## 3. Mapping UI Skill Principles to Command Design

1. **Consistency & Primitives**: By providing `create_panel` and `create_layout`, the AI is encouraged to build UI using structural primitives rather than absolute positioning, aligning with responsive design principles.
2. **Ergonomics over Granularity**: A single `create_button` command prevents the AI from forgetting to add a `CanvasRenderer` or failing to link the `TargetGraphic`, ensuring the output is always a valid, clickable Unity UI element.
3. **Layout Intents**: The `set_rect` command with presets (e.g., `StretchAll`) maps directly to how designers think ("make this fill the parent") rather than how the engine stores data (`offsetMin`, `offsetMax`).

## 4. Avoiding Over-Granular Low-Level APIs
- **Auto-linking**: Commands like `create_button` or `create_scrollview` (if added later) should automatically wire up internal references (TargetGraphic, Viewport, Content).
- **Component Bundling**: Never force the AI to manually add `CanvasRenderer` or `RectTransform`. Any `ugui create_*` command should implicitly handle the boilerplate components.
- **Smart Updates**: `set_style` prevents the AI from needing to query `inspector get_components` just to find out if it should modify a `Text` or `TextMeshProUGUI` component.