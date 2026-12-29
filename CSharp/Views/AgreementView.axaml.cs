using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace EtsPaperHelper.Views;

internal partial class AgreementView : UserControl
{
    public AgreementView()
    {
        InitializeComponent();

        BtnDisagree.Click += (_, _) => OnDisagree?.Invoke();
        BtnAgree.Click += (_, _) => OnAgree?.Invoke();
        BtnHelp.Click += (_, _) => OnHelp?.Invoke();

        SizeChanged += (_, e) => OnSizeChanged(e.NewSize.Width);
        OnSizeChanged(Bounds.Width);
    }

    void OnSizeChanged(double w)
    {
        if (w <= 0) return;

        bool narrow = w < 700;
        Grid.SetRow(FootBtns, narrow ? 1 : 0);
        Grid.SetColumn(FootBtns, narrow ? 0 : 1);
        Grid.SetColumnSpan(FootBtns, narrow ? 2 : 1);
        FootBtns.HorizontalAlignment = narrow
            ? Avalonia.Layout.HorizontalAlignment.Left
            : Avalonia.Layout.HorizontalAlignment.Right;

        AgreeCb.Margin = new Avalonia.Thickness(0, 0, 0, narrow ? 9 : 0);

        if (Steps != null) Steps.IsVisible = w >= 880;
    }

    public bool Agreed
    {
        get => AgreeCb.IsChecked == true;
        set => AgreeCb.IsChecked = value;
    }

    public event Action OnDisagree;
    public event Action OnAgree;
    public event Action OnHelp;
}
