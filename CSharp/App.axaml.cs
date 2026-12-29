using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace EtsPaperHelper;

internal partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var win = new Views.MainWindow();
                desktop.MainWindow = win;
                AppShell.MainWindow = win;
                win.Show();
                win.Activate();
                win.Focus();
            }
            catch (Exception ex)
            {
                Program.DumpCrash("主窗口构造失败", ex);
                Program.NativeError("ETS 试卷助手启动异常", ex.ToString());
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal static class AppShell
{
    public static Avalonia.Controls.Window MainWindow;

    public static Avalonia.Controls.Panel ToastHost;
}
