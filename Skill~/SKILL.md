---
name: aibridge-unity-orchestrator
description: 面向 AIBridge 源码开发与本地 Unity 联调的编排型 skill。用于通过 AIBridgeCLI 操作 Unity Editor，完成 editor、scene、prefab stage、gameobject、inspector、command 工作流，特别适合对象定位、等待链路、查询排障、Inspector 对象引用赋值，以及异步 compile/status/wait/tail 协作。
---

# AIBridge Unity Orchestrator

## 何时使用

当需要通过 AIBridge 自动编排 Unity Editor 时启用本 skill，尤其适用于：

- 查询编辑器上下文、当前场景、Prefab Stage、选择集
- 在场景、Prefab Stage、DDOL 作用域里查找对象
- 处理 `includeInactive`、`includePrefabStage`、`scenePath`、`globalId` 这类定位问题
- 等待 Play Mode、场景加载、Prefab Stage 打开完成
- 用 Inspector 读取组件属性或给 `ObjectReference` 字段赋值
- 调用 `compile unity --no-wait`，再用 `command status/wait/tail` 跟踪异步结果

不要把它当成完整 CLI 手册。它的目标是让 agent 按固定顺序稳定完成操作和排障。

## 默认约定

### 默认入口

开发态优先使用仓库内 CLI：

```powershell
dotnet D:\Git\GitHub\AIBridge\Tools~\CLI\win-x64\AIBridgeCLI.dll <type> <action> ... --raw
```

如果 skill 已被安装到 Unity 项目里，回退到项目缓存 CLI：

```powershell
& "D:\Project\Unity\<Project>\AIBridgeCache\CLI\AIBridgeCLI.exe" <type> <action> ... --raw
```

### 工作目录

- 始终把 Unity 项目根目录作为 `workdir`
- 默认加 `--raw`
- 长操作默认显式传 `--timeout 30000` 或更高
- Windows 下优先 `dotnet ...AIBridgeCLI.dll`
  - 如果 `AIBridgeCLI.exe` 被占用或版本可疑，不要继续用旧 exe 试错

## 标准工作流

### 1. 先拿上下文，不要盲操作

第一步优先：

```powershell
dotnet ...AIBridgeCLI.dll editor get_context --raw
dotnet ...AIBridgeCLI.dll editor get_state --raw
```

用它确认：

- `activeScene`
- `loadedScenes`
- `prefabStage.isOpen`
- `selection.scopeKind`
- `selection.scopePath`
- `selection.hierarchyPath`
- `isPlaying / isPaused / isCompiling`

### 2. 对象定位优先级

精确操作时按这个顺序：

1. `globalId`
2. `pathEquals` 或命令自带 `path`
3. `scenePath`
4. 只有做探索时才用 `pathContains`

不要直接用 `pathContains` 做精确修改，它会把整棵子树一起带出来。

推荐：

```powershell
dotnet ...AIBridgeCLI.dll gameobject query --globalId "<id>" --raw
dotnet ...AIBridgeCLI.dll gameobject query --pathEquals "Canvas/MainMenu" --includeInactive true --raw
```

### 3. 查不到对象时，不要瞎猜

对象查不到时先补足作用域，再做诊断：

```powershell
dotnet ...AIBridgeCLI.dll gameobject explain_query --globalId "<id>" --includePrefabStage true --raw
dotnet ...AIBridgeCLI.dll gameobject resolver_diagnostics --includePrefabStage true --raw
```

重点看：

- `counts.afterGlobalId`
- `counts.finalMatches`
- `scopeKind`
- `prefabStage.isOpen`
- `prefabStage.assetPath`

如果对象在 inactive 父节点下，补 `--includeInactive true`。  
如果对象在 Prefab Stage，补 `--includePrefabStage true`。  
如果是多场景或限定场景操作，补 `--scenePath "Assets/Scenes/xxx.unity"`。

### 4. 涉及 Prefab Stage 时走显式工作流

不要再靠 GUI 兜底进入 Stage。统一使用：

```powershell
dotnet ...AIBridgeCLI.dll prefab open_stage --prefabPath "Assets/Path/To.prefab" --raw
dotnet ...AIBridgeCLI.dll prefab_stage wait_opened --prefabPath "Assets/Path/To.prefab" --raw
dotnet ...AIBridgeCLI.dll prefab_stage get_state --raw
```

完成后关闭：

```powershell
dotnet ...AIBridgeCLI.dll prefab close_stage --raw
```

`prefab open_stage/get_stage_state/close_stage` 和 `prefab_stage open/get_state/close` 都可用，优先用语义更清晰的一组即可。

### 5. 涉及时序时优先 wait，不要手搓轮询

```powershell
dotnet ...AIBridgeCLI.dll editor wait --playmode false --raw
dotnet ...AIBridgeCLI.dll scene wait_loaded --scenePath "Assets/Scenes/Launch.unity" --raw
dotnet ...AIBridgeCLI.dll prefab_stage wait_opened --prefabPath "Assets/Libraries/Actor/Window/Menu/MainMenu.prefab" --raw
```

成功时重点看：

- `phase: wait_satisfied`
- `elapsedMs`
- 对应 `state.*`

### 6. Inspector 引用赋值默认规则

普通标量字段继续用 `--value`。  
`ObjectReference` 字段按下面顺序：

1. 场景对象、Prefab Stage 对象优先 `--valueGlobalId`
2. 资产引用优先 `--valueAssetPath`
3. 目标字段期望组件时，补 `--valueComponentName` 或 `--valueComponentIndex`
4. 清空引用用 `--clearReference true`

示例：

```powershell
dotnet ...AIBridgeCLI.dll inspector set_property --path "Canvas/MainMenu" --componentName "MainMenu" --propertyName "canvasGroup" --valueGlobalId "<scene MainMenu globalId>" --valueComponentName "CanvasGroup" --raw

dotnet ...AIBridgeCLI.dll inspector set_property --path "Canvas/MainMenu/Up/Img" --componentName "Image" --propertyName "m_Sprite" --valueAssetPath "Assets/Libraries/Actor/Test/菜单/菜单1/caidan1-bt.png" --raw
```

先用下面命令确认字段名和组件：

```powershell
dotnet ...AIBridgeCLI.dll inspector get_components --path "Canvas/MainMenu" --raw
dotnet ...AIBridgeCLI.dll inspector get_properties --path "Canvas/MainMenu" --componentName "MainMenu" --raw
```

### 7. 编译与异步命令

异步编译优先：

```powershell
dotnet ...AIBridgeCLI.dll compile unity --no-wait --raw
```

拿到真实命令 ID 后再跟：

```powershell
dotnet ...AIBridgeCLI.dll command status --id "<cmdId>" --raw
dotnet ...AIBridgeCLI.dll command wait --id "<cmdId>" --timeout 120000 --raw
dotnet ...AIBridgeCLI.dll command tail --id "<cmdId>" --raw
```

需要观察命令链路时，优先看：

- `status`
- `phase`
- `lastHeartbeatUtc`
- `lastMessage`

## 已验证能力

本 skill 只默认依赖这次会话中已实机验证通过的能力：

- `editor get_state`
- `editor get_context`
- `editor play / stop`
- `editor wait`
- `scene get_active`
- `scene get_hierarchy`
- `scene load`
- `scene wait_loaded`
- `gameobject find / query`
- `gameobject explain_query`
- `gameobject resolver_diagnostics`
- `selection set / get / clear`
- `inspector get_components`
- `inspector get_properties`
- `inspector set_property`
- `prefab get_info`
- `prefab get_hierarchy`
- `prefab open_stage / close_stage / get_stage_state`
- `prefab_stage open / close / get_state / wait_opened`
- `command status / wait / tail`
- `compile unity --no-wait`

## 排障顺序

### 对象查不到

按顺序检查：

1. 是否缺 `--includeInactive true`
2. 是否缺 `--includePrefabStage true`
3. 是否缺 `--scenePath`
4. `globalId` 是否来自当前作用域
5. 用 `explain_query` 和 `resolver_diagnostics`

### 命令超时

- 默认 5 秒通常偏短
- 先升到 `--timeout 30000`
- 对编译或长等待直接给更高超时

### CLI 结果与源码不一致

- 优先确认自己跑的是哪条 CLI 路径
- 源码开发时优先 `dotnet D:\Git\GitHub\AIBridge\Tools~\CLI\win-x64\AIBridgeCLI.dll`
- 不要只比较 `AIBridgeCLI.exe` 哈希，exe 可能只是 apphost 壳

### Stage/场景状态混乱

优先重新取：

```powershell
dotnet ...AIBridgeCLI.dll editor get_context --raw
dotnet ...AIBridgeCLI.dll selection get --raw
dotnet ...AIBridgeCLI.dll prefab_stage get_state --raw
```

再决定是否切场景、开关 Stage、清理选择集。
