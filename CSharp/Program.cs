using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;

namespace EtsPaperHelper;

internal static class Program
{
    internal static bool AutoRun;

    internal static void Log(string s) => Core.DiagLog.Write(s);

    [STAThread]
    public static void Main(string[] args)
    {
        var sw = Stopwatch.StartNew();

        Log("=== 启动 ===");
        Log("pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " args=" + string.Join(",", args));

        if (args.Any(a => string.Equals(a, "--scantest", StringComparison.OrdinalIgnoreCase)))
        {
            ScanTest();
            return;
        }

        AutoRun = args.Any(a => string.Equals(a, "--auto", StringComparison.OrdinalIgnoreCase));

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log("UNHANDLED: " + e.ExceptionObject);

        try
        {
            Log("调用 StartWithClassicDesktopLifetime");
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            Log("正常退出，耗时 " + sw.ElapsedMilliseconds + "ms");
        }
        catch (Exception ex)
        {
            Log("启动异常: " + ex);
            NativeError("ETS 试卷助手启动失败", ex.Message);
        }
    }

    static void ScanTest()
    {
        try
        {
            string install = Views.AppCfg.Get("install_dir");
            var res = Core.Scanner.ResourcesDirOf(install);
            var logs = Core.Scanner.LogsDirOf(install);
            Log($"[scantest] install={install}");
            Log($"[scantest] resources={res}");
            Log($"[scantest] logs={logs}");

            var sw = Stopwatch.StartNew();
            var (sets, ok, err) = Core.Scanner.Scan(res, logs, m => Log("[scantest] " + m));
            long ms = sw.ElapsedMilliseconds;

            Log($"[scantest] 结果 总耗时 {ms}ms 套卷 {sets.Count} 解密 {ok} 错误 {(err ?? "-")}");
            foreach (var s in sets)
                Log($"[scantest]   套卷 {s.Id} => {s.Name}（{s.Items.Count} 题）");

            var sw2 = Stopwatch.StartNew();
            var (sets2, ok2, _) = Core.Scanner.Scan(res, logs, m => Log("[scantest] (2) " + m));
            Log($"[scantest] 二次扫描(缓存) {sw2.ElapsedMilliseconds}ms 套卷 {sets2.Count} 解密 {ok2}");

            Log($"[scantest] DONE ok={sets.Count > 0} numbered={Core.Scanner.NumberedSets} ms={ms}");
        }
        catch (Exception ex)
        {
            Log("[scantest] 异常: " + ex);
            Log("[scantest] DONE ok=false ms=-1");
        }
    }

    public static void DumpCrash(string where, Exception ex)
        => Log($"!!! 崩溃 [{where}]" + Environment.NewLine + ex);

    public static void NativeError(string title, string msg)
        => MessageBoxW(IntPtr.Zero, (msg ?? "").Length > 900 ? (msg ?? "").Substring(0, 900) : msg ?? "", title, 0x10);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
                     .UsePlatformDetect()
                     .LogToTrace();
}
