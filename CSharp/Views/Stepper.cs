using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace EtsPaperHelper.Views;

internal sealed class Stepper : UserControl
{
    public static readonly StyledProperty<int> CurrentProperty =
        AvaloniaProperty.Register<Stepper, int>(nameof(Current), defaultValue: 0);

    public int Current
    {
        get => GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    static readonly string[] Steps = { "协议", "目录", "看题" };

    readonly Panel[] _inner = new Panel[Steps.Length];
    readonly Border[] _dots = new Border[Steps.Length];
    readonly TextBlock[] _labels = new TextBlock[Steps.Length];
    readonly Border[] _links = new Border[Steps.Length - 1];

    public Stepper()
    {
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,Auto") };

        for (int i = 0; i < Steps.Length; i++)
        {
            int col = i * 2;

            if (i > 0)
            {
                var link = new Border
                {
                    Width = 30,
                    Height = 2,
                    CornerRadius = new CornerRadius(1),
                    Margin = new Thickness(6, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(link, col - 1);
                root.Children.Add(link);
                _links[i - 1] = link;
            }

            var slot = new Panel();
            _inner[i] = slot;

            var dot = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = slot,
            };
            _dots[i] = dot;

            var label = new TextBlock
            {
                Text = Steps[i],
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _labels[i] = label;

            var cell = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { dot, label },
            };
            Grid.SetColumn(cell, col);
            root.Children.Add(cell);
        }

        Content = root;
        CurrentProperty.Changed.AddClassHandler<Stepper>((_, _) => Sync());
        Sync();
    }

    void Sync()
    {
        IBrush accent = AccentTheme.BrushOf("AccentBrush", "#2563EB");

        for (int i = 0; i < _dots.Length; i++)
        {
            bool done = i < Current;
            bool now = i == Current;
            bool reached = done || now;

            _dots[i].Background = (IBrush)(reached ? accent : Brushes.Transparent);
            _dots[i].BorderBrush = (IBrush)(reached ? accent : Brush.Parse("#CBD5E1"));
            _dots[i].BorderThickness = new Thickness(1.5);

            _inner[i].Children.Clear();
            if (done)
                _inner[i].Children.Add(new Icon { Kind = Icon.Check, Size = 13, Fill = Brushes.White });
            else
                _inner[i].Children.Add(new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontSize = 11,
                    FontWeight = FontWeight.Bold,
                    Foreground = now ? Brushes.White : Brush.Parse("#94A3B8"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                });

            _labels[i].Foreground = (IBrush)(now ? Brush.Parse("#0F172A") : Brush.Parse("#94A3B8"));
            _labels[i].FontWeight = now ? FontWeight.SemiBold : FontWeight.Normal;
        }

        for (int i = 0; i < _links.Length; i++)
            _links[i].Background = (IBrush)(i < Current ? accent : Brush.Parse("#E2E8F0"));
    }
}
