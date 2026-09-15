# EplanAutoDraw

与 RobotX、PPCPro 并列开发的 EPLAN 自动出图工具，当前处于最小路径阶段。

## 当前状态

- Excel 配置模板导出与解析：已完成。
- 页名语法展开：已完成，支持 `1-4`、`1,3,5`、`F01 + L01-L03 + 1,2` 组合。
- 宏检查、生成页、开始创建三按钮流程：已完成。
- 真实 EPLAN API 适配器：已接入 EPLAN Electric P8 2.9（本机 2.9.4），通过 .NET Framework 桥接进程调用官方 API。
- Excel 层：当前为内置零依赖 xlsx 读写，避免离线环境无法拉取 NPOI；后续可切换回 NPOI。
- 安全可靠：已加入执行前预检、文件级备份、工具生成页标记与重复执行清理、运行清单。

## 工程结构

```text
EplanAutoDraw.sln
src/
  EplanAutoDraw.Core/     领域模型、页语法解析
  EplanAutoDraw.Excel/    xlsx 读写、配置模板、错误标红
  EplanAutoDraw.Eplan/    EPLAN 适配接口、模拟适配器、真实 EPLAN 适配器
  EplanAutoDraw.Engine/   宏检查、生成页、开始创建工作流
  EplanAutoDraw.App/      WPF 桌面界面
tests/
  EplanAutoDraw.SelfCheck/ 最小链路自检
```

## 构建与运行

```powershell
cd D:\EplanAutoDraw
dotnet build EplanAutoDraw.sln --no-restore
dotnet run --project tests/EplanAutoDraw.SelfCheck --no-restore
dotnet run --project src/EplanAutoDraw.App --no-restore
```

当前机器 NuGet 源不可用时使用 `--no-restore`；后续接入 NPOI、xUnit 等包后，需在联网环境执行一次 `dotnet restore`。

EPLAN 安装路径通过环境变量 `EPLAN_BIN_DIR`（Platform Bin）和 `EPLAN_VARIANT_BIN_DIR`（Electric P8 Bin）覆盖，缺省为 `D:\Eplan\Program Files\EPLAN\Platform\2.9.4\Bin` 与 `D:\Eplan\Program Files\EPLAN\Electric P8\2.9.4\Bin`。

CI 或不安装 EPLAN 的机器可使用：

```powershell
dotnet build EplanAutoDraw.sln -p:SkipEplanBridge=true
dotnet run --project tests/EplanAutoDraw.SelfCheck --no-build --no-restore
```

桌面程序默认连接 EPLAN 项目 `C:\Users\Public\EPLAN\Data\项目\Company name\Eplan_Test.elk`，可在界面中修改。

## 完整出图

1. 关闭 EPLAN。
2. 选择配置文件、宏库目录和 EPLAN 项目。
3. 点击 `开始创建`。

程序会先做宏检查，然后备份 `.elk` + `.edb` 到 `D:\EplanAutoDraw\backups`，清理上一次工具生成页，再生成缺失页并插入宏。未标记的手工页不会被自动删除；勾选“允许写入已存在页”后才会向这些页面插入宏。

## 人工测试

见 [人工测试流程.md](人工测试流程.md)。

EPLAN 环境问题、锁冲突、卡死等已踩过的坑，见 [EPLAN排障手册.md](EPLAN排障手册.md)。
