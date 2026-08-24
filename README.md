# EplanAutoDraw

与 RobotX、PPCPro 并列开发的 EPLAN 自动出图工具，当前处于最小路径阶段。

## 当前状态

- Excel 配置模板导出与解析：已完成。
- 页名语法展开：已完成，支持 `1-4`、`1,3,5`、`F01 + L01-L03 + 1,2` 组合。
- 宏检查、生成页、开始创建三按钮流程：已完成。
- 真实 EPLAN API 适配器：已接入 EPLAN Electric P8 2.7，通过 .NET Framework 桥接进程调用官方 API。
- Excel 层：当前为内置零依赖 xlsx 读写，避免离线环境无法拉取 NPOI；后续可切换回 NPOI。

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

桌面程序默认连接 EPLAN 项目 `C:\Users\Public\EPLAN\Data\项目\Company name\Eplan_Test.elk`，可在界面中修改。

## 人工测试

见 [人工测试流程.md](人工测试流程.md)。

EPLAN 环境问题、锁冲突、卡死等已踩过的坑，见 [EPLAN排障手册.md](EPLAN排障手册.md)。
