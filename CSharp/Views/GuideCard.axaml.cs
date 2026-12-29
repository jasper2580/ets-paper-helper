using System;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EtsPaperHelper.Views;

internal sealed partial class GuideCard : UserControl
{
    public GuideCard()
    {
        InitializeComponent();
        BtnStart.Click += (_, _) => Dismiss();
        BtnClose.Click += (_, _) => Dismiss();
    }

    public event Action Dismissed;

    void Dismiss()
    {
        AppCfg.Set("seen_guide", "1");
        Root.Opacity = 0;

        DispatcherTimer timer = null;
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(240), DispatcherPriority.Normal, (_, _) =>
        {
            timer.Stop();
            IsVisible = false;
            Dismissed?.Invoke();
        });
        timer.Start();
    }
}
