using System.Windows;
using System.ComponentModel;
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
        Log(_adapter.IsAvailable
            ? "[就绪] 真实 EPLAN 适配器已启用。"
            : "[警告] 未找到 EPLAN Electric P8 2.7，请先安装 EPLAN。");
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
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

    private void BtnGeneratePages_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var plan = LoadPlan();
            _adapter.Connect(TxtProject.Text);
            Log($"连接成功：{TxtProject.Text}");
            var pages = _workflow.GeneratePages(plan, TxtProject.Text);
            Log($"生成页完成：共 {pages.Count} 页");
        }
        catch (Exception ex)
        {
            Log($"生成页失败：{ex}");
        }
        finally
        {
            ReleaseEplan();
        }
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var plan = LoadPlan();
            _adapter.Connect(TxtProject.Text);
            Log($"连接成功：{TxtProject.Text}");
            _workflow.Create(plan, TxtProject.Text);
            Log("开始创建完成（真实 EPLAN 模式）。");
        }
        catch (Exception ex)
        {
            Log($"开始创建失败：{ex}");
        }
        finally
        {
            ReleaseEplan();
        }
    }

    private DrawPlan LoadPlan()
    {
        if (string.IsNullOrWhiteSpace(TxtConfig.Text))
        {
            throw new InvalidOperationException("请先选择 Excel 配置文件。");
        }

        return _workflow.Load(TxtConfig.Text, TxtMacroRoot.Text);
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

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {message}";
        LogList.Items.Add(line);
        LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
    }
}
