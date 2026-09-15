using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Engine;
using EplanAutoDraw.Eplan;
using EplanAutoDraw.Excel.Config;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace EplanAutoDraw.App;

public partial class MainWindow : Window
{
    private readonly EplanApiAdapter _adapter = new();
    private readonly ListWorkflowLogger _logger = new();
    private readonly DrawWorkflow _workflow;

    public MainWindow()
    {
        InitializeComponent();
        _workflow = new DrawWorkflow(_adapter, _logger);
        LoadSettings();
        Log(_adapter.IsAvailable
            ? "[就绪] 真实 EPLAN 适配器已启用。"
            : "[警告] 未找到 EPLAN Electric P8 2.9，请先安装 EPLAN。");
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SaveSettings();
        try
        {
            _adapter.Disconnect();
        }
        catch
        {
            // 关闭窗口时尽量释放 EPLAN 项目锁，失败也不阻塞退出。
        }
    }

    private void BtnBrowseConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 Excel 配置",
            Filter = "Excel 配置 (*.xlsx)|*.xlsx"
        };
        if (dialog.ShowDialog(this) == true)
        {
            TxtConfig.Text = dialog.FileName;
        }
    }

    private void BtnBrowseMacroRoot_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.FolderBrowserDialog();
        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
        {
            TxtMacroRoot.Text = dialog.SelectedPath;
        }
    }

    private void BtnBrowseProject_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.FolderBrowserDialog();
        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
        {
            TxtProject.Text = dialog.SelectedPath;
        }
    }

    private void BtnExportTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出配置模板",
            Filter = "Excel 配置 (*.xlsx)|*.xlsx",
            FileName = "EPLAN配置模板.xlsx"
        };
        if (dialog.ShowDialog(this) == true)
        {
            ConfigTemplateWriter.Export(dialog.FileName);
            TxtConfig.Text = dialog.FileName;
            Log($"已导出模板：{dialog.FileName}");
        }
    }

    private void BtnMacroCheck_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var plan = LoadPlan();
            var issues = _workflow.MacroCheck(plan);
            if (issues.Count > 0)
            {
                ConfigErrorMarker.Mark(plan.SourcePath, issues);
            }

            Log($"宏检查完成：共 {issues.Count} 个问题");
            foreach (var issue in issues)
            {
                Log($"{issue.Severity}：{issue.Message}");
            }
        }
        catch (Exception ex)
        {
            Log($"宏检查失败：{ex.Message}");
        }
    }

    private async void BtnGeneratePages_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEplanClosed())
        {
            return;
        }

        try
        {
            var plan = LoadPlan();
            var issues = _workflow.MacroCheck(plan);
            if (issues.Any(issue => issue.Severity == IssueSeverity.Error))
            {
                Log("宏检查存在错误，已阻止生成页。");
                return;
            }

            var projectPath = TxtProject.Text;
            SetBusy(true);
            var pageCount = await Task.Run(() =>
            {
                _adapter.Connect(projectPath);
                var pages = _workflow.GeneratePages(plan, projectPath);
                return pages.Count;
            });
            Log($"生成页完成：共 {pageCount} 页");
        }
        catch (Exception ex)
        {
            Log($"生成页失败：{ex}");
        }
        finally
        {
            SetBusy(false);
            ReleaseEplan();
        }
    }

    private async void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEplanClosed())
        {
            return;
        }

        try
        {
            var plan = LoadPlan();
            var issues = _workflow.MacroCheck(plan);
            if (issues.Any(issue => issue.Severity == IssueSeverity.Error))
            {
                Log("宏检查存在错误，已阻止完整出图。");
                return;
            }

            var allowExisting = ChkAllowExistingPages.IsChecked == true;
            var message = allowExisting
                ? "将备份项目并开始完整出图。已存在页面允许写入，但不会自动删除手工内容。是否继续？"
                : "将备份项目、清理上一次工具生成页，并保留未标记的手工页。是否继续？";
            var answer = System.Windows.MessageBox.Show(
                message,
                "完整出图",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            var projectPath = TxtProject.Text;
            SetBusy(true);
            var options = new ExecutionOptions
            {
                CleanGeneratedPages = true,
                BackupEnabled = true,
                AllowExistingPages = allowExisting
            };
            var report = await Task.Run(() => _workflow.RunFull(plan, projectPath, options));

            foreach (var line in report.LogLines)
            {
                Log(line);
            }

            if (report.Succeeded)
            {
                Log($"完整出图完成：新建 {report.CreatedPageCount} 页，清理 {report.CleanedPageCount} 页，插入 {report.InsertedMacroCount} 个宏。");
                if (report.SkippedExistingPageCount > 0)
                {
                    Log($"另有 {report.SkippedExistingPageCount} 个未标记已有页面被跳过。");
                }
                if (!string.IsNullOrWhiteSpace(report.BackupPath))
                {
                    Log($"项目备份：{report.BackupPath}");
                }
            }
            else
            {
                Log($"完整出图失败：{report.FailedCount} 项错误。");
                if (!string.IsNullOrWhiteSpace(report.BackupPath))
                {
                    Log($"可恢复备份：{report.BackupPath}");
                }
            }
        }
        catch (Exception ex)
        {
            Log($"完整出图失败：{ex}");
        }
        finally
        {
            SetBusy(false);
            ReleaseEplan();
        }
    }

    private void BtnExportLog_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出运行日志",
            Filter = "文本文件 (*.txt)|*.txt",
            FileName = $"EplanAutoDraw日志-{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        File.WriteAllLines(dialog.FileName, LogList.Items.Cast<string>());
        Log($"已导出日志：{dialog.FileName}");
    }

    private DrawPlan LoadPlan()
    {
        if (string.IsNullOrWhiteSpace(TxtConfig.Text))
        {
            throw new InvalidOperationException("请先选择 Excel 配置文件。");
        }

        return _workflow.Load(TxtConfig.Text, TxtMacroRoot.Text);
    }

    private bool EnsureEplanClosed()
    {
        if (Process.GetProcessesByName("EPLAN").Length > 0
            || Process.GetProcessesByName("W3u").Length > 0)
        {
            System.Windows.MessageBox.Show(
                "EPLAN 正在运行，请先关闭 EPLAN 后再执行。",
                "提示",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        return true;
    }

    private void ReleaseEplan()
    {
        try
        {
            _adapter.Disconnect();
            Log("已释放 EPLAN 项目锁，可打开 EPLAN 查看。");
        }
        catch (Exception ex)
        {
            Log($"释放 EPLAN 连接失败：{ex.Message}");
        }
    }

    private void SetBusy(bool busy)
    {
        BtnExportTemplate.IsEnabled = !busy;
        BtnMacroCheck.IsEnabled = !busy;
        BtnGeneratePages.IsEnabled = !busy;
        BtnCreate.IsEnabled = !busy;
        BtnExportLog.IsEnabled = !busy;
        ChkAllowExistingPages.IsEnabled = !busy;
        Cursor = busy ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
    }

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {message}";
        LogList.Items.Add(line);
        LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return;
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
            if (settings == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(settings.ConfigPath))
            {
                TxtConfig.Text = settings.ConfigPath;
            }

            if (!string.IsNullOrWhiteSpace(settings.MacroRoot))
            {
                TxtMacroRoot.Text = settings.MacroRoot;
            }

            if (!string.IsNullOrWhiteSpace(settings.ProjectPath))
            {
                TxtProject.Text = settings.ProjectPath;
            }

            ChkAllowExistingPages.IsChecked = settings.AllowExistingPages;
            if (settings.WindowWidth > 0)
            {
                Width = settings.WindowWidth;
            }

            if (settings.WindowHeight > 0)
            {
                Height = settings.WindowHeight;
            }

            if (!double.IsNaN(settings.WindowLeft)
                && !double.IsNaN(settings.WindowTop)
                && settings.WindowLeft > -10000
                && settings.WindowTop > -10000)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = settings.WindowLeft;
                Top = settings.WindowTop;
            }

            WindowState = settings.Maximized ? WindowState.Maximized : WindowState.Normal;
        }
        catch
        {
            // 设置文件损坏时按默认窗口继续运行。
        }
    }

    private void SaveSettings()
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(directory);
            var settings = new AppSettings
            {
                ConfigPath = TxtConfig.Text,
                MacroRoot = TxtMacroRoot.Text,
                ProjectPath = TxtProject.Text,
                AllowExistingPages = ChkAllowExistingPages.IsChecked == true,
                WindowLeft = Left,
                WindowTop = Top,
                WindowWidth = Width,
                WindowHeight = Height,
                Maximized = WindowState == WindowState.Maximized
            };
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 保存失败不阻塞程序退出。
        }
    }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EplanAutoDraw",
        "settings.json");

    private sealed class AppSettings
    {
        public string ConfigPath { get; set; } = "";
        public string MacroRoot { get; set; } = "";
        public string ProjectPath { get; set; } = "";
        public bool AllowExistingPages { get; set; }
        public double WindowLeft { get; set; } = double.NaN;
        public double WindowTop { get; set; } = double.NaN;
        public double WindowWidth { get; set; } = 980;
        public double WindowHeight { get; set; } = 640;
        public bool Maximized { get; set; }
    }
}
