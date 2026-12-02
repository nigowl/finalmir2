# 导出清档玩法版本

根目录 `export-version.sh` 把一个已停止的玩法版本导出为新部署模板，ZIP每卷 **1GiB（1,073,741,824字节）**。它不发布程序、不递增根 `VERSION`，也不删除或改写源版本的数据库和文件。

## 使用

需要 .NET SDK（可构建.NET8）、rsync 和支持分卷/ZIP64的 Info-ZIP `zip`；校验使用系统 `unzip`。macOS 已带 zip/unzip；Linux 可安装相应包。

先在管理台保存并正常停止源服务端宿主，确认进程已退出。只停止游戏引擎而保留宿主仍会持有版本锁，不能导出。脚本不会替你停止正式实例。

```bash
# 列出 data/versions 下的版本，输入编号
./export-version.sh

# 指定版本名，输出至 build/exports/<版本>-<时间>
./export-version.sh default

# 指定源版本目录和新的输出目录
./export-version.sh /devdata/finalmir2/data /devdata/exports/new-template
./export-version.sh default build/exports/default-template
```

输出目录必须尚不存在且位于源版本之外。版本根、运行库及参与复制的目录不接受符号链接；正式版本必须完整自包含。取消 `MIR2_RUNTIME_ROOT` 后再使用，避免导出另一运行库。源目录须已完成资源导入，且具有 `runtime/mir2.sqlite3` 和 `world/Configs/Setup.ini`。

构建在临时源码副本中进行，避免覆盖正在运行的开发程序集。导出期间持有与服务端相同的 `.server.lock`，该锁文件可能在首次导出时创建；数据库只读打开并检查完整性。失败清理临时输出，已有导出目录不被覆盖。

## 保留与清除

| 保留的玩法内容 | 清除的运营内容 |
| --- | --- |
| 原世界地图/物品/怪物/NPC/任务/技能/攻城定义 | 账号、角色、英雄、资产、拍卖、邮件和个人进度 |
| 物品价格、商城及套装配置快照 | 行会/领地/攻城归属、旧商人物品及每日运行状态 |
| `assets/maps/*.map`、`libraries/*.Lib`、`sounds`中的WAV/MP3/LST，含子目录 | 陪玩档案、账号凭据、模型/密钥、用量、计划及历史 |
| `world/Configs`的INI、`Localization`的JSON | 原管理密钥、Cookie、日志、缓存、暂存、备份和历史快照 |
| NPC/SystemScripts/Quests/Recipe/Drops/Routes/Events中的TXT，公告/登录/滚动公告 | 封禁名单、禁用姓名；NameLists/Values保留TXT文件结构但清空内容 |

仅从明确允许的快照创建全新 SQLite，不复制旧库再删除行，避免已删除页面、`previous_snapshots`、WAL或备份残留个人资料。世界定义由原引擎校验，保留其二进制前缀，仅移除启动时按地图重建的领地运行归属。当前支持世界基础格式117与程序已知的自定义版本；未知格式或尾部拒绝导出，不猜测转换。

不携带 `import`，避免旧账号在首次启动被重新导入。资源导入完成标记重新生成，资源清单在新服务器启动时重建。旧 GM 聊天口令替换为随机新口令；网络地址回到本机，原额外 HTTP 服务关闭。管理端密钥由新部署首次启动生成。

自定义脚本、公告与配置正文作为玩法内容保留，不能自动识别作者人工写入其中的秘密；分享前仍需检查。预置名单/变量内容会被清除，依赖这些内容的自定义剧情需要重新配置。本导出是清档模板，不能用于恢复旧玩家存档。

## 解压与部署

小于1GiB时只有 `version.zip`，超过后生成 `version.z01`、`version.z02`……及 `version.zip`。保留所有卷同目录，从 `version.zip` 用支持分卷ZIP的工具解压。系统 unzip 若不支持直接解分卷，先合并：

```bash
zip -s 0 /path/to/export/version.zip --out /path/to/combined.zip
unzip -t /path/to/combined.zip
unzip /path/to/combined.zip -d /path/to/new-versions
```

导出会自动合并临时ZIP并执行CRC检查，确认全部分卷可读后才公布输出。为此需要容纳源数据副本、分卷压缩包和一份合并校验包的临时空间；正式分卷每卷最大1GiB，最后一卷较小。

压缩包顶层为所选版本目录，附有 `导出说明.txt` 与 `export.json`（配套程序版本、时间、分卷字节数）。完整解压到**新的目录**。本地放到 `data/versions/<目录名>`；Linux固定布局放到 `/devdata/finalmir2/data/versions/<目录名>`，不要覆盖已有玩家版本。两端启动时使用 `--data-version <目录名>`，默认`default`；重新设置独立端口、GM口令和部署权限。操作步骤见 [DEPLOYMENT](DEPLOYMENT.md)。

## 验证

```bash
python3 Tests/Deployment/export.py
# 额外生成超过1GiB的不可压缩测试素材，真实检查分卷及合并CRC
python3 Tests/Deployment/export.py --split
```

测试在独立源码副本构建，使用隔离的原引擎fixture，检查源内容不变、个人数据残留、世界/商城保留、运行锁、路径/格式和失败保护，以及解压后服务器零账号/行会启动、实际TCP与正常保存退出。素材小样不等于完整正式版本的逐项玩法验收。
