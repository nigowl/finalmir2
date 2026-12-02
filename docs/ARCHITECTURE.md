# 模块与数据架构

开发启动见 [MACOS](MACOS.md)，发布与路径配置见 [DEPLOYMENT](DEPLOYMENT.md)，运营操作见 [ADMINISTRATION](ADMINISTRATION.md)。本页只描述模块和数据权威。

## 进程与协议

服务端是 .NET 8 / ASP.NET Core 宿主，内部运行原 C# Mir2 引擎和二进制 TCP 游戏服务，同时提供资源及受保护的管理 HTTP API。一个进程只运行一个玩法版本，不能运行中热换目录。

Godot 4.7.2 .NET 微端负责画面、输入、音效与资源缓存；`Client.Core` 负责不依赖 Godot 的 TCP 生命周期和协议状态归约。客户端显示服务端回执，不另行结算资产或游戏规则。

Blazor Server 管理台经管理 API 操作游戏线程，不直接打开 SQLite。陪玩由宿主监管独立 .NET 执行组件，经同一原 TCP 协议注册、建角和游玩；私有引导协议需要宿主/Shared/组件配套，不能替代原资产回执。

## 模块边界

| 模块 | 责任 |
| --- | --- |
| Game | 原引擎规则、实体、世界/玩家/行会存档格式 |
| Server | 启动、SQLite、资源、Operations/Development/Administration/Companions |
| Shared | 原协议与公共定义、管理契约、`Hosting/ProjectPaths` |
| Resources | 原地图/素材解析、帧与动画定义 |
| Client.Core | 串行连接、分帧、会话隔离和回执归约 |
| Client | Godot 界面、渲染、输入和有界缓存 |
| Admin | MudBlazor 界面与管理 API 客户端 |
| Companion | 原 TCP 会话与规则执行，不引用服务端引擎 |

`Shared`、`Resources` 和 `Client.Core` 不引用 Godot 界面或服务端宿主。公共协议和路径规则只维护一份。

## 玩法版本与持久化

`ProjectPaths` 统一解析所选版本的 `assets/world/runtime/import`。相对配置以程序目录为基准；玩法目录、程序 `VERSION`、资源哈希和协议修订分别表达不同含义。

- `assets` 是地图、Lib、声音的统一来源，客户端按资源版本和 SHA-256 缓存。
- `world` 保存配置、NPC/任务/配方/掉落等文本、汉化与原引擎工作目录。
- `runtime/mir2.sqlite3` 以快照保存原世界定义、账号/英雄、行会等二进制存档，以及版本内管理设置与陪玩资料。
- `runtime` 还保存管理密钥、备份、缓存与暂存；`import` 只用于首次导入和追溯，不能在已有库启动时覆盖维护后的世界。

版本根独占锁阻止两个服务端写同一版本。切换先保存停服、改两端配置再重启。完整复制保留玩家与密钥；[清档导出](VERSION_EXPORT.md) 从停止的版本生成新的模板库，且不携带 `import`，避免旧玩家复活。

## 修改和恢复边界

管理命令通过 `GameRuntime.Invoke` 进入游戏线程；持久化修改沿用 Changes、读取版本检查、备份和事务，失败恢复内存与持久数据。已开始的提交不因浏览器取消而脱离恢复流程。

账户与行会的跨边界资产同事务保存。交易托管恢复须在行会载入后进行，不能覆盖已载入归属。当前仍是整体周期存档，不承诺逐笔即时落盘或任意断电零丢失。自定义存档升级和回退需配套完整备份，见 [装备品质](EQUIPMENT_QUALITY.md) 与 [部署](DEPLOYMENT.md)。

资源更新沿用暂存、读取排空、保存/安全重启、备份替换、清单更新和失败恢复；受保护 API 保留，管理界面不提供旧暂存/发布入口。地图缩略图缓存可重建，源 map/Lib 和 SQLite 不因此修改。

## 身份与权限

管理端保持密钥、Cookie、防伪、Host 与版本校验。复制版本即使密钥相同，目录身份不同也不能互相操作。默认监听本机；外网绑定必须显式配置。游戏输入继续验证原权限、目标、距离、会话、资产编号和容量，不能用 UI 或陪玩规划替代。

验证范围与当前未覆盖项见 [测试说明](../Tests/README.md)、[客户端对照](CLIENT_PARITY.md) 和各专题文档。
