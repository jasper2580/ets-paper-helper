using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Styling;
using APath = Avalonia.Controls.Shapes.Path;

namespace EtsPaperHelper.Views;

internal sealed class Icon : UserControl
{
    public const string Play = "play";
    public const string Pause = "pause";
    public const string Stop = "stop";
    public const string Prev = "prev";
    public const string Next = "next";
    public const string Refresh = "refresh";
    public const string Settings = "settings";
    public const string Folder = "folder";
    public const string Search = "search";
    public const string Check = "check";
    public const string CheckCircle = "checkCircle";
    public const string Close = "close";
    public const string Plus = "plus";
    public const string Minus = "minus";
    public const string Menu = "menu";
    public const string ChevronLeft = "chevronLeft";
    public const string ChevronRight = "chevronRight";
    public const string ChevronUp = "chevronUp";
    public const string ChevronDown = "chevronDown";
    public const string Volume = "volume";
    public const string VolumeOff = "volumeOff";
    public const string Music = "music";
    public const string Image = "image";
    public const string Export = "export";
    public const string Print = "print";
    public const string Help = "help";
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Eye = "eye";
    public const string EyeOff = "eyeOff";
    public const string Copy = "copy";
    public const string OpenInNew = "openInNew";

    public const string Spark = "spark";
    public const string Bulb = "bulb";
    public const string Shield = "shield";
    public const string Layers = "layers";
    public const string Palette = "palette";
    public const string Moon = "moon";
    public const string Sun = "sun";
    public const string ArrowRight = "arrowRight";
    public const string Keyboard = "keyboard";
    public const string Doc = "doc";
    public const string Clock = "clock";
    public const string Lock = "lock";
    public const string List = "list";
    public const string Inbox = "inbox";
    public const string Close2 = "close2";
    public const string Wave = "wave";

    static readonly Dictionary<string, string> Geos = new(StringComparer.Ordinal)
    {
        [Play]         = "M8 5v14l11-7z",
        [Pause]        = "M6 19h4V5H6v14zm8-14v14h4V5h-4z",
        [Stop]         = "M6 6h12v12H6z",
        [Prev]         = "M6 6h2v12H6zm3.5 6L20 18V6z",
        [Next]         = "M16 6h2v12h-2zM6 6l8.5 6L6 18z",
        [Refresh]      = "M17.65 6.35A7.96 7.96 0 0 0 12 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08A5.99 5.99 0 0 1 12 18c-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z",
        [Settings]     = "M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.06-.94l2.03-1.58c.18-.14.23-.41.12-.61l-1.92-3.32c-.12-.22-.37-.29-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54c-.04-.24-.24-.41-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.06.94l-2.03 1.58c-.18.14-.23.41-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z",
        [Folder]       = "M10 4H4c-1.1 0-1.99.9-1.99 2L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2h-8l-2-2z",
        [Search]       = "M15.5 14h-.79l-.28-.27A6.471 6.471 0 0 0 16 9.5 6.5 6.5 0 1 0 9.5 16c1.61 0 3.09-.59 4.23-1.57l.27.28v.79l5 4.99L20.49 19l-4.99-5zm-6 0C7.01 14 5 11.99 5 9.5S7.01 5 9.5 5 14 7.01 14 9.5 11.99 14 9.5 14z",
        [Check]        = "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z",
        [CheckCircle]  = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm-2 15l-5-5 1.41-1.41L10 14.17l7.59-7.59L19 8l-9 9z",
        [Close]        = "M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z",
        [Plus]         = "M19 13h-6v6h-2v-6H5v-2h6V5h2v6h6v2z",
        [Minus]        = "M19 13H5v-2h14v2z",
        [Menu]         = "M3 18h18v-2H3v2zm0-5h18v-2H3v2zm0-7v2h18V6H3z",
        [ChevronLeft]  = "M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z",
        [ChevronRight] = "M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z",
        [ChevronUp]    = "M7.41 15.41L12 10.83l4.59 4.58L18 14.17l-6-6-6 6z",
        [ChevronDown]  = "M7.41 8.59L12 13.17l4.59-4.58L18 10l-6 6-6-6z",
        [Volume]       = "M3 9v6h4l5 5V4L7 9H3zm13.5 3c0-1.77-1.02-3.29-2.5-4.03v8.05c1.48-.73 2.5-2.25 2.5-4.02zM14 3.23v2.06c2.89.86 5 3.54 5 6.71s-2.11 5.85-5 6.71v2.06c4.01-.91 7-4.49 7-8.77s-2.99-7.86-7-8.77z",
        [VolumeOff]    = "M4.27 3L3 4.27 7.73 9H3v6h4l5 5v-6.73l4.25 4.25c-.67.52-1.42.93-2.25 1.18v2.06c1.38-.31 2.63-.95 3.69-1.81L19.73 21 21 19.73 4.27 3zM12 4L9.91 6.09 12 8.18V4z",
        [Music]        = "M12 3v10.55c-.59-.34-1.27-.55-2-.55-2.21 0-4 1.79-4 4s1.79 4 4 4 4-1.79 4-4V7h4V3h-6z",
        [Image]        = "M21 19V5c0-1.1-.9-2-2-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2zM8.5 13.5l2.5 3.01L14.5 12l4.5 6H5l3.5-4.5z",
        [Export]       = "M19 9h-4V3H9v6H5l7 7 7-7zM5 18v2h14v-2H5z",
        [Print]        = "M19 8H5c-1.66 0-3 1.34-3 3v6h4v4h12v-4h4v-6c0-1.66-1.34-3-3-3zm-3 11H8v-5h8v5zm3-7c-.55 0-1-.45-1-1s.45-1 1-1 1 .45 1 1-.45 1-1 1zm-1-9H6v4h12V3z",
        [Help]         = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 17h-2v-2h2v2zm2.07-7.75l-.9.92C13.45 12.9 13 13.5 13 15h-2v-.5c0-1.1.45-2.1 1.17-2.83l1.24-1.26c.37-.36.59-.86.59-1.41 0-1.1-.9-2-2-2s-2 .9-2 2H8c0-2.21 1.79-4 4-4s4 1.79 4 4c0 .88-.36 1.68-.93 2.25z",
        [Info]         = "M11 15h2v2h-2zm0-8h2v6h-2zm1-9C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm0 18c-4.41 0-8-3.59-8-8s3.59-8 8-8 8 3.59 8 8-3.59 8-8 8z",
        [Warning]      = "M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z",
        [Eye]          = "M12 4.5C7 4.5 2.73 7.61 1 12c1.73 4.39 6 7.5 11 7.5s9.27-3.11 11-7.5c-1.73-4.39-6-7.5-11-7.5zM12 17c-2.76 0-5-2.24-5-5s2.24-5 5-5 5 2.24 5 5-2.24 5-5 5zm0-8c-1.66 0-3 1.34-3 3s1.34 3 3 3 3-1.34 3-3-1.34-3-3-3z",
        [EyeOff]       = "M12 6.5c2.77 0 5.2 1.48 6.5 3.7l-1.5 1.33C16.4 9.4 14.2 8 12 8c-1.37 0-2.63.55-3.6 1.45l-.01-.01-3.9 3.9A9.99 9.99 0 0 0 12 17c3.8 0 7.1-2.1 8.8-5.2l1.5 1.33C20.1 15.5 16.5 19 12 19c-4.7 0-8.7-3.2-9.8-7.5l.01-.02C2.7 8.1 6.9 4 12 4z",
        [Copy]         = "M16 1H4c-1.1 0-2 .9-2 2v14h2V3h12V1zm3 4H8c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h11c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2z",
        [OpenInNew]    = "M19 19H5V5h7V3H5c-1.11 0-2 .9-2 2v14c0 1.1.89 2 2 2h14c1.1 0 2-.9 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z",

        [Spark]        = "M11.99 2L14 9l-6.01 6.04 1.97 6.96L22 11.98 15 10l-3.01-8z",
        [Bulb]         = "M9 21c0 .55.45 1 1 1h4c.55 0 1-.45 1-1v-1H9v1zm3-19C8.14 2 5 5.14 5 9c0 2.38 1.19 4.47 3 5.74V17c0 .55.45 1 1 1h6c.55 0 1-.45 1-1v-2.26c1.81-1.27 3-3.36 3-5.74 0-3.86-3.14-7-7-7z",
        [Shield]       = "M12 1L3 5v6c0 5.55 3.84 10.74 9 12 5.16-1.26 9-6.45 9-12V5l-9-4zm-1 17l-4.2-4.2 1.4-1.4 2.8 2.8 5.6-5.6 1.4 1.4-7 7z",
        [Layers]       = "M11.99 18.54l-7.37-5.73L3 14.07l9 7 9-7-1.63-1.27-6.37 4.94zM12 16l7.36-5.73L21 9l-9-7-9 7 1.63 1.27L12 16z",
        [Palette]      = "M12 3c-4.97 0-9 4.03-9 9s4.03 9 9 9c.83 0 1.5-.67 1.5-1.5 0-.39-.15-.74-.39-1.01-.23-.26-.38-.61-.38-.99 0-.83.67-1.5 1.5-1.5H16c2.76 0 5-2.24 5-5 0-4.42-4.03-8-9-8zm-5.5 9c-.83 0-1.5-.67-1.5-1.5S5.67 9 6.5 9 8 9.67 8 10.5 7.33 12 6.5 12zm3-4C8.67 8 8 7.33 8 6.5S8.67 5 9.5 5s1.5.67 1.5 1.5S10.33 8 9.5 8zm5 0c-.83 0-1.5-.67-1.5-1.5S13.67 5 14.5 5s1.5.67 1.5 1.5S15.33 8 14.5 8zm3 4c-.83 0-1.5-.67-1.5-1.5S16.67 9 17.5 9s1.5.67 1.5 1.5-.67 1.5-1.5 1.5z",
        [Moon]         = "M12.3 4.9c.4-.2.6-.7.4-1.1-.2-.4-.7-.6-1.1-.4C6.8 5 4 8.3 4 12s2.8 7 7 7c3 0 5.6-1.9 6.6-4.6.2-.4 0-.9-.4-1.1s-.9 0-1.1.4c-.6 1.6-2.1 2.7-3.9 2.7-2.3 0-4.1-1.9-4.1-4.2s1.8-4.2 4.2-4.2c.5 0 1 .1 1.4.2z",
        [Sun]          = "M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10zm0 8a3 3 0 1 1 0-6 3 3 0 0 1 0 6zm-1-13h2v3h-2V2zm0 17h2v3h-2v-3zM2 11h3v2H2v-2zm17 0h3v2h-3v-2zM5.6 4.9l1.4-1.4 2.1 2.1-1.4 1.4-2.1-2.1zm9.3 9.3l1.4-1.4 2.1 2.1-1.4 1.4-2.1-2.1zm1.4-9.3l-2.1 2.1 1.4 1.4 2.1-2.1-1.4-1.4zM7.1 15.4l-2.1 2.1 1.4 1.4 2.1-2.1-1.4-1.4z",
        [ArrowRight]   = "M12 4l-1.41 1.41L16.17 11H4v2h12.17l-5.58 5.59L12 20l8-8z",
        [Keyboard]     = "M20 5H4c-1.1 0-1.99.9-1.99 2L2 17c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm-9 3h2v2h-2V8zm0 3h2v2h-2v-2zM8 8h2v2H8V8zm0 3h2v2H8v-2zm-1 2H5v-2h2v2zm0-3H5V8h2v2zm9 7H8v-2h8v2zm0-4h-2v-2h2v2zm0-3h-2V8h2v2zm3 3h-2v-2h2v2zm0-3h-2V8h2v2z",
        [Doc]          = "M14 2H6c-1.1 0-1.99.9-1.99 2L4 20c0 1.1.89 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z",
        [Clock]        = "M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z",
        [Lock]         = "M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zM9 6c0-1.66 1.34-3 3-3s3 1.34 3 3v2H9V6zm9 14H6V10h12v10zm-6-3.5c1.38 0 2.5-1.12 2.5-2.5S13.38 12 12 12s-2.5 1.12-2.5 2.5 1.12 2.5 2.5 2.5z",
        [List]         = "M3 13h2v-2H3v2zm0 4h2v-2H3v2zm0-8h2V7H3v2zm4 4h14v-2H7v2zm0 4h14v-2H7v2zM7 7v2h14V7H7z",
        [Inbox]        = "M19 3H4.99c-1.11 0-1.98.89-1.98 2L3 19c0 1.1.88 2 1.99 2H19c1.1 0 2-.9 2-2V5c0-1.11-.9-2-2-2zm0 12h-4c0 1.66-1.35 3-3 3s-3-1.34-3-3H4.99V5H19v10z",
        [Close2]       = "M18.3 5.71L12 12.01l-6.3-6.3-1.41 1.41 6.3 6.3-6.3 6.3 1.41 1.41 6.3-6.3 6.3 6.3 1.41-1.41-6.3-6.3 6.3-6.3z",
        [Wave]         = "M3 10h2.5v4H3zm4.5-5.5H10v15H7.5zm4.5-1.5H15v18h-3zM15 8h2.5v8H15zM18.5 10.5H21v3h-2.5z",
    };

    readonly APath _path;

    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<Icon, string>(nameof(Kind), defaultValue: "info");
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(Size), defaultValue: 16d);
    public static readonly StyledProperty<IBrush> FillProperty =
        AvaloniaProperty.Register<Icon, IBrush>(nameof(Fill));

    public string Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value ?? "info");
    }

    public double Size
    {
        get => GetValue(SizeProperty);
        set
        {
            SetValue(SizeProperty, value);
            Width = Height = Math.Max(6, value);
        }
    }

    public IBrush Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Icon()
    {
        _path = new APath
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        _path.Fill = Brushes.Black;
        Width = 16;
        Height = 16;
        Content = _path;

        KindProperty.Changed.AddClassHandler<Icon>((_, _) => ApplyKind());
        FillProperty.Changed.AddClassHandler<Icon>((_, _) => ApplyFill());
        SizeProperty.Changed.AddClassHandler<Icon>((_, _) => { Width = Height = Size; });
        ApplyKind();
        ApplyFill();
    }

    void ApplyKind()
    {
        var kind = Kind;
        if (string.IsNullOrEmpty(kind)) kind = Info;
        if (!Geos.TryGetValue(kind, out var geo))
        {
            Geos.TryGetValue(Info, out geo);
        }
        try { _path.Data = Geometry.Parse(geo); }
        catch { _path.Data = null; }
    }

    void ApplyFill() => _path.Fill = Fill ?? Brushes.Black;
}
