# EplanAutoDraw EPLAN 排障手册

> 汇总时间：2026-08-24。本文件记录真实 EPLAN Electric P8 2.9 联调过程中遇到并解决的坑，避免后续重复排查。

## 1. 已解决的关键问题

### 1.1 EPLAN 启动报 S336003 / S275030 / S275024

现象：

- 打开 `Eplan_Test` 项目时弹出“启动 EPLAN 时出错。可能是由于可用的存储空间大小不够（至少为 100 MB），或者是文件有错误，或者您未有访问目录的权限”。
- 日志中可看到 `S275030`、`S275024 未找到设置 STATION.SystemError.LogFilePath`、`S336003 启动 EPLAN 时出错`。

曾经误判的排查方向：

- 磁盘空间不足：实际 C 盘仍有约 7 GB。
- 目录权限不足：`Cfg`、`Data\符号\Company name` 均允许写入。
- `.lck` 锁文件残留：清理约 1100 个锁文件后仍报错。
- 缺少 `COMPANY.Basic.AME.xdb`：复制 `COMPANY.Basic.xdb` 改名后仍报错。

真实原因：

EPLAN 的用户/工作站/公司设置库损坏，设置树已经不完整，不是磁盘、权限或项目文件本身的问题。

官方复位命令：

```powershell
& "D:\Eplan\Program Files\EPLAN\Electric P8\2.9.4\Bin\W3u.exe" /Variant:"Electric P8" /NoSplash /Setup:0
```

`/Setup:0` 是 EPLAN 官方参数：把用户、工作站和公司设置恢复为安装默认值，并自动备份原数据库。执行前必须关闭 EPLAN。本机执行后项目可正常打开。

后续注意事项：

- 不要手动改名、删除或复制 `Cfg` 下的设置库作为首选修复手段。
- 如果 EPLAN 再出现同样启动报错，先执行上面的官方复位命令。
- 排障脚本 `work/restore-cfg.ps1`、`work/restore-station-db.ps1` 只用于应急回退，不作为常规流程。

### 1.2 多用户冲突、项目锁残留

现象：

- EPLAN 提示项目正被另一用户使用。
- App 退出或异常退出后，EPLAN 仍打不开项目。

真实原因：

- EPLAN 项目 `xxx.edb` 的各级子数据库会生成 `*.lck` 锁文件；异常结束、桥接进程被强杀时可能残留。
- 残留的 `EplanAutoDraw.Bridge` 进程仍持有项目，造成“多用户冲突”。

已在代码中做的防护：

- `src/EplanAutoDraw.Eplan/EplanApiAdapter.cs`：
  - 启动新桥接前强杀残留 `EplanAutoDraw.Bridge` 进程。
  - `Disconnect` 时递归删除项目 `.edb` 下的 `*.lck`。
  - 强杀失败时用 `taskkill /F /PID` 兜底。
- `src/EplanAutoDraw.Bridge/Program.cs`：
  - 退出时关闭项目、调用 `EplApplication.Exit()`，并递归删除锁文件。
  - 检测到 EPLAN/W3u 已运行时拒绝再次连接，避免双写。

应急命令（只在 EPLAN 已关闭时使用）：

```powershell
Get-Process EplanAutoDraw.Bridge,EPLAN,W3u -ErrorAction SilentlyContinue
Stop-Process -Name EplanAutoDraw.Bridge -Force -ErrorAction SilentlyContinue
& D:\EplanAutoDraw\work\clean-locks-all.ps1
```

注意：EPLAN 正在运行时不要删除锁文件，否则可能破坏正在使用的项目。

### 1.3 连续操作约 8 次后永久卡死

现象：

- 生成页或插入宏数量较多时，App 在约第 8 次操作后无响应。
- 不是异常弹窗，而是 EPLAN API 会话内部卡住。

真实原因：

EPLAN 的 `EplApplication.Init` 单会话不能无限连续执行 API 操作（2.7 实测，2.9 待复测）；实测插入宏累计约 8 次后触发永久死锁。

当前设计：

- `src/EplanAutoDraw.Engine/DrawWorkflow.cs` 中，生成页和插入宏均每 4 次操作执行一次 `Disconnect` + `Connect`。
- 每次重连都是全新会话，同时清理锁文件。

后续注意事项：

- 不要因为“看起来多余”移除批量重连。
- 如果单次任务数量继续增大，优先考虑继续拆分会话，而不是延长单会话等待。

### 1.4 同一页插入多个窗口宏导致卡死

现象：

- 同一页配置多个窗口宏时，插入过程可能弹出编号/宏对话框或直接卡死。

真实原因：

默认的窗口宏插入参数会在 EPLAN 内部触发额外处理，连续插入同一页时不稳定。

当前设计：

- 配置模板每页只放一个窗口宏。
- `src/EplanAutoDraw.Bridge/Program.cs` 中窗口宏使用：
  - `RepresentationType.Graphics`
  - `NumerationMode.Ignore`
- 注意：`NumerationMode.Ignore` 会产生 `CS0618` 过时警告，这是有意的；不要为了消除警告换回默认重载，否则会重新引入卡死问题。

### 1.5 “宏文件不存在”与占位宏

现象：

- 宏检查提示 `宏文件不存在`，即使目录下看似有 `.ema` 文件。

真实原因：

- 用 `New-Item -ItemType File xxx.ema` 创建的只是空文件，不是 EPLAN 能识别的宏文件。
- 宏库目录未设置、设置成不存在路径，或配置表里的宏路径不是绝对路径。

正确做法：

- 使用 EPLAN 自带的真实宏文件，可复制到 `D:\EplanAutoDrawTest\macros`：
  - `C:\Users\Public\EPLAN\Data\宏\Company name`
  - `D:\Eplan\ProgramData\EPLAN\O_Data\Platform Data\2.9.4\Macros\EPLAN`（真实宏样例库，含 ABB/Demo/ESS_Macro 等）
- 宏检查通过只代表文件存在；真正能插入的必须是有效 `.ema` / `.emp` 文件。

### 1.6 沙箱账号无许可证，EplApplication.Init 卡住

现象：

- 在沙箱账号执行 `EplApplication.Init` 时一直卡住。
- 手动命令行启动后也没有正常窗口。

真实原因：

EPLAN API 需要本机已安装、已授权且当前登录用户能正常启动 EPLAN。桥接以 `QuietMode = ShowNoDialogs` 隐藏窗口启动，无许可证时不会弹错，而是静默等待，看起来像卡死。

当前要求：

- 使用真实 EPLAN 模式时，必须在 EPLAN 已授权、可正常启动的 Windows 账号下运行。
- 运行 App 前先关闭 EPLAN 窗口。

### 1.7 “External component has thrown an exception”

现象：

- 连接或生成页时抛出 `External component has thrown an exception`。

真实原因：

- EPLAN 原生 API 面向 .NET Framework（2.7 实测）；直接放进 .NET 8 进程调用时跨运行时/COM 兼容性不可靠。
- 也可能是 EPLAN 尚未完成初始化、许可证不可用或会话已损坏。

当前设计：

- 通过独立 `EplanAutoDraw.Bridge`（.NET Framework）进程调用 EPLAN API。
- App 与桥接之间用标准输入输出 JSON 通信。
- 保留这个架构，不要回到“.NET 8 进程直接引用 EPLAN DLL”的方案。

## 2. 日常使用避坑清单

1. 使用 App 前先关闭 EPLAN。
2. 项目路径填 `Eplan_Test.elk` 的绝对路径。
3. 宏库目录必须真实存在，且宏文件是 EPLAN 可用的 `.ema` / `.emp`。
4. 配置模板保持每页一个窗口宏；需要多个宏时增加页面，而不是在同一页叠加。
5. 生成页/开始创建完成后，再打开 EPLAN 查看；正常情况下锁文件会自动清理。
6. 如果 EPLAN 启动报 S336003 一类错误，执行 `W3u.exe /Variant:"Electric P8" /NoSplash /Setup:0`。
7. 如果仍提示多用户冲突，先确认没有 EPLAN/W3u/Bridge 进程，再清理锁文件。
8. 推荐直接使用 `开始创建`：程序会自动备份到 `D:\EplanAutoDraw\backups`、清理上一次工具生成页，并保留未标记的手工页。
9. 需要回滚时，关闭 EPLAN，把备份目录里的 `.elk` 和 `.edb` 复制回原项目目录覆盖即可。

## 3. 已验证的测试状态

完整链路已通过真实 EPLAN 验证：

```text
TestPagesRemoved
PagesCreated=10
CreateOk
Disconnected
```

重测命令（执行前必须先关闭 EPLAN）：

```powershell
dotnet run --project D:\EplanAutoDraw\work\AdapterProbe\AdapterProbe.csproj --configuration Debug
```
