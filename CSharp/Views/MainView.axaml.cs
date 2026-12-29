using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using EtsPaperHelper.Core;

namespace EtsPaperHelper.Views;

internal sealed class Badge
{
    public string Text { get; set; }
    public string Fg { get; set; }
    public string Bg { get; set; }
}

internal sealed class SetCard
{
    public string Title { get; set; }
    public string Meta { get; set; }
    public List<Badge> Badges { get; set; } = new();
    public object Tag { get; set; }
}

internal partial class MainView : UserControl
{
    List<SetCard> _all = new();
    bool _collapsed;
    bool _showAnswers = true;
    bool _busy;
    double _sideW = 300;
    string _lastExport = "";

    public MainView()
    {
        InitializeComponent();

        // 恢复上次的偏好状态（答案开关 / 侧栏折叠）
        _showAnswers = AppCfg.Get("show_answers") != "0";
        _collapsed = AppCfg.Get("side_collapsed") == "1";
        SyncAnswersUi();
        ApplySideWidth();

        BtnExport.Click += (_, _) => OnExport?.Invoke();
        BtnRescan.Click += (_, _) => OnRescan?.Invoke();
        BtnDir.Click += (_, _) => ToggleDirBar();
        BtnHelp.Click += (_, _) => MainWindow.ShowHelp();
        BtnSideHelp.Click += (_, _) => MainWindow.ShowHelp();
        BtnAns.Click += (_, _) => ToggleAnswers();
        BtnExpandSide.Click += (_, _) => { _collapsed = false; ApplySideWidth(); };
        BtnAccent.Click += (_, _) => CycleAccent();
        BtnCollapse.Click += (_, _) => { _collapsed = true; ApplySideWidth(); };
        BtnBarFold.Click += (_, _) => ToggleDirBar();
        BtnBarBrowse.Click += (_, _) => OnDirBrowse?.Invoke();
        BtnBarSave.Click += (_, _) => OnDirSave?.Invoke();
        BtnEmptyDir.Click += (_, _) => OnDirBrowse?.Invoke();
        BtnEmptyRescan.Click += (_, _) => OnRescan?.Invoke();
        BtnDirInfo.Click += (_, _) => ToggleDirBar();
        BtnOpenExport.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select," + _lastExport)
                { UseShellExecute = true });
            }
            catch { }
        };

        SearchBox.TextChanged += (_, _) => ApplyFilter();
        // 搜索完回车直接选中第一个结果，不用再碰鼠标
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && SetList.Items.Count > 0)
            {
                SelectIndex(0);
                SetList.Focus();
                e.Handled = true;
            }
        };

        SetList.SelectionChanged += (_, _) =>
        {
            if (SetList.SelectedItem is SetCard c)
            {
                Selected = c.Tag as SetData;
                SyncHeadState();
                RenderSet(Selected);
            }
        };

        // 键盘可达性：↑/↓ 逐套切卷，Home/End 跳首末（ListBox 自带方向键，这里补齐 + 兜底）
        SetList.KeyDown += (_, e) =>
        {
            int n = SetList.Items.Count;
            if (n == 0) return;
            int i = SetList.SelectedIndex;
            switch (e.Key)
            {
                case Key.Up: SetList.SelectedIndex = Math.Max(0, i - 1); e.Handled = true; break;
                case Key.Down: SetList.SelectedIndex = Math.Min(n - 1, i + 1); e.Handled = true; break;
                case Key.Home: SetList.SelectedIndex = 0; e.Handled = true; break;
                case Key.End: SetList.SelectedIndex = n - 1; e.Handled = true; break;
            }
            if (e.Handled && SetList.SelectedIndex >= 0)
            {
                try { SetList.ScrollIntoView(SetList.SelectedItem); } catch { }
            }
        };

        SizeChanged += (_, e) => OnLayoutSize(e.NewSize.Width);
        OnLayoutSize(Bounds.Width);
    }

    void CycleAccent()
    {
        var all = AccentTheme.Palettes;
        int i = all.FindIndex(p => p.Name == AccentTheme.Current);
        AccentTheme.Apply(all[(i + 1) % all.Count].Name);
        HelpDrawer.SyncSwatches();
        Toast.Show("已换成当前主题色，下次启动也会记住", ToastKind.Ok);
    }

    static Window TopWindow()
        => Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime dt
            ? dt.MainWindow : null;

    void SyncHeadState()
    {
        if (Selected != null)
        {
            int n = Selected.Items?.Count ?? 0;
            HeadTitle.Text = $"正在看：{Selected.Name} · {n} 题";
        }
        else if (_all.Count > 0)
        {
            HeadTitle.Text = $"已找到 {_all.Count} 套卷 · 点左边任一套开始看题";
        }
        else
        {
            HeadTitle.Text = "";
        }

        BtnExport.IsEnabled = Selected != null;
        BtnExport.SetValue(ToolTip.TipProperty, Selected == null
            ? "先在左边选一套卷，才能导出（Ctrl + E）"
            : "把这套卷导出成一个 HTML 文件（Ctrl + E）");
    }

    void MaybeShowGuide(int setCount)
    {
        try
        {
            if (setCount <= 0 || GuideHost == null) return;
            if (AppCfg.Get("seen_guide") == "1") return;

            var g = new GuideCard();
            g.Dismissed += () => GuideHost.Children.Remove(g);
            GuideHost.Children.Add(g);
        }
        catch { }
    }

    void OnLayoutSize(double w)
    {
        if (w <= 0) return;

        _sideW = w < 1040 ? 216 : (w < 1240 ? 256 : 300);
        ApplySideWidth();

        TxExport.IsVisible = w >= 1080;
        TxRescan.IsVisible = w >= 900;
        TxDir.IsVisible = w >= 780;
        TxAns.IsVisible = w >= 880;
        HeadTitle.IsVisible = w >= 880;
    }

    void ApplySideWidth()
    {
        BodyGrid.ColumnDefinitions[0].Width = new GridLength(_collapsed ? 0 : _sideW, GridUnitType.Pixel);
        SidePanel.IsVisible = !_collapsed;
        BtnExpandSide.IsVisible = _collapsed;
        AppCfg.Set("side_collapsed", _collapsed ? "1" : "0");
    }

    public string DirBarText
    {
        get => DirBarBox.Text;
        set => DirBarBox.Text = value;
    }

    public SetData Selected { get; set; }

    public void ClearSets()
    {
        SetList.ItemsSource = null;
        _all.Clear();
        CountText.Text = "";
        PaperStack.Children.Clear();
        RightInfo.Text = "";
        BtnOpenExport.IsVisible = false;
        EmptyPanel.IsVisible = true;
        PaperScroll.IsVisible = false;
        Selected = null;
        SyncHeadState();
    }

    public void FillSets(List<SetData> sets)
    {
        var keep = Selected?.Id;

        var cards = new List<SetCard>();
        foreach (var s in sets)
        {
            var tpl = s.Tpl;
            string score = tpl?.Score?.Trim() ?? "";
            int nAud = 0, nImg = 0;
            foreach (var it in s.Items)
            {
                if (it.Audio != null) nAud++;
                if (it.Img != null) nImg++;
            }

            var meta = new List<string>();
            meta.Add(s.Items.Count + " 题");
            if (!string.IsNullOrEmpty(score)) meta.Add("满分 " + score);
            if (tpl != null && tpl.Types.Count > 0) meta.Add(tpl.Types.Count + " 大题");

            var card = new SetCard { Title = s.Name, Meta = string.Join("  ·  ", meta) };
            if (s.Src == "解密（纯内存）")
                card.Badges.Add(new Badge { Text = "内存解密", Fg = "#2b6cb0", Bg = "#e6f0fb" });
            else if (!string.IsNullOrEmpty(s.Src))
                card.Badges.Add(new Badge { Text = "客户端目录", Fg = "#2f8f55", Bg = "#eaf5ec" });
            if (nAud > 0) card.Badges.Add(new Badge { Text = $"音频 {nAud}", Fg = "#2f8f55", Bg = "#eaf5ec" });
            if (nImg > 0) card.Badges.Add(new Badge { Text = $"图片 {nImg}", Fg = "#b7791f", Bg = "#fdf1e3" });

            card.Tag = s;
            cards.Add(card);
        }

        _all = cards;
        EmptyPanel.IsVisible = cards.Count == 0;
        PaperScroll.IsVisible = cards.Count > 0;
        SearchBox.Text = "";
        ApplyFilter();
        if (!string.IsNullOrEmpty(keep)) SelectById(keep);
        MaybeShowGuide(cards.Count);
    }

    public void SelectById(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (SetList.ItemsSource is not IEnumerable<SetCard> items) return;
        int i = 0;
        foreach (var c in items)
        {
            if ((c.Tag as SetData)?.Id == id) { SetList.SelectedIndex = i; return; }
            i++;
        }
    }

    void ApplyFilter()
    {
        string q = SearchBox.Text?.Trim().ToLowerInvariant() ?? "";
        var view = string.IsNullOrEmpty(q)
            ? _all
            : _all.Where(c => (c.Title + " " + c.Meta).ToLowerInvariant().Contains(q)).ToList();

        SetList.ItemsSource = view;
        CountText.Text = string.IsNullOrEmpty(q) ? _all.Count + " 套" : view.Count + " / " + _all.Count;

        if (view.Count == 0)
        {
            Selected = null;
            PaperStack.Children.Clear();
            RightInfo.Text = "";
            SyncHeadState();
        }
        else if (SetList.SelectedIndex < 0)
        {
            SetList.SelectedIndex = 0;
            SyncHeadState();
        }
        else
        {
            SyncHeadState();
            RenderSet(Selected);
        }
    }

    public void ResetScroll() => PaperScroll.Offset = new Vector(0, 0);

    public void SetStatus(string s) => StatusText.Text = s;

    public void SetStatus(string s, bool isError)
    {
        StatusText.Text = s;
        StatusText.Foreground = isError ? Brushes.Crimson : AccentTheme.BrushOf("Ink2Brush", "#555555");
    }

    public void SetDirInfo(string msg, bool ok)
    {
        DirInfo.Text = msg ?? "";
        DirInfo.Foreground = ok ? AccentTheme.BrushOf("OkDeepBrush", "#15803D") : AccentTheme.BrushOf("WarnDeepBrush", "#B45309");
        DirDot.Kind = ok ? Icon.CheckCircle : Icon.Warning;
        DirDot.Fill = ok ? AccentTheme.BrushOf("OkBrush", "#10B981") : AccentTheme.BrushOf("WarnBrush", "#F59E0B");
        ToolTip.SetTip(BtnDirInfo, msg);
    }

    public void SetBusy(bool busy, string status)
    {
        _busy = busy;
        ScanBar.IsVisible = busy;
        StatusText.Text = status ?? "";
        BtnExport.IsEnabled = !busy;
        BtnRescan.IsEnabled = !busy;
        BtnDir.IsEnabled = !busy;
        BtnAns.IsEnabled = !busy;
    }

    public void SetEmpty(string desc)
    {
        bool failed = desc != null && desc.StartsWith("解密出错", StringComparison.Ordinal);
        EmptyTitle.Text = failed ? "这一份没能打开" : "这里还没扫到卷子";
        EmptyDesc.Text = failed
            ? desc
            : "不是坏了。客户端得先把卷子下载到本地，安装目录里才会生成内容包；客户端还没打开过这套卷，这里自然是空的。";
        EmptyPanel.IsVisible = true;
        PaperScroll.IsVisible = false;
        SyncHeadState();
    }

    public void SetDirBar(bool show, string text, string tip)
    {
        DirBar.IsVisible = show;
        DirBarBox.Text = text;
        if (tip != null)
        {
            DirBarTip.Text = tip;
            DirBarTip.IsVisible = true;
            bool ok = tip.StartsWith("已找到") || tip.StartsWith("是安装目录");
            DirBarTip.Foreground = ok ? AccentTheme.BrushOf("OkDeepBrush", "#166534") : AccentTheme.BrushOf("ErrDeepBrush", "#B91C1C");
            DirBarMark.Kind = ok ? Icon.CheckCircle : Icon.Warning;
            DirBarMark.Fill = ok ? AccentTheme.BrushOf("OkBrush", "#10B981") : AccentTheme.BrushOf("ErrBrush", "#EF4444");
        }
    }

    public void ToggleDirBar()
    {
        DirBar.IsVisible = !DirBar.IsVisible;
        if (DirBar.IsVisible) DirBarBox.Focus();
    }

    public void ToggleAnswers()
    {
        _showAnswers = !_showAnswers;
        AppCfg.Set("show_answers", _showAnswers ? "1" : "0");
        SyncAnswersUi();
        if (Selected != null) RenderSet(Selected);
    }

    void SyncAnswersUi()
    {
        TxAns.Text = _showAnswers ? "隐藏答案" : "显示答案";
        IconAns.Kind = _showAnswers ? Icon.EyeOff : Icon.Eye;
        IconAns.Fill = _showAnswers
            ? AccentTheme.BrushOf("Ink2Brush", "#475569")
            : AccentTheme.BrushOf("AccentBrush", "#2563EB");
        BtnAns.SetValue(ToolTip.TipProperty, _showAnswers
            ? "点了就看不到答案，适合先自己做完（Ctrl + D）"
            : "重新显示答案（Ctrl + D）");
        if (_showAnswers) BtnAns.Classes.Remove("on");
        else BtnAns.Classes.Add("on");
    }

    public void SelectIndex(int index)
    {
        if (index < 0 || SetList.Items.Count == 0) return;
        if (index >= SetList.Items.Count) index = SetList.Items.Count - 1;
        SetList.SelectedIndex = index;
        try { SetList.ScrollIntoView(SetList.Items[index]); } catch { }
    }

    public void FocusSearch() => SearchBox.Focus();

    // U-03：媒体条出现时给卷面底部留出高度，避免最后一题贴着播放器
    public void SetMediaReserve(bool show)
    {
        PaperStack.Margin = new Thickness(0, 0, 0, show ? 64 : 26);
    }

    public string LastExportPath => _lastExport;

    // 导出成功后在状态栏亮出「打开文件夹」入口
    public void ShowOpenExport()
    {
        if (string.IsNullOrEmpty(_lastExport)) return;
        BtnOpenExport.IsVisible = true;
        ToolTip.SetTip(BtnOpenExport, "打开导出文件所在文件夹：" + _lastExport);
    }

    public void RenderSet(SetData data)
    {
        PaperStack.Children.Clear();
        RightInfo.Text = data?.Items != null && data.Items.Count > 0 ? data.Items.Count + " 题" : "";
        if (data == null) return;

        var head = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(12),
            Margin = new Thickness(14, 14, 14, 6),
            BorderBrush = AccentTheme.BrushOf("CardBorderBrush", "#e6eaf0"), BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 1 2 #0F172A08, 0 6 18 #0F172A0A"),
        };
        var hp = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        hp.Children.Add(new TextBlock
        {
            Text = data.Name, FontSize = 16, FontWeight = FontWeight.Bold,
            Foreground = AccentTheme.BrushOf("CardInkBrush", "#1f2329"), TextWrapping = TextWrapping.Wrap, LineHeight = 26,
        });
        if (!string.IsNullOrEmpty(data.Sub))
            hp.Children.Add(new TextBlock
            {
                Text = data.Sub, FontSize = 12, Foreground = AccentTheme.BrushOf("SubInkBrush", "#6b7280"),
                Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 20,
            });

        var tpl = data.Tpl;
        if (tpl != null && (tpl.Headings.Count > 0 || tpl.Types.Count > 0))
        {
            var ib = new Border
            {
                Background = AccentTheme.BrushOf("PanelBrush", "#fbfcfe"), CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 4, 0, 0), BorderBrush = AccentTheme.BrushOf("SoftLineBrush", "#eef2f7"),
                BorderThickness = new Thickness(1),
            };
            var ip = new StackPanel { Margin = new Thickness(10, 5, 10, 5) };
            if (!string.IsNullOrEmpty(tpl.Score))
                ip.Children.Add(new TextBlock
                {
                    Text = "本卷满分 " + tpl.Score + " 分", FontSize = 12, FontWeight = FontWeight.Bold,
                    Foreground = AccentTheme.BrushOf("GoldBrush", "#b7791f"),
                });
            if (tpl.Types.Count > 0)
                ip.Children.Add(new TextBlock
                {
                    Text = string.Join('　', tpl.Types), FontSize = 12, Foreground = AccentTheme.BrushOf("Ink2Brush", "#4a5568"),
                    Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                });
            ib.Child = ip;
            hp.Children.Add(ib);
            foreach (var hd in tpl.Headings)
                hp.Children.Add(new TextBlock
                {
                    Text = "　" + hd, FontSize = 12, FontWeight = FontWeight.Bold,
                    Foreground = AccentTheme.BrushOf("HeadingBrush", "#3b5c86"),
                    Margin = new Thickness(24, 2, 14, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                });
        }

        var tocBox = new Border
        {
            Background = AccentTheme.BrushOf("TocBgBrush", "#eef3fb"), CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 8, 0, 12), Padding = new Thickness(10, 6, 10, 6),
            Child = new TextBlock
            {
                Text = "试卷目录：" + string.Join(' ', IndexToc(data)),
                FontSize = 11, Foreground = AccentTheme.BrushOf("HeadingBrush", "#3b5c86"),
                TextWrapping = TextWrapping.Wrap, LineHeight = 18,
            },
        };
        hp.Children.Add(tocBox);
        head.Child = hp;
        PaperStack.Children.Add(head);

        int i = 0;
        foreach (var it in data.Items) RenderCard(it, ++i);
    }

    static List<string> IndexToc(SetData d)
    {
        var list = new List<string>();
        int i = 0, start = 1;
        string cur = null;
        foreach (var it in d.Items)
        {
            i++;
            if (it.Label != cur)
            {
                if (cur != null) list.Add(start == i - 1 ? $"{start}.{cur}" : $"{start}-{i - 1} {cur}");
                cur = it.Label; start = i;
            }
        }
        if (cur != null) list.Add(start == i ? $"{start}.{cur}" : $"{start}-{i} {cur}");
        return list;
    }

    // 题型色保留为语义常量（每类题固定的识别色，不随主题变）
    static readonly Dictionary<string, string> TypeColor = new()
    {
        ["选择题"] = "#2b6cb0", ["角色扮演"] = "#805ad5", ["朗读短文"] = "#d69e2e",
        ["短文填空"] = "#2f9e57", ["看图说话"] = "#dd6b20",
    };

    void RenderCard(PaperItem it, int idx)
    {
        string color = TypeColor.TryGetValue(it.Label, out var c) ? c : "#2b6cb0";

        var card = new Border
        {
            Background = Brushes.White, BorderBrush = AccentTheme.BrushOf("CardBorderBrush", "#e6eaf0"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Margin = new Thickness(14, 6, 14, 6),
            BoxShadow = BoxShadows.Parse("0 1 2 #0F172A07, 0 6 16 #0F172A09"),
        };
        var body = new StackPanel();

        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(14, 10, 14, 8), Spacing = 10,
        };
        top.Children.Add(new Border
        {
            Background = Brush.Parse(color), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 2),
            Child = new TextBlock { Text = it.Label, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeight.Bold },
        });
        top.Children.Add(new TextBlock
        {
            Text = $"第 {idx} 题", Foreground = AccentTheme.BrushOf("MutedBrush", "#8b95a5"), FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        });

        if (it.Audio != null)
        {
            var play = new Button();
            play.Classes.Add("play");
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            sp.Children.Add(new Icon { Kind = Icon.Music, Size = 13, Fill = AccentTheme.BrushOf("AccentBrush", "#2b6cb0") });
            sp.Children.Add(new TextBlock { Text = "播放音频", Foreground = AccentTheme.BrushOf("AccentBrush", "#2b6cb0"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            play.Content = sp;
            play.HorizontalAlignment = HorizontalAlignment.Right;
            play.Margin = new Thickness(0, 0, 0, 0);
            play.Click += (_, _) => PlayAudio(it.Audio);
            top.Children.Add(play);
        }

        var copyBtn = new Button();
        copyBtn.Classes.Add("icon");
        copyBtn.Content = new Icon { Kind = Icon.Copy, Size = 14, Fill = AccentTheme.BrushOf("MutedBrush", "#8b95a5") };
        ToolTip.SetTip(copyBtn, "复制本题文本");
        copyBtn.Click += (_, _) => CopyItem(it, idx);
        top.Children.Add(copyBtn);

        body.Children.Add(top);

        var inner = new StackPanel { Margin = new Thickness(14, 0, 14, 12) };

        if (it.Img != null)
        {
            var bytes = it.Img.Pack.Read(it.Img.Name);
            if (bytes != null && bytes.Length > 0)
            {
                try
                {
                    using var ms = new MemoryStream(bytes);
                    var bmp = new Bitmap(ms);
                    var img = new Image { Source = bmp, Stretch = Stretch.Uniform, Margin = new Thickness(0, 4, 0, 6) };
                    FollowViewportWidth(img);
                    inner.Children.Add(img);
                }
                catch { inner.Children.Add(BrokenImage()); }
            }
            else inner.Children.Add(BrokenImage());
        }

        if (it.Type == "collector.choose")
        {
            if (!string.IsNullOrEmpty(it.Stem))
                inner.Children.Add(new TextBlock
                {
                    Text = it.Stem, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 23,
                    Foreground = AccentTheme.BrushOf("InkBrush", "#0f172a"), Margin = new Thickness(0, 2, 0, 9),
                });

            foreach (var s in it.Subs)
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 13) };

                row.Children.Add(new TextBlock
                {
                    Text = QText(s.No, s.Nr), FontSize = 13, FontWeight = FontWeight.SemiBold,
                    Foreground = AccentTheme.BrushOf("QInkBrush", "#1f2937"),
                    TextWrapping = TextWrapping.Wrap, LineHeight = 22,
                });

                foreach (var o in s.Options)
                {
                    bool ok = _showAnswers && o.Mc == s.Answer;

                    var line = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 9,
                        Margin = new Thickness(0, 5, 0, 0),
                    };
                    line.Children.Add(new Border
                    {
                        Width = 20, Height = 20, CornerRadius = new CornerRadius(10),
                        Background = ok ? AccentTheme.BrushOf("OkBrush", "#10B981") : AccentTheme.BrushOf("OptBgBrush", "#F1F5F9"),
                        VerticalAlignment = VerticalAlignment.Top,
                        Child = new TextBlock
                        {
                            Text = o.Mc, FontSize = 11, FontWeight = FontWeight.Bold,
                            Foreground = ok ? Brushes.White : AccentTheme.BrushOf("OptFgBrush", "#64748B"),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                    });
                    line.Children.Add(new TextBlock
                    {
                        Text = OText(o.Mc, o.Nr), FontSize = 12.5,
                        Foreground = ok ? AccentTheme.BrushOf("AnswerFgBrush", "#047857") : AccentTheme.BrushOf("OptTextBrush", "#334155"),
                        FontWeight = ok ? FontWeight.SemiBold : FontWeight.Normal,
                        TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                        VerticalAlignment = VerticalAlignment.Center, MaxWidth = 900,
                    });
                    row.Children.Add(line);
                }

                if (_showAnswers) row.Children.Add(Answer($"答案：{s.Answer}"));
                inner.Children.Add(row);
            }
        }
        else if (it.Type == "collector.role")
        {
            foreach (var t in it.Turns)
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                row.Children.Add(new TextBlock
                {
                    Text = QText(t.No, t.Ask), FontSize = 13, FontWeight = FontWeight.SemiBold,
                    Foreground = AccentTheme.BrushOf("QInkBrush", "#1f2937"),
                    TextWrapping = TextWrapping.Wrap, LineHeight = 22,
                });
                if (_showAnswers)
                    row.Children.Add(Answer("正确应答：" + t.Answer));
                inner.Children.Add(row);
            }
        }
        else if (it.Type == "collector.read")
        {
            inner.Children.Add(new TextBlock
            {
                Text = it.Passage, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 24,
                Margin = new Thickness(0, 4, 0, 0),
            });
            if (!string.IsNullOrEmpty(it.Translate))
                inner.Children.Add(Info("译文：" + it.Translate));
        }
        else if (it.Type == "collector.fill")
        {
            inner.Children.Add(new TextBlock
            {
                Text = it.Passage, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 24,
                Margin = new Thickness(0, 4, 0, 0),
            });
            if (it.Blanks.Count > 0)
            {
                var txt = string.Join('；', it.Blanks.ConvertAll(b => $"第{b.Key}空 → {b.Value}"));
                inner.Children.Add(_showAnswers ? Answer("填空答案：" + txt) : Block("（本题为填空，答案已隐藏）"));
            }
        }
        else if (it.Type == "collector.picture")
        {
            inner.Children.Add(new TextBlock
            {
                Text = it.Passage, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 24,
                Margin = new Thickness(0, 4, 0, 0),
            });
            if (!string.IsNullOrEmpty(it.Keypoint))
                inner.Children.Add(Info("要点：" + it.Keypoint));
            int j = 1;
            foreach (var m in it.Models)
            {
                inner.Children.Add(_showAnswers ? Answer($"范例{j}：" + m) : Block($"范例{j}：（答案已隐藏）"));
                j++;
            }
        }
        else if (!string.IsNullOrEmpty(it.Passage))
        {
            inner.Children.Add(new TextBlock
            {
                Text = it.Passage, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 24,
                Margin = new Thickness(0, 4, 0, 0),
            });
            if (!string.IsNullOrEmpty(it.Translate))
                inner.Children.Add(Info("译文：" + it.Translate));
        }

        body.Children.Add(inner);
        card.Child = body;
        PaperStack.Children.Add(card);
    }

    static string QText(string no, string text)
    {
        var n = (no ?? "").Trim();
        var t = (text ?? "").Trim();
        if (t.Length == 0) return n;
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^[0-9]{1,3}\s*[.、．)）]"))
            return t;
        return n.Length == 0 ? t : n + ". " + t;
    }

    static string OText(string mc, string text)
    {
        var m = (mc ?? "").Trim();
        var t = (text ?? "").Trim();
        if (m.Length == 0 || t.Length == 0) return t;
        if (t.Length > m.Length && t.StartsWith(m, StringComparison.Ordinal)
            && ".、．)）:：".IndexOf(t[m.Length]) >= 0)
            return t.Substring(m.Length + 1).Trim();
        return t;
    }

    static string OFull(string mc, string text)
    {
        var m = (mc ?? "").Trim();
        var t = (text ?? "").Trim();
        if (m.Length == 0 || t.Length == 0) return t;
        if (t.Length > m.Length && t.StartsWith(m, StringComparison.Ordinal)
            && ".、．)）:：".IndexOf(t[m.Length]) >= 0) return t;
        return m + ". " + t;
    }

    static Border Answer(string text) => new()
    {
        Background = AccentTheme.BrushOf("AnswerBgBrush", "#F0FDF4"), CornerRadius = new CornerRadius(6),
        BorderBrush = AccentTheme.BrushOf("AnswerBarBrush", "#34D399"), BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 9, 0, 0),
        Child = new TextBlock
        {
            Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = AccentTheme.BrushOf("AnswerFgBrush", "#047857"),
            TextWrapping = TextWrapping.Wrap, LineHeight = 20,
        },
    };

    static Border Block(string text) => new()
    {
        Background = AccentTheme.BrushOf("HiddenBgBrush", "#F4F6F9"), CornerRadius = new CornerRadius(6),
        BorderBrush = AccentTheme.BrushOf("BlockBarBrush", "#CBD5E1"), BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 8, 0, 0),
        Child = new TextBlock
        {
            Text = text, FontSize = 12, Foreground = AccentTheme.BrushOf("HiddenFgBrush", "#6b7280"),
            TextWrapping = TextWrapping.Wrap, LineHeight = 20,
        },
    };

    static Border Info(string text) => new()
    {
        Background = AccentTheme.BrushOf("BlockBgBrush", "#F8FAFC"), CornerRadius = new CornerRadius(6),
        BorderBrush = AccentTheme.BrushOf("BlockBarBrush", "#CBD5E1"), BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 8, 0, 0),
        Child = new TextBlock
        {
            Text = text, FontSize = 12, Foreground = AccentTheme.BrushOf("BlockFgBrush", "#475569"),
            TextWrapping = TextWrapping.Wrap, LineHeight = 20,
        },
    };

    void FollowViewportWidth(Image img)
    {
        void ApplyMax()
        {
            double vw = PaperScroll.Viewport.Width;
            if (vw > 0) img.MaxWidth = Math.Max(180, vw - 56);
        }

        EventHandler<AvaloniaPropertyChangedEventArgs> h = (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty) ApplyMax();
        };

        ApplyMax();
        PaperScroll.PropertyChanged += h;
        img.DetachedFromVisualTree += (_, _) => PaperScroll.PropertyChanged -= h;
    }

    static Border BrokenImage()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        sp.Children.Add(new Icon { Kind = Icon.Image, Size = 15, Fill = AccentTheme.BrushOf("BrokenIconBrush", "#b0b8c3") });
        sp.Children.Add(new TextBlock
        {
            Text = "题目图片解码失败（内容包可能不完整）", FontSize = 11,
            Foreground = AccentTheme.BrushOf("BrokenFgBrush", "#8a94a6"), VerticalAlignment = VerticalAlignment.Center,
        });
        return new Border
        {
            Background = AccentTheme.BrushOf("HiddenBgBrush", "#f4f6f9"), CornerRadius = new CornerRadius(7),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 4, 0, 6),
            Child = sp,
        };
    }

    static void CopyItem(PaperItem it, int idx)
    {
        var win = TopWindow();
        if (win == null) return;
        var text = ItemText(it, idx);
        try
        {
            var clip = TopLevel.GetTopLevel(win)?.Clipboard;
            if (clip != null) clip.SetTextAsync(text);
        }
        catch { }
        Toast.Show("本题文本已复制，可直接粘贴保存", ToastKind.Ok);
    }

    static string ItemText(PaperItem it, int idx)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"【{it.Label}】第 {idx} 题");
        if (!string.IsNullOrEmpty(it.Stem)) sb.AppendLine(it.Stem);
        if (!string.IsNullOrEmpty(it.Passage)) sb.AppendLine(it.Passage);
        foreach (var s in it.Subs)
        {
            sb.AppendLine(QText(s.No, s.Nr));
            foreach (var o in s.Options) sb.AppendLine("    " + OFull(o.Mc, o.Nr));
            if (!string.IsNullOrEmpty(s.Answer)) sb.AppendLine($"    答案：{s.Answer}");
        }
        foreach (var t in it.Turns)
        {
            sb.AppendLine(QText(t.No, t.Ask));
            if (!string.IsNullOrEmpty(t.Answer)) sb.AppendLine($"    正确应答：{t.Answer}");
        }
        if (!string.IsNullOrEmpty(it.Keypoint)) sb.AppendLine("要点：" + it.Keypoint);
        int j = 1;
        foreach (var m in it.Models) sb.AppendLine($"范例{j++}：{m}");
        foreach (var b in it.Blanks) sb.AppendLine($"第{b.Key}空：{b.Value}");
        return sb.ToString().Trim();
    }

    static void PlayAudio(MediaRef media)
    {
        var win = TopWindow();
        try
        {
            var bytes = media.Pack.Read(media.Name);
            if (bytes == null || bytes.Length == 0)
            {
                if (win != null) SimpleDialog.Show(win, "无法播放", "音频数据为空，或该段音频解密失败。", yesNo: false);
                return;
            }

            MediaBar bar = MediaBar.Instance;
            if (bar == null)
            {
                if (win != null) SimpleDialog.Show(win, "无法播放", "播放器未就绪。", yesNo: false);
                return;
            }

            string err = bar.PlayBytes(bytes, media.Name);
            if (err == null) win?.Activate();
            if (err != null && win != null)
                SimpleDialog.Show(win, "无法播放", err + "\n\n说明：内置播放器支持 MP3 / WAV / M4A。", yesNo: false);
        }
        catch (Exception ex)
        {
            if (win != null) SimpleDialog.Show(win, "播放失败", "播放失败：" + ex.Message, yesNo: false);
        }
    }

    public async Task<bool> AskAndExport(Window owner, string defaultName, Func<string, bool> export)
    {
        var storage = owner.StorageProvider;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出 HTML 试卷",
            SuggestedFileName = defaultName,
            FileTypeChoices = new[] { new FilePickerFileType("HTML 试卷") { Patterns = new[] { "*.html" } } },
            DefaultExtension = ".html",
        });
        if (file == null) return false;

        var path = file.Path.LocalPath;
        bool ok = export(path);
        if (ok) _lastExport = path;
        return ok;
    }

    public event Action OnExport;
    public event Action OnRescan;
    public event Action OnDirBrowse;
    public event Action OnDirSave;
}
