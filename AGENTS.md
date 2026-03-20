# Repository Guidelines

## 功能概览
AI Bridge 是一个基于文件通信的 Unity Editor 桥接包，目标是让 AI 编码助手在不依赖 MCP 长连接的前提下稳定控制 Unity。它支持编辑器日志、刷新、编译、播放控制；GameObject 的创建、查找、重命名、复制与激活切换；Transform、Inspector、Scene、Prefab、AssetDatabase 等常见编辑器操作；截图与 GIF 录制；批量命令执行；以及 Play 模式下通过 `IAIBridgeHandler` 扩展自定义运行时命令。`Skill~/` 和 `Templates~/Rules/` 还提供了面向 Claude/Codex 的规则模板与使用说明。

## 项目结构与模块划分
这是一个 Unity UPM 包。`Editor/` 存放编辑器侧桥接逻辑、命令注册与工具窗口；`Runtime/` 提供 Play 模式扩展接口与运行时处理器；`Tools~/AIBridgeCLI/` 是 .NET 6 CLI 源码；`Tools~/CLI/` 保存各平台已发布二进制；`Templates~/Rules/` 和 `Skill~/` 提供助手规则模板与技能说明。提交 Unity 资源时保留对应 `.meta` 文件。

## 构建、测试与开发命令
在仓库根目录执行：

```powershell
dotnet build Tools~/AIBridgeCLI/AIBridgeCLI.csproj
AIBridgeCLI compile dotnet --raw
```

前者用于本地编译 CLI，第二条用于在 Unity 工程根目录自动探测 `.sln` 并执行外部编译检查。多平台发布流程定义在 `.github/workflows/build-cli.yml`，但日常本地开发通常不需要手动 `publish`。Unity 侧没有单独启动命令，直接把包引入 Unity 2021.3+ 工程中验证。

## 代码风格与命名约定
C# 使用 4 空格缩进和 Allman 大括号风格。类型、方法、属性使用 `PascalCase`，私有字段使用 `_camelCase`，接口使用 `I` 前缀，例如 `IAIBridgeHandler`，常量沿用 `UPPER_SNAKE_CASE`。文件名应与主类型同名。优先保持现有命令式结构，不要为小改动引入额外抽象。

## 测试与验证
仓库当前没有独立的 NUnit、xUnit 或 Unity Test Framework 测试项目。修改 CLI 后至少执行一次 `dotnet build`；修改编辑器命令后，建议在 Unity 中手动验证一个最小闭环，例如：

```powershell
AIBridgeCLI editor log --message "ping"
AIBridgeCLI scene get_hierarchy --raw
```

涉及 Runtime、截图或 GIF 的改动，还应分别在 Edit Mode 和 Play Mode 下验证。

## 提交与 Pull Request 规范
历史提交采用简短的 Conventional Commit 风格，如 `feat: add prefab hierarchy inspection command`、`fix:`、`chore:`。PR 应说明变更范围、影响目录、验证步骤；如果改动 `Editor/Tools`、截图或规则模板，请附必要截图或示例输出。修改 `Tools~/AIBridgeCLI/` 时，说明本次是否只做本地构建，还是需要额外刷新 `Tools~/CLI/` 产物。

## 配置与仓库注意事项
不要提交 `obj/` 等临时构建产物。`Tools~/CLI/` 中的二进制为已跟踪文件；本地使用只需 `build` 时，不要额外做多平台发布。涉及 Unity 工程通信时，默认交换目录为项目根下的 `AIBridgeCache/`。
