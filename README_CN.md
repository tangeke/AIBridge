# AI Bridge

[English](./README.md) | 中文

AI 编码助手与 Unity Editor 之间的文件通信框架。

## 功能特性

- **GameObject** - 创建、删除、查找、重命名、复制、切换/批量修改状态
- **Transform** - 位置、旋转、缩放、父子层级、同级顺序、LookAt、组合式位姿修改
- **Component/Inspector** - 获取/设置属性、批量设置属性、添加/确保/移除组件、启用/禁用 Behaviour
- **Material & Shader** - 查看材质槽、分配材质、切换 Shader、查看/设置 Shader 属性
- **UGUI** - 创建 Canvas、面板、按钮、文本、图片，修改 RectTransform，配置布局
- **UGUI 模板** - 快速创建 screen/modal/list/form 高层模板
- **Scene** - 加载、保存、查看已加载场景、切换激活场景、卸载场景、全部保存、获取层级、创建新场景
- **Scene QA & Checkpoint** - 校验场景、查找缺失问题、创建/列出/对比/恢复 checkpoint
- **Prefab** - 实例化、保存、解包、应用覆盖
- **Prefab QA & Checkpoint** - 校验 prefab、查找损坏实例、创建/列出/对比/恢复 checkpoint
- **Asset** - 搜索、导入、刷新、按过滤器查找、路径/GUID 查询、exists/move/copy/delete
- **编辑器控制** - 编译、撤销/重做、播放模式、诊断、ping
- **项目元数据** - 查询构建设置、Tag、Layer、Sorting Layer、Packages 清单
- **截图 & GIF** - 捕获游戏视图、录制动画 GIF
- **批量命令** - 高效执行多个命令
- **运行时扩展** - Play 模式自定义处理器

## 为什么选择 AI Bridge？（对比 Unity MCP）

| 特性 | AI Bridge | Unity MCP |
|------|-----------|-----------|
| 通信方式 | 文件通信 | WebSocket 长连接 |
| Unity 编译时 | **正常工作** | 连接断开 |
| 端口冲突 | 无 | 可能导致重连失败 |
| 多工程支持 | **支持** | 不支持 |
| 稳定性 | **高** | 受编译/重启影响 |
| 上下文消耗 | **低** | 较高 |
| 扩展性 | 简单接口 | 需了解 MCP 协议 |

**MCP 的问题**：Unity MCP 使用 WebSocket 长连接。当 Unity 重新编译时（开发过程中频繁发生），连接会断开。端口冲突还可能导致无法重连，使用体验较差。

**AI Bridge 方案**：通过文件通信，AI Bridge 从根源上完美解决了这些问题。命令以 JSON 文件写入，结果以文件读取——简单、稳定、可靠，不受 Unity 状态影响。

## 概述

AI Bridge 使 AI 编码助手（如 Claude、GPT 等）能够通过简单的基于文件的协议与 Unity Editor 进行通信。这使得 AI 能够：

- 创建和操作 GameObject
- 修改 Transform 和 Component
- 加载和保存场景
- 捕获截图和 GIF 录制
- 执行菜单项
- 以及更多功能...

## 安装

### 通过 Unity Package Manager

1. 打开 Unity Package Manager（Window > Package Manager）
2. 点击 "+" > "Add package from git URL"
3. 输入：`https://github.com/liyingsong99/AIBridge.git`

### 手动安装

1. 下载或克隆此仓库
2. 将整个文件夹复制到 Unity 项目的 `Packages` 目录

## 系统要求

- Unity 2021.3 或更高版本
- .NET 6.0 Runtime（用于 CLI 工具）
- Newtonsoft.Json (com.unity.nuget.newtonsoft-json)

## 包结构

```
cn.lys.aibridge/
├── package.json
├── README.md
├── README_CN.md
├── Editor/
│   ├── cn.lys.aibridge.Editor.asmdef
│   ├── Core/
│   │   ├── AIBridge.cs              # 主入口点
│   │   ├── CommandWatcher.cs        # 命令文件监视器
│   │   └── CommandQueue.cs          # 命令处理队列
│   ├── Commands/
│   │   ├── ICommand.cs              # 命令接口
│   │   ├── CommandRegistry.cs       # 命令注册表
│   │   └── ...                      # 各种命令实现
│   ├── Models/
│   │   ├── CommandRequest.cs        # 请求模型
│   │   └── CommandResult.cs         # 结果模型
│   └── Utils/
│       ├── AIBridgeLogger.cs        # 日志工具
│       └── ComponentTypeResolver.cs  # 组件类型解析器
├── Runtime/
│   ├── cn.lys.aibridge.Runtime.asmdef
│   ├── AIBridgeRuntime.cs           # 运行时单例 MonoBehaviour
│   ├── AIBridgeRuntimeData.cs       # 运行时数据类
│   └── IAIBridgeHandler.cs          # 扩展接口
└── Tools~/
    ├── CLI/
    │   └── AIBridgeCLI.exe          # 命令行工具
    ├── AIBridgeCLI/                 # CLI 源代码
    └── Exchange/
        ├── commands/                # 命令文件写入此处
        ├── results/                 # 结果文件返回此处
        └── screenshots/             # 截图保存此处
```

## 使用方法

### 编辑器模式

AI Bridge 在 Unity Editor 打开时自动启动。命令从 `AIBridgeCache/commands/` 目录处理。

#### 菜单项
- `AIBridge/Process Commands Now` - 立即处理待处理的命令
- `AIBridge/Open Bridge Directory` - 打开当前桥接缓存目录
- `AIBridge/Toggle Debug Logging` - 启用/关闭详细桥接日志

### CLI 工具

CLI 工具（`AIBridgeCLI.exe`）提供命令行接口用于发送命令。

```bash
# 显示帮助
AIBridgeCLI --help

# 发送日志消息
AIBridgeCLI editor log --message "Hello from AI!"

# 创建 GameObject
AIBridgeCLI gameobject create --name "MyCube" --primitiveType Cube

# 一次性修改 GameObject 状态
AIBridgeCLI gameobject set_state --path "Player" --active true --layer Default --tag Player --newName "Hero"

# 设置 Transform 位置
AIBridgeCLI transform set_position --path "MyCube" --x 1 --y 2 --z 3

# 一次性修改位置/旋转/缩放
AIBridgeCLI transform set --path "Player" --x 1 --y 2 --z 3 --rotY 180 --uniformScale 1.2

# 调整同级顺序
AIBridgeCLI transform set_sibling_index --path "HUD/Menu" --index 0

# 朝向另一个物体
AIBridgeCLI transform look_at --path "Main Camera" --targetPath "Player"

# 确保组件存在并启用/禁用
AIBridgeCLI inspector ensure_component --path "Main Camera" --typeName AudioListener
AIBridgeCLI inspector set_component_enabled --path "Main Camera" --componentName AudioListener --enabled true

# 一次性设置多个序列化属性
AIBridgeCLI inspector set_properties --path "Main Camera" --componentName Camera --json '{"properties":{"m_FieldOfView":70}}'

# 获取场景层级
AIBridgeCLI scene get_hierarchy

# 快速连通性检查
AIBridgeCLI editor ping --raw

# 列出当前已加载场景
AIBridgeCLI scene get_loaded --raw

# 通过资源路径查询 GUID
AIBridgeCLI asset get_guid --assetPath "Assets/Prefabs/Player.prefab" --raw

# 按名字、类型、名字+类型精确解析资源
AIBridgeCLI asset resolve --name "SpriteShadow" --typeName Material --requireSingle true --raw
AIBridgeCLI asset resolve --typeName ScriptableObject --searchInFolders "Assets/Data" --maxResults 20 --raw

# 先搜索，再把结果用于 Inspector / UI 图片引用赋值
AIBridgeCLI inspector set_property --path "SomeObject" --componentName "SomeComponent" --propertyName "icon" --valueAssetPath "Assets/UI/Icons/MyIcon.png" --raw
AIBridgeCLI ugui set_image --path "HUD/Icon" --spriteAssetPath "Assets/UI/Icons/MyIcon.png" --raw

# 检查资源是否存在，并执行复制/移动/删除
AIBridgeCLI asset exists --assetPath "Assets/Scenes/Launch.unity" --raw
AIBridgeCLI asset copy --assetPath "Assets/Scenes/TestScene.unity" --destinationAssetPath "Assets/Scenes/TestScene_Copy.unity" --raw
AIBridgeCLI asset move --assetPath "Assets/Scenes/TestScene_Copy.unity" --destinationAssetPath "Assets/Scenes/TestScene_Moved.unity" --raw
AIBridgeCLI asset delete --assetPath "Assets/Scenes/TestScene_Moved.unity" --raw

# 汇总或清空 Unity 控制台日志
AIBridgeCLI get_logs summary --raw
AIBridgeCLI get_logs clear --raw

# 场景生命周期辅助命令
AIBridgeCLI scene set_active --sceneName "Launch" --raw
AIBridgeCLI scene save_all --raw
AIBridgeCLI scene unload --sceneName "TestScene" --raw

# 场景 QA 与 checkpoint
AIBridgeCLI scene validate --profile basic --raw
AIBridgeCLI scene find_missing_scripts --raw
AIBridgeCLI scene checkpoint_create --scenePath "Assets/Scenes/Launch.unity" --name pre_change --raw
AIBridgeCLI scene checkpoint_list --scenePath "Assets/Scenes/Launch.unity" --raw
AIBridgeCLI scene checkpoint_diff --scenePath "Assets/Scenes/Launch.unity" --checkpointId <id> --againstCurrent true --raw
AIBridgeCLI scene checkpoint_restore --scenePath "Assets/Scenes/Launch.unity" --checkpointId <id> --dryRun true --raw

# 项目元数据查询
AIBridgeCLI project get_project_info --raw
AIBridgeCLI project get_build_settings --raw
AIBridgeCLI project get_packages --raw
AIBridgeCLI project get_player_settings --raw
AIBridgeCLI project get_quality_settings --raw
AIBridgeCLI project get_physics_settings --raw
AIBridgeCLI project get_audio_settings --raw

# 材质与 Shader 辅助命令
AIBridgeCLI material get_materials --path "Environment/Floor" --raw
AIBridgeCLI material get_properties --materialAssetPath "Assets/Materials/Floor.mat" --propertyName "_BaseColor" --includeValues false --maxProperties 8 --raw
AIBridgeCLI material set_shader --materialAssetPath "Assets/Materials/Floor.mat" --shaderName "Universal Render Pipeline/Lit" --raw
AIBridgeCLI material set_property --materialAssetPath "Assets/Materials/Floor.mat" --propertyName "_BaseColor" --colorHex "#FFAA33FF" --raw

# UGUI 拼装辅助命令
AIBridgeCLI ugui create_canvas --name "HUD" --raw
AIBridgeCLI ugui create_element --kind button --name "PlayButton" --parentPath "HUD" --text "Play" --raw
AIBridgeCLI ugui create_template --template modal --name "SettingsModal" --parentPath "HUD" --text "Settings" --raw
AIBridgeCLI ugui create_screen --name "InventoryScreen" --parentPath "HUD" --text "Inventory" --raw
AIBridgeCLI ugui set_text --path "HUD/PlayButton/Label" --text "Start Game" --fontSize 24 --raw
AIBridgeCLI ugui set_rect --path "HUD/PlayButton" --anchoredX 0 --anchoredY -40 --width 220 --height 48 --raw
AIBridgeCLI ugui set_layout --path "HUD" --layout vertical --spacing 12 --raw

# 查询 Unity 侧命令目录
AIBridgeCLI help prefab
AIBridgeCLI help --query asset
AIBridgeCLI help --category project
AIBridgeCLI help ugui
AIBridgeCLI help material

# Prefab QA 与 checkpoint
AIBridgeCLI prefab validate --prefabPath "Assets/Prefabs/Player.prefab" --profile basic --raw
AIBridgeCLI prefab find_broken_instances --prefabPath "Assets/Prefabs/Player.prefab" --raw
AIBridgeCLI prefab checkpoint_create --prefabPath "Assets/Prefabs/Player.prefab" --name pre_change --raw
AIBridgeCLI prefab checkpoint_list --prefabPath "Assets/Prefabs/Player.prefab" --raw
AIBridgeCLI prefab checkpoint_diff --prefabPath "Assets/Prefabs/Player.prefab" --checkpointId <id> --againstCurrent true --raw
AIBridgeCLI prefab checkpoint_restore --prefabPath "Assets/Prefabs/Player.prefab" --checkpointId <id> --dryRun true --raw

# Batch 便利入口
AIBridgeCLI batch from_lines --file "commands.txt" --raw
AIBridgeCLI batch checkpointed --scope scene --scenePath "Assets/Scenes/Launch.unity" --file "commands.txt" --name auto_batch --raw

# 获取 Prefab 层级结构
AIBridgeCLI prefab get_hierarchy --prefabPath "Assets/Prefabs/Player.prefab"

# 捕获截图
AIBridgeCLI screenshot game

# 录制 GIF
AIBridgeCLI screenshot gif --frameCount 60 --fps 20

# 延迟开始录制 GIF
AIBridgeCLI screenshot gif --frameCount 60 --fps 20 --startDelay 0.5
```

### 可用命令

| 命令 | 描述 |
|------|------|
| `editor` | 编辑器操作（日志、撤销、重做、播放模式等） |
| `compile` | 编译操作（unity、dotnet） |
| `gameobject` | GameObject 操作（创建、销毁、查找等） |
| `transform` | Transform 操作（位置、旋转、缩放、父级） |
| `inspector` | Component/Inspector 操作 |
| `material` | 材质与 Shader 操作 |
| `ugui` | UGUI 搭建与布局操作 |
| `selection` | 选择操作 |
| `scene` | 场景操作（加载、保存、层级、已加载场景查看） |
| `prefab` | 预制体操作（实例化、信息查看、保存、解包） |
| `asset` | AssetDatabase 操作，包含路径/GUID 查询 |
| `project` | 项目元数据与设置查询 |
| `menu_item` | 调用 Unity 菜单项 |
| `get_logs` | 获取、汇总、清空 Unity 控制台日志 |
| `batch` | 执行多个命令 |
| `screenshot` | 捕获截图和 GIF 录制 |
| `help` | 查询 Unity 侧命令目录 |
| `focus` | 将 Unity Editor 置于前台（仅 CLI） |

### 运行时扩展

若需运行时（Play 模式）支持，在场景中添加 `AIBridgeRuntime` 组件：

```csharp
// 方式 1：通过代码添加
if (AIBridgeRuntime.Instance == null)
{
    var go = new GameObject("AIBridgeRuntime");
    go.AddComponent<AIBridgeRuntime>();
}

// 方式 2：通过 Inspector 添加
// 创建空 GameObject 并添加 AIBridgeRuntime 组件
```

#### 实现自定义处理器

```csharp
using AIBridge.Runtime;

public class MyCustomHandler : IAIBridgeHandler
{
    public string[] SupportedActions => new[] { "my_action", "another_action" };

    public AIBridgeRuntimeCommandResult HandleCommand(AIBridgeRuntimeCommand command)
    {
        switch (command.Action)
        {
            case "my_action":
                // 处理命令
                return AIBridgeRuntimeCommandResult.FromSuccess(command.Id, new { result = "success" });

            case "another_action":
                // 处理另一个命令
                return AIBridgeRuntimeCommandResult.FromSuccess(command.Id);

            default:
                return null; // 未处理
        }
    }
}

// 注册处理器
AIBridgeRuntime.Instance.RegisterHandler(new MyCustomHandler());
```

## 命令协议

命令是放置在 `AIBridgeCache/commands/` 中的 JSON 文件：

```json
{
    "id": "cmd_123456789",
    "type": "gameobject",
    "params": {
        "action": "create",
        "name": "MyCube",
        "primitiveType": "Cube"
    }
}
```

结果返回在 `AIBridgeCache/results/` 中：

```json
{
    "id": "cmd_123456789",
    "success": true,
    "data": {
        "name": "MyCube",
        "instanceId": 12345,
        "path": "MyCube"
    },
    "executionTime": 15
}
```

## 许可证

MIT License

## 贡献

欢迎贡献！请随时提交 Pull Request。
