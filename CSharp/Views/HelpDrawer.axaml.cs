using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace EtsPaperHelper.Views;

internal partial class HelpDrawer : UserControl
{
    public HelpDrawer()
    {
        InitializeComponent();

        BtnClose.Click += (_, _) => Close();
        Catcher.PointerReleased += (_, _) => Close();

        SwBlue.Click += (_, _) => AccentTheme.Apply("blue");
        SwIndigo.Click += (_, _) => AccentTheme.Apply("indigo");
        SwTeal.Click += (_, _) => AccentTheme.Apply("teal");
        SyncSwatch();

        BtnDiagLog.Click += (_, _) => ExportDiagLog();
        BtnShowAgreement.Click += (_, _) => { Close(); MainWindow.ReopenAgreement(); };

        AddHandler(InputElement.KeyDownEvent,
            new EventHandler<KeyEventArgs>(OnKeyDown), RoutingStrategies.Tunnel);
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); }
    }

    void SyncSwatch()
    {
        var cur = AccentTheme.Current;
        SwBlue.BorderBrush = cur == "blue" ? Brush.Parse("#2563EB") : Brushes.Transparent;
        SwIndigo.BorderBrush = cur == "indigo" ? Brush.Parse("#4F46E5") : Brushes.Transparent;
        SwTeal.BorderBrush = cur == "teal" ? Brush.Parse("#0D9488") : Brushes.Transparent;
        SwBlue.BorderThickness = SwIndigo.BorderThickness = SwTeal.BorderThickness = new Thickness(2);
        SwBlue.Padding = SwIndigo.Padding = SwTeal.Padding = new Thickness(2);
    }

    public static void SyncSwatches()
    {
        if (Instance != null) Instance.SyncSwatch();
    }

    public static HelpDrawer Instance { get; private set; }

    public void Open()
    {
        Instance = this;
        SyncSwatch();
        IsVisible = true;
        BtnClose.Focus();
    }

    public void Close() => IsVisible = false;

    static void ExportDiagLog()
    {
        var win = MainWindow.Instance;
        var dir = Core.DiagLog.Folder;
        try { System.IO.Directory.CreateDirectory(dir); } catch { }

        if (!System.IO.File.Exists(Core.DiagLog.FilePath))
        {
            if (win != null) SimpleDialog.Show(win, "还没有日志", "还没有生成过日志，先扫一次卷再试。", yesNo: false);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "/select," + Core.DiagLog.FilePath) { UseShellExecute = true });
        }
        catch { }

        if (win != null)
            SimpleDialog.Show(win, "诊断日志在这里",
                "日志文件（加密）：\n" + Core.DiagLog.FilePath +
                "\n\n它是加密的，记事本打开只会看到乱码。\n" +
                "要看内容：用随附的《诊断日志解密说明》里的脚本解一下（把 diag.log 拖到脚本上即可）。",
                yesNo: false);
    }
}
