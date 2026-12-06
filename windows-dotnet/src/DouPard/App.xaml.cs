using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DouPard.Services;

namespace DouPard;

public partial class App : Application
{
    private AppController? _controller;
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.StartsWith("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            // 过滤参数：--selftest:代码 只测名称含「代码」的技能（顺带透传）
            var filterArg = e.Args.FirstOrDefault(a => a.StartsWith("--selftest:", StringComparison.OrdinalIgnoreCase));
            var nameFilter = filterArg?[(filterArg.IndexOf(':') + 1)..];
            RunSelfTestAsync(nameFilter);
            return;
        }

        _singleInstance = new Mutex(true, @"Local\DouPard.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("斗豹划词已经在运行，请在通知区域查看图标。", "斗豹划词",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                LogCenter.Shared.Error($"未处理异常：{ex}");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogCenter.Shared.Warn($"后台任务异常：{args.Exception.GetBaseException().Message}");
            args.SetObserved();
        };

        try
        {
            _controller = new AppController();
            _controller.Start();
            _controller.ShowSettingsWindow();
            LogCenter.Shared.Info("斗豹划词已启动");
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"启动失败：{ex}");
            MessageBox.Show($"斗豹划词启动失败：\n{ex.Message}", "斗豹划词",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async void RunSelfTestAsync(string? nameFilter = null)
    {
        LogCenter.Shared.Info("==== 自测模式启动（--selftest" + (string.IsNullOrEmpty(nameFilter) ? "" : $":{nameFilter}") + "）====");
        try
        {
            _controller = new AppController();
            _controller.Bridge.Start();
            var runner = new SelfTestRunner(_controller);
            var report = await runner.RunAsync(nameFilter);

            var reportDir = Path.Combine(AppContext.BaseDirectory, "selftest");
            Directory.CreateDirectory(reportDir);
            var reportPath = Path.Combine(reportDir, $"selftest-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            await File.WriteAllTextAsync(reportPath, report, Encoding.UTF8);

            LogCenter.Shared.Info($"自测完成，报告已写入：{reportPath}");
            LogCenter.Shared.Info("汇总：" + string.Join(" | ", report
                .Split('\n')
                .Where(l => l.StartsWith("## 汇总"))
                .Select(l => l.TrimStart('#'))));
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"自测失败：{ex}");
        }
        finally
        {
            try { _controller?.Dispose(); } catch { }
            Shutdown();
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCenter.Shared.Error($"界面异常：{e.Exception.Message}");
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _controller?.Dispose();
        }
        catch
        {
            // 退出阶段的异常无需再处理
        }

        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
