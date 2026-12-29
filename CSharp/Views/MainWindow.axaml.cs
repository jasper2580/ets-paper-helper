using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using EtsPaperHelper.Core;

namespace EtsPaperHelper.Views;

internal sealed partial class MainWindow : Window
{
    static string CfgGet(string key) => AppCfg.Get(key);
    static void CfgSet(string key, string value) => AppCfg.Set(key, value);

    AgreementView _agree;
    DirView _dirView;
    MainView _main;
    HelpDrawer _help;
    List<SetData> _sets = new();
    bool _scanBusy;

    public MainWindow()
    {
        Program.Log("[ui] MainWindow 构造开始");
        InitializeComponent();
        Program.Log("[ui] MainWindow XAML 加载完成");

        AppShell.ToastHost = ToastHost;
        AccentTheme.Load();
        HelpDrawer.SyncSwatches();

        _help = new HelpDrawer();
        Grid.SetRow(_help, 0);
        if (PageHost?.Parent is Grid overlay) overlay.Children.Add(_help);

        KeyDown += OnKeyDown;
        Closing += OnWindowClosing;

        // U-03：播放器条出现/消失时，让卷面底部留出对应高度，最后一题不被挡
        MediaBarCtl.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Visual.IsVisibleProperty)
                _main?.SetMediaReserve(MediaBarCtl.IsVisible);
        };

        // 拖拽文件夹进窗口 = 快速填安装目录
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver);
        AddHandler(DragDrop.DropEvent, OnWindowDrop);

        bool acked = CfgGet("agree_ack") == "1";
        if (!acked) ShowAgreement();

        if (Program.AutoRun || acked)
            Dispatcher.UIThread.Post(() =>
            {
                var install = CfgGet("install_dir");
                if (!string.IsNullOrEmpty(install) && Directory.Exists(install)) _ = EnterMain(install);
                else if (acked) _ = ShowDirPage();
            }, DispatcherPriority.Loaded);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        try
        {
            double w = 0, h = 0, x = 0, y = 0;
            double.TryParse(CfgGet("w"), out w);
            double.TryParse(CfgGet("h"), out h);
            double.TryParse(CfgGet("x"), out x);
            double.TryParse(CfgGet("y"), out y);

            var screen = Screens.ScreenFromWindow(this);
            var area = screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);

            if (w > 200 && h > 200)
            {
                if (w > area.Width) w = area.Width - 20;
                if (h > area.Height) h = area.Height - 20;
                Width = Math.Max(MinWidth, w);
                Height = Math.Max(MinHeight, h);
            }
            if (x >= -1 && y >= -1 && x + Width <= area.Width + 400 && y + Height <= area.Height + 400)
                Position = new PixelPoint((int)x, (int)y);

            if (CfgGet("max") == "1") WindowState = WindowState.Maximized;
        }
        catch { }
    }

    void OnWindowClosing(object sender, CancelEventArgs e)
    {
        try
        {
            CfgSet("w", ((int)Width).ToString());
            CfgSet("h", ((int)Height).ToString());
            CfgSet("x", Position.X.ToString());
            CfgSet("y", Position.Y.ToString());
            CfgSet("max", WindowState == WindowState.Maximized ? "1" : "0");
        }
        catch { }
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        try
        {
            bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);

            if (alt && !ctrl && e.Key >= Key.D1 && e.Key <= Key.D9)
            {
                _main?.SelectIndex((int)e.Key - (int)Key.D1);
                e.Handled = true;
                return;
            }

            if (ctrl)
            {
                switch (e.Key)
                {
                    case Key.E: e.Handled = true; OnExport(); return;
                    case Key.R: e.Handled = true; RefreshScan(); return;
                    case Key.B:
                    case Key.O: e.Handled = true; _main?.ToggleDirBar(); return;
                    case Key.H: e.Handled = true; ShowHelp(); return;
                    case Key.F: e.Handled = true; _main?.FocusSearch(); return;
                    case Key.D: e.Handled = true; _main?.ToggleAnswers(); return;
                }
                return;
            }

            if (e.Key == Key.F1)
            {
                e.Handled = true;
                ToggleHelp();
                return;
            }

            // 空格键：播放 / 暂停（输入框里打字不受影响）
            if (e.Key == Key.Space && !ctrl && !alt && !(e.Source is TextBox))
            {
                var bar = MediaBar.Instance;
                if (bar != null && bar.IsVisible && AudioPlayer.IsOpen)
                {
                    e.Handled = true;
                    bar.TogglePlayPause();
                    return;
                }
            }

            if (e.Key == Key.Escape)
            {
                if (_help != null && _help.IsVisible) { e.Handled = true; _help.Close(); return; }
                var bar = MediaBar.Instance;
                if (bar != null && bar.IsVisible) { e.Handled = true; bar.StopBar(); return; }
            }
        }
        catch { }
    }

    public static MainWindow Instance => AppShell.MainWindow as MainWindow;

    void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    void OnWindowDrop(object sender, DragEventArgs e)
    {
        try
        {
            string path = null;
            var files = e.Data.GetFiles();
            if (files != null)
                foreach (var f in files) { path = f.TryGetLocalPath(); break; }
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;

            // 拖进来的是 resources 子目录时自动上跳两层，跟「浏览…」行为一致
            if (Path.GetFileName(Path.TrimEndingDirectorySeparator(path))
                    .Equals("resources", StringComparison.OrdinalIgnoreCase))
                path = Directory.GetParent(Directory.GetParent(path).FullName)?.FullName ?? path;

            if (_main != null)
            {
                _main.SetDirBar(true, path, Scanner.DirReport(path).Msg);
                Toast.Show("目录已填好，确认无误后点「保存并重扫」生效", ToastKind.Info);
            }
            else if (_dirView != null && PageHost.Content == _dirView)
            {
                _dirView.Text = path;
                _dirView.SetStatus(Scanner.DirReport(path).Msg, Scanner.DirReport(path).Ok);
                Toast.Show("目录已填好，点「进入」开始看卷", ToastKind.Info);
            }
            e.Handled = true;
        }
        catch { }
    }

    public static void ReopenAgreement()
    {
        if (AppShell.MainWindow is MainWindow mw) mw.ShowAgreement();
    }

    public static void ShowHelp()
    {
        if (AppShell.MainWindow is MainWindow mw) mw.OpenHelp();
    }

    public static void ToggleHelp()
    {
        if (AppShell.MainWindow is MainWindow mw) mw.ToggleHelpPanel();
    }

    public void ToggleHelpPanel()
    {
        if (_help != null && _help.IsVisible) _help.Close();
        else OpenHelp();
    }

    public void OpenHelp()
    {
        if (_help == null) return;
        _help.Open();
        Activate();
        Focus();
    }

    void ShowAgreement()
    {
        _agree = new AgreementView { Agreed = CfgGet("agree_ack") == "1" };
        _agree.OnAgree += OnAgree;
        _agree.OnDisagree += OnDisagree;
        _agree.OnHelp += () => ShowHelp();
        PageHost.Content = _agree;
        Title = "ETS 试卷助手 · 使用协议";
    }

    async void OnAgree()
    {
        if (_agree.Agreed) CfgSet("agree_ack", "1");
        await ShowDirPage();
    }

    void OnDisagree() => Close();

    async Task ShowDirPage()
    {
        _dirView = new DirView();
        var install = CfgGet("install_dir");
        if (string.IsNullOrEmpty(install) || !Directory.Exists(install))
            install = SafeFirst(Scanner.DetectInstallDirs());
        _dirView.Text = install;

        string dir = _dirView.Text;
        _dirView.SetCandidates(Candidates());
        _dirView.SetStatus(Scanner.DirReport(dir).Msg, Scanner.DirReport(dir).Ok);

        _dirView.Browse += async () =>
        {
            var folder = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "选择 ETS 客户端安装目录",
                SuggestedStartLocation = FolderOrNull(StorageProvider, _dirView.Text),
                AllowMultiple = false,
            });
            if (folder.Count == 0) return;
            var p = folder[0].Path.LocalPath;
            if (Path.GetFileName(Path.TrimEndingDirectorySeparator(p))
                    .Equals("resources", StringComparison.OrdinalIgnoreCase))
                p = Directory.GetParent(Directory.GetParent(p).FullName)?.FullName ?? p;
            _dirView.Text = p;
            _dirView.SetStatus(Scanner.DirReport(p).Msg, Scanner.DirReport(p).Ok);
        };
        _dirView.AutoPick += () =>
        {
            foreach (var d in Scanner.DetectInstallDirs())
            {
                if (!Scanner.DirReport(d).Ok) continue;
                _dirView.Text = d;
                _dirView.SetStatus(Scanner.DirReport(d).Msg, true);
                return;
            }
            _dirView.SetStatus("没有自动找到可用目录，请手动输入或点「浏览…」", false);
        };
        _dirView.Input += () => _dirView.SetStatus(Scanner.DirReport(_dirView.Text).Msg, Scanner.DirReport(_dirView.Text).Ok);
        _dirView.Pick += () =>
        {
            var p = _dirView.SelectedPath();
            if (string.IsNullOrEmpty(p)) return;
            _dirView.Text = p;
            _dirView.SetStatus(Scanner.DirReport(p).Msg, Scanner.DirReport(p).Ok);
        };
        _dirView.Exit += () => Close();
        _dirView.Back += () => ShowAgreement();
        _dirView.Enter += async () =>
        {
            var d = _dirView.Text;
            if (string.IsNullOrEmpty(d) || !Directory.Exists(d))
            {
                await SimpleDialog.Show(this, "目录无效", "这个路径不是有效文件夹，请重新选择。", yesNo: false);
                return;
            }
            var (ok, msg) = Scanner.DirReport(d);
            if (!ok)
            {
                var go = await SimpleDialog.Show(this, "目录可能不对", msg + "\n\n仍然保存并进入主界面？");
                if (!go) return;
            }
            await EnterMain(d);
        };

        PageHost.Content = _dirView;
        Title = "ETS 试卷助手 · 选择安装目录";
    }

    static IStorageFolder FolderOrNull(IStorageProvider provider, string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return null;
            return provider.TryGetFolderFromPathAsync(path).GetAwaiter().GetResult();
        }
        catch { return null; }
    }

    static string SafeFirst(List<string> list) => list.Count > 0 ? list[0] : "";

    List<(string, bool)> Candidates()
    {
        var outp = new List<(string, bool)>();
        foreach (var d in Scanner.DetectInstallDirs())
            outp.Add((d, Scanner.DirReport(d).Ok));
        return outp;
    }

    async Task EnterMain(string installDir)
    {
        CfgSet("install_dir", installDir);
        PageHost.Content = null;
        GC.Collect();

        _main = new MainView();
        _main.DirBarText = installDir;
        PageHost.Content = _main;
        Title = "ETS 试卷助手 · 本地看卷 · 含答案 · 可导出";

        _main.OnRescan += () => RefreshScan();
        _main.OnExport += OnExport;
        _main.OnDirBrowse += async () =>
        {
            var top = StorageProvider;
            var folder = await top.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "选择 ETS 客户端安装目录",
                SuggestedStartLocation = FolderOrNull(top, _main.DirBarText),
                AllowMultiple = false,
            });
            if (folder.Count == 0) return;
            var p = folder[0].Path.LocalPath;
            if (Path.GetFileName(Path.TrimEndingDirectorySeparator(p))
                    .Equals("resources", StringComparison.OrdinalIgnoreCase))
                p = Directory.GetParent(Directory.GetParent(p).FullName)?.FullName ?? p;
            _main.DirBarText = p;
            SyncDirTip();
        };
        _main.OnDirSave += async () =>
        {
            var d = _main.DirBarText;
            if (string.IsNullOrEmpty(d) || !Directory.Exists(d))
            {
                await SimpleDialog.Show(this, "目录无效", "这个路径不是有效文件夹，请重新选择。", yesNo: false);
                return;
            }
            var (ok, msg) = Scanner.DirReport(d);
            if (!ok)
            {
                var go = await SimpleDialog.Show(this, "目录可能不对", msg + "\n\n仍然保存并重新扫描？");
                if (!go) return;
            }
            RefreshScan(d);
        };

        RefreshDirLabel();
        RefreshScan();
    }

    void SyncDirTip()
    {
        if (_main == null) return;
        var (ok, msg) = Scanner.DirReport(_main.DirBarText);
        _main.SetDirBar(true, _main.DirBarText, msg);
    }

    void RefreshDirLabel()
    {
        if (_main == null) return;
        var d = CfgGet("install_dir");
        var (ok, msg) = Scanner.DirReport(d);
        _main.SetDirInfo(msg, ok);
    }

    void RefreshScan(string installDir = null)
    {
        if (_main == null || _scanBusy) return;
        Program.Log("[ui] RefreshScan 进入");
        _scanBusy = true;
        if (_sets.Count == 0) _main.ClearSets();
        _main.SetBusy(true, "正在读取安装目录…");

        string dir = installDir ?? CfgGet("install_dir");
        string res = Scanner.ResourcesDirOf(dir);
        string logs = Scanner.LogsDirOf(dir);

        Task.Run(() =>
        {
            List<SetData> sets = null;
            int okCount = 0;
            string err = null;
            try
            {
                (sets, okCount, err) = Scanner.Scan(res, logs, msg =>
                    Dispatch(() =>
                    {
                        if (_main != null && _scanBusy) _main.SetBusy(true, msg + "…");
                    }));
            }
            catch (Exception ex)
            {
                err = ex.Message;
                Program.Log("[scan] 扫描异常: " + ex);
                Program.DumpCrash("扫描失败", ex);
            }
            Dispatch(() => { try { FinishScan(sets, okCount, err); } catch { } });
        });
    }

    void FinishScan(List<SetData> sets, int okCount, string err)
    {
        _scanBusy = false;
        _main.SetBusy(false, "");
        sets ??= new List<SetData>();
        _sets = sets;

        _main.ResetScroll();
        _main.FillSets(sets);
        RefreshDirLabel();
        Program.Log($"[ui] 界面已填充 套卷 {sets.Count} 错误 {(err ?? "-")}"
            + (sets.Count > 0 ? "，首套=" + sets[0].Name : ""));

        if (sets.Count == 0)
        {
            _main.SetEmpty(err != null
                ? "解密出错：" + err
                : "当前安装目录下没有可解密的内容包");
            _main.SetStatus(err != null
                ? "解密出错：" + err
                : "没有识别到套卷。可点顶栏「安装目录」换目录，或先打开一套卷让客户端把内容包下下来",
                isError: err != null);
            Toast.Show(err != null
                ? "解密出错：" + err
                : "还没扫到卷子。先确认客户端下过卷，或者换个安装目录",
                err != null ? ToastKind.Error : ToastKind.Warn, 4200);
            return;
        }

        int numbered = Scanner.NumberedSets;
        _main.SetStatus($"找到 {sets.Count} 套卷 · 解密了 {okCount} 个加密内容包");
        if (numbered > 0)
            Toast.Show(numbered >= sets.Count
                ? "卷名还是编号：把 ETS 客户端完全关掉（任务管理器里结束掉）再扫描一次即可；实在读不出来，在安装目录放一个「卷名对照.txt」手填也行"
                : $"有 {numbered} 套只显示成编号。把 ETS 客户端关掉后重新扫描，卷名会更全",
                ToastKind.Warn, 7000);
        else
            Toast.Show($"找到 {sets.Count} 套卷，左边点开就能看题了", ToastKind.Ok);
    }

    void Dispatch(Action a) => Dispatcher.UIThread.Post(a);

    async void OnExport()
    {
        if (_main == null) return;
        var sid = CurrentSet();
        if (sid == null)
        {
            await SimpleDialog.Show(this, "提示", "请先在左侧选择一套卷子", yesNo: false);
            return;
        }
        var ok = await _main.AskAndExport(this, sid.Name + ".html", path => Scanner.ExportHtml(sid, path));
        if (ok)
        {
            // U-05：导出成功只给一条反馈（Toast 带路径），不再弹对话框
            _main.SetStatus("已导出 HTML 试卷（含图片）");
            _main.ShowOpenExport();
            Toast.Show("导出好了：" + _main.LastExportPath + "，浏览器打开就能直接打印", ToastKind.Ok, 6000);
        }
    }

    SetData CurrentSet() => _main?.Selected;

    protected override void OnClosed(EventArgs e)
    {
        _sets = null;
        base.OnClosed(e);
    }
}
