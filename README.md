# FinalMir2

传奇 Mir2 原 C# 游戏引擎、SQLite 存档、Godot .NET 微端，以及 Blazor Server + MudBlazor 管理台。游戏仍使用原二进制 TCP 协议，地图和场景素材由服务端提供，客户端按需校验缓存。

## 启动与发布

开发机需要 .NET 8 SDK/运行时和 Godot 4.7.2 .NET；首次运行还需导入原始资料或解压配套玩法版本。分别在三个终端运行：

```bash
./start-server.sh
./start-admin.sh
./start-client.sh
```

默认游戏 TCP 7000、资源/管理 API 5080、管理台 5081。开发入口使用 Debug/Development，本机管理免密；发布程序需要密钥登录。启动、导入、游玩操作见 [macOS 开发指南](docs/MACOS.md)，管理热更新见 [开发模式](docs/ADMIN_DEVELOPMENT.md)。

本地开发和发布后的服务端/管理端都可选玩法目录，默认 `default`：

```bash
./start-server.sh --data-version default
./start-admin.sh --data-version default
./build/server/start.sh --data-version default
./build/admin/start.sh --data-version default
```

也可设 `MIR2_VERSION=复古`；两端应选择同一版本。玩法名与程序集 `--version` 是不同参数。部署目录结构和 systemd 共用选择见 [DEPLOYMENT](docs/DEPLOYMENT.md)。

```bash
./publish.sh
# Linux仅发布服务端、管理端及配套陪玩组件
./publish.sh build/linux-x64 --server-only --runtime linux-x64
# 交互选择玩法版本，导出清除账号等运营数据的ZIP模板，每卷1GiB
./export-version.sh
# 也可指定版本和新的输出目录
./export-version.sh default build/exports/default-template
```

`publish.sh` 只生成程序，成功后递增根 `VERSION`；`export-version.sh` 只导出已停止的玩法版本，不递增程序版本，也不修改源数据。二者分别用于程序发布和新部署模板。详见 [部署](docs/DEPLOYMENT.md) 与 [清档导出](docs/VERSION_EXPORT.md)。

## 数据与模块

每个 `data/versions/<版本>` 包含独立的 `assets/world/runtime/import`。玩法定义、账号和行会由该版本 SQLite 保存；脚本、配置、资源和管理密钥均随版本隔离。正常停服后完整复制会保留玩家数据；清档模板导出则移除运营数据。服务端与管理端必须配置同一 `Mir2.VersionDirectory`，版本错配会被拒绝。

| 目录 | 用途 |
| --- | --- |
| src/Game | 原引擎、规则与存档 |
| src/Server | 宿主、SQLite、管理 API、资源与陪玩监管 |
| src/Admin | Blazor 管理台 |
| src/Client、src/Client.Core | Godot 界面与独立 TCP/状态逻辑 |
| src/Shared、src/Resources | 原协议、公共契约、路径及素材解析 |
| src/Companion | 独立原 TCP 陪玩执行组件 |
| scripts、tests | 开发/发布辅助与隔离回归 |
| build、data/versions | 程序输出与版本数据，不纳入 Git |

模块关系与权威边界见 [架构](docs/ARCHITECTURE.md)。旧 Windows 工程保留在 Git 历史，不再属于当前解决方案。

## 功能与验证

微端支持注册改密、五职业选角、原规则战斗、背包/材料栏、NPC/任务、仓库、组队、交易、行会和英雄等流程。具体支持范围和缺口以 [客户端对照](docs/CLIENT_PARITY.md)、[技能](docs/CLIENT_SKILLS.md) 和 [界面](docs/CLIENT_UI.md) 为准，不将入口可见等同全部原版玩法已完成。

管理台提供运行、账号、角色、行会、陪玩、商城、系统设置、地图/NPC/怪物和脚本管理。所有资产和世界修改仍由原引擎执行，见 [管理操作](docs/ADMINISTRATION.md)。陪玩通过原 TCP 游玩，当前能力见 [陪玩运行](docs/COMPANIONS_OPERATIONS.md)，总体设计中的长期目标不等于已经实现。

测试使用独立版本和端口；构建应在独立源码副本执行，避免覆盖正在运行的开发程序。按影响范围选择 [测试入口](Tests/README.md)。整体周期存档尚不保证任意断电时零丢失，客户端发行包尚未完成精简、签名和公证。

完整文档从 [docs 索引](docs/README.md) 开始；后续缺口见 [ROADMAP](docs/ROADMAP.md)。许可见 [LICENSE](LICENSE) 与 [第三方说明](THIRD-PARTY-NOTICES.md)，素材许可须单独核对。
