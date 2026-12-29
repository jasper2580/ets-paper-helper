using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace EtsPaperHelper.Views;

internal sealed class Palette
{
    public string Name;
    public string Label;
    public string Accent;
    public string Deep;
    public string Dark;
    public string Light;
    public string Soft;
}

internal static class AccentTheme
{
    static readonly List<Palette> All = new()
    {
        new Palette { Name = "blue",   Label = "蓝", Accent = "#2563EB", Deep = "#16275A", Dark = "#1E40AF", Light = "#60A5FA", Soft = "#EAF0FF" },
        new Palette { Name = "indigo", Label = "靛", Accent = "#4F46E5", Deep = "#1E1B6B", Dark = "#3730A3", Light = "#818CF8", Soft = "#EEF0FE" },
        new Palette { Name = "teal",   Label = "青", Accent = "#0D9488", Deep = "#0A3330", Dark = "#115E59", Light = "#5EEAD4", Soft = "#E4F5F2" },
    };

    const string Key = "accent";

    public static string Current { get; private set; } = "blue";

    public static List<Palette> Palettes => All;

    public static Palette Get(string name) => All.FirstOrDefault(p => p.Name == name) ?? All[0];

    public static void Load()
    {
        var v = AppCfg.Get(Key);
        if (!string.IsNullOrEmpty(v) && All.Any(p => p.Name == v))
        {
            Current = v;
            Apply(v);
        }
    }

    public static void Apply(string name)
    {
        var p = Get(name);
        Current = p.Name;
        AppCfg.Set(Key, p.Name);

        var res = Application.Current?.Resources;
        if (res == null) return;

        var hex = (string s) => (Color)Color.Parse(s);

        res["Accent"] = hex(p.Accent);
        res["AccentBrush"] = new SolidColorBrush(hex(p.Accent));
        res["AccentSoftBrush"] = new SolidColorBrush(hex(p.Soft));
        res["AccentTextBrush"] = new SolidColorBrush(hex(p.Dark));

        res["HeaderBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
    }

    public static IBrush BrushOf(string resourceKey, string fallbackHex = "#2563EB")
    {
        try
        {
            if (Application.Current?.Resources != null &&
                Application.Current.Resources.TryGetValue(resourceKey, out var v) &&
                v is IBrush b)
                return b;
        }
        catch { }
        return Brush.Parse(fallbackHex);
    }
}

internal static class AppCfg
{
    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ETSPaperViewer");
    static readonly string CfgFile = Path.Combine(Dir, "config.ini");

    public static string Get(string key)
    {
        try
        {
            if (!File.Exists(CfgFile)) return "";
            string hit = null;
            foreach (var raw in File.ReadAllLines(CfgFile))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                if (!raw.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                hit = raw.Substring(eq + 1).Trim();
            }
            return hit ?? "";
        }
        catch { }
        return "";
    }

    public static void Set(string key, string value)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var lines = new List<string>();
            if (File.Exists(CfgFile))
                foreach (var raw in File.ReadAllLines(CfgFile))
                {
                    int eq = raw.IndexOf('=');
                    if (eq > 0 && raw.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                        continue;
                    lines.Add(raw);
                }
            lines.Add(key + "=" + value);
            File.WriteAllLines(CfgFile, lines);
        }
        catch { }
    }
}

internal enum ToastKind { Info, Ok, Warn, Error }

internal static class Toast
{
    static readonly List<Border> Live = new();

    public static void Show(string text, ToastKind kind = ToastKind.Info, int ms = 2800)
    {
        var host = AppShell.ToastHost;
        if (host == null || string.IsNullOrEmpty(text)) return;

        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                Color c = kind switch
                {
                    ToastKind.Ok => Color.Parse("#10B981"),
                    ToastKind.Warn => Color.Parse("#F59E0B"),
                    ToastKind.Error => Color.Parse("#EF4444"),
                    _ => Color.Parse("#334155"),
                };

                var card = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = Brush.Parse("#E3E8EF"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(13, 10, 14, 10),
                    BoxShadow = BoxShadows.Parse("0 6 20 #14000026"),
                    Margin = new Thickness(0, 0, 0, 9),
                    Width = 340,
                    Opacity = 0,
                };
                card.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Border.OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
                };

                var mark = new Icon
                {
                    Kind = kind == ToastKind.Ok ? Icon.CheckCircle
                         : kind == ToastKind.Error ? Icon.Warning : Icon.Info,
                    Size = 16,
                    Fill = new SolidColorBrush(c),
                    VerticalAlignment = VerticalAlignment.Center,
                };

                var body = new TextBlock
                {
                    Text = text,
                    FontSize = 12.5,
                    Foreground = Brush.Parse("#0F172A"),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 19,
                    VerticalAlignment = VerticalAlignment.Center,
                };

                card.Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 9,
                    Children = { mark, body },
                };

                host.Children.Add(card);
                Live.Add(card);
                card.Opacity = 1;

                DispatcherTimer t = null;
                t = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Normal, (_, _) =>
                {
                    t.Stop();
                    card.Opacity = 0;

                    DispatcherTimer kill = null;
                    kill = new DispatcherTimer(TimeSpan.FromMilliseconds(220), DispatcherPriority.Normal, (_, _) =>
                    {
                        kill.Stop();
                        if (host.Children.Contains(card)) host.Children.Remove(card);
                        Live.Remove(card);
                    });
                    kill.Start();
                });
                t.Start();
            }
            catch { }
        });
    }

    public static void Clear()
    {
        var host = AppShell.ToastHost;
        if (host == null) return;
        foreach (var b in Live.ToArray()) host.Children.Remove(b);
        Live.Clear();
    }
}
