# macOS 运行与操作

部署后的目录布局、版本配置与复制操作见 [发布部署说明](DEPLOYMENT.md)。以下根脚本说明用于开发启动；默认数据为 data/versions/default。

## 环境

- .NET 8 SDK，包含 .NET / ASP.NET Core 8 运行时。
- Godot 4.7.2 .NET（mono）版。脚本查找 PATH 中的 `godot` 或 `/Applications/Godot_mono.app/Contents/MacOS/Godot`，其他路径使用 `GODOT_BIN`。
- 管理端的 MudBlazor 包随 .NET 构建恢复；不需要 Node/npm 来运行三端。集成测试另外使用 Python 3。

## 参考数据和迁移

首次运行需要：

```text
data/versions/default/import/
  Crystal Database/
    Server.MirDB
    Configs/
    Envir/
    Maps/
  Crystal Client/
    Data/
    Map/
    Sound/
```

已有本地目录已迁移：`Data/ref` → `data/versions/default/import`，`Data/runtime/server` → `data/versions/default/world`；SQLite 保留在 `data/versions/default/runtime/mir2.sqlite3`。旧预览图和历史本地构建产物保留在导入归档，不是在线资源。

服务端首次生成 `data/versions/default/assets` 并合并地图：服务端同名地图优先，其余客户端独有地图补入。源目录仍保留以便核对；不会再次覆盖当前资源、配置或 SQLite。初始化后，正常运行只依赖 assets、world、runtime，不依赖旧参考目录。

引擎与客户端共用 assets/maps；地图冲突以所选版本的 import-report.json 为准，不分别维护两份在线地图。

完整参考世界加载约 463 张地图，占用数 GB 内存。首次资源导入、内容校验和世界加载需要等待，看到 `Game server ready` 后再登录。

## 三个入口

```bash
./start-server.sh
./start-client.sh
./start-admin.sh
```

服务端和管理端默认选择 `data/versions/default`，也可显式选择同一版本；管理端开发watch可与选择参数并用：

```bash
./start-server.sh --data-version 复古
./start-admin.sh --watch --data-version 复古
```

三个入口均为 Debug/Development；本机管理页免密，发布的 Release 仍使用管理密钥登录。分别在三个终端运行。再次执行同一入口，会构建、确认旧进程归属、正常停止并重启，不需要手动查 PID。只替换同项目和同运行目录的实例；无关进程和其他测试运行目录不受影响。构建失败保留旧实例。服务端 TERM 会保存，等待超过 60 秒才强杀。

默认游戏 TCP 7000、HTTP 资源/管理 API 5080、管理台 5081。管理台默认地址为 `http://127.0.0.1:5081`；start-*.sh 的 Debug/Development 本机免密，Release 输入 `data/versions/default/runtime/admin.key` 中的密钥登录。该文件和运行目录限当前用户访问；不要提交管理密钥到 Git。

```bash
# 从系统 /Data/ref 导入，但运行数据仍统一写入项目 data
MIR2_IMPORT_ROOT=/Data/ref ./start-server.sh

# 一套独立的数据目录与端口，三个入口应使用相同的数据/运行目录
MIR2_DATA_ROOT=/absolute/path/to/data MIR2_GAME_PORT=17000 MIR2_RESOURCE_PORT=15080 ./start-server.sh
MIR2_DATA_ROOT=/absolute/path/to/data MIR2_SERVER=http://127.0.0.1:15080 ./start-client.sh
MIR2_DATA_ROOT=/absolute/path/to/data MIR2_SERVER=http://127.0.0.1:15080 MIR2_ADMIN_PORT=15081 ./start-admin.sh

# 客户端 Godot 参数；-- 之后是游戏用户参数
./start-client.sh -- --server=http://127.0.0.1:5080
```

`MIR2_RUNTIME_ROOT` 可单独指定 SQLite、密钥、备份和进程记录位置；三个入口需保持一致。`MIR2_ADMIN_KEY` 可替代自动密钥文件，允许任意非空长度，后端和管理台需使用同一值；未配置时仍自动生成随机密钥。`MIR2_BIND_ADDRESS` 可改变游戏/资源监听 IP；管理 UI 默认仅监听本机，经授权可用 `MIR2_ADMIN_BIND_ADDRESS` 显式对外绑定。

## 微端缓存与资源更新

Godot 客户端内置启动界面帧和音效，不包含完整游戏 `.Lib`、地图或声音目录，使用原素材编号、地图解析器和动画帧。它从 HTTP 清单取得游戏端口和资源版本，直接走原二进制 TCP 游戏协议。

下载并发为 8；响应和本地缓存均校验 SHA-256，网络文件先暂存再原子替换，地图/图片尺寸和下载长度有边界检查。默认缓存为 Godot `user://cache`，本机为 `~/Library/Application Support/CrystalMir2/cache`，可用 `MIR2_CLIENT_CACHE` 指定。缓存只是副本，不应在客户端修改素材。

资源管理页用于浏览、下载和重新生成缩略图，旧暂存/发布界面已移除。资源修改的受保护 API 仍保留备份、排空读取、安全重启和失败恢复；不要直接覆盖正在读取的在线资源。

## 游玩操作

- 登录页注册、登录；选角页按版本开放情况创建五职业角色并进入游戏。
- 左键地面绕障行走，远处右键先走再跑，近处（两格内）右键原地转身；左键怪物接近自动近战，Shift+左键/空格指定方向攻击。
- 左键地上物品走过去拾取，G 拾取脚下物品；左键尸体采集。
- I 打开背包；双击使用/穿戴，拖动换格，数字 1–6 使用快捷栏。C 打开角色，点击装备卸下。
- K 打开技能；绑定 F1–F12，保留原 Shift+F1–F8，绑定随角色保存。底部6格物品/12格技能统一32×32，点击技能格施放并显示冷却遮罩/秒数，随聊天拖高同步上移。
- 游戏菜单“攻击模式”二级菜单提供和平、组队、行会、夫妻、师徒、敌对行会、红名与灰名、全体；配套服务端确认选中和实际保护，旧服务端未声明支持时禁用新增模式。
- 左键 NPC 对话，链接进入商店、仓库等原脚本页面；购买、双击出售一件，修理页点击装备修理。
- Q 打开任务日志；NPC 的“任务”按钮接交任务。任选奖励必须先选一项；放弃任务需确认。背包中的“材料物品”入口打开独立材料栏。
- 仓库首次设密、每次重新解锁，可修改密码。双击背包存入，双击仓库取回，拖动跨窗存取/交换；同账号角色共享。扩展仓库沿用原服租期，`@ADDSTORAGE` 沿用原服开通命令。
- P 打开原版组队面板：开关组队、邀请/拒绝、队长移除成员；悬停成员看地图，`!!内容` 发队聊。关闭组队会退出当前队伍，队长离队后由原引擎维护队伍。
- T 打开原版交易双面板；先允许邀请，双方相邻并近处右键转身面对对方。双击背包/拖到报价栏放入物品，双击报价/拖回背包取回，点击己方金币追加；核对报价后双方确认。报价变化会撤销双方确认，Esc/关闭或掉线取消并退回。背包满/负重超限的退回物品及超过金币上限的退款进入原邮件系统（附件提取仍按邮局流程）。
- H 打开原版行会面板：允许邀请、同意/拒绝、公告和成员、职位调整、招收/移除、离会；有权限时可编辑公告、职位名称及八项权限，`!~内容` 发会聊。公告编辑时离开页签/关闭会保护草稿，收到其他成员的新公告后须放弃草稿并读取最新内容。离会仍受会长/战争规则约束。
- Enter 聊天；Esc 停止目标操作、关闭 NPC/任务/仓库。HUD 菜单支持拾取、回城复活、选角和退出。

账号 3–15 位、密码 5–15 位，均为英文字母或数字；角色名 3–15 位中文、字母、数字或下划线。过快重新连接时有原服同 IP 间隔限制，等待约 5 秒再连接。

管理操作统一见 [ADMINISTRATION](ADMINISTRATION.md)，脚本/系统设置的生效与备份边界见对应专题。验证入口统一见 [tests](../Tests/README.md)；构建请使用独立源码副本，避免覆盖正在运行的开发程序集。已完成的原生回归不代表长期多人稳定性或所有平台实机通过。
