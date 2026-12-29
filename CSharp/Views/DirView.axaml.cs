using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Media;

namespace EtsPaperHelper.Views;

internal sealed class CandidateItem
{
    public string PathText { get; set; }
    public IBrush Mark { get; set; } = Brushes.Gray;
}

internal partial class DirView : UserControl
{
    readonly ObservableCollection<CandidateItem> _cands = new();

    public DirView()
    {
        InitializeComponent();

        CandList.ItemsSource = _cands;

        BtnBrowse.Click += (_, _) => Browse?.Invoke();
        BtnAuto.Click += (_, _) => AutoPick?.Invoke();
        BtnExit.Click += (_, _) => Exit?.Invoke();
        BtnEnter.Click += (_, _) => Enter?.Invoke();
        BtnBack.Click += (_, _) => Back?.Invoke();
        CandList.DoubleTapped += (_, _) => Pick?.Invoke();
        CandList.SelectionChanged += (_, _) => Pick?.Invoke();
        DirBox.KeyUp += (_, e) => { if (e.Key == Avalonia.Input.Key.Return) Input?.Invoke(); };
        DirBox.LostFocus += (_, _) => Input?.Invoke();

        SizeChanged += (_, e) => OnSizeChanged(e.NewSize.Width);
        OnSizeChanged(Bounds.Width);
    }

    void OnSizeChanged(double w)
    {
        if (Steps != null) Steps.IsVisible = w >= 880;
    }

    public string Text
    {
        get => DirBox.Text;
        set => DirBox.Text = value;
    }

    public void SetCandidates(IEnumerable<(string Path, bool HasPacks)> list)
    {
        _cands.Clear();
        foreach (var (p, ok) in list)
            _cands.Add(new CandidateItem
            {
                PathText = p,
                Mark = ok ? Brushes.ForestGreen : Brushes.Gray,
            });
        if (_cands.Count > 0) CandList.SelectedIndex = 0;
    }

    public void SetStatus(string msg, bool ok)
    {
        Tip.Text = msg;
        Tip.Foreground = ok ? Brushes.ForestGreen : Brushes.Crimson;
        Tip.IsVisible = true;
    }

    public void SelectFirst()
    {
        if (CandList.Items.Count > 0) CandList.SelectedIndex = 0;
    }

    public string SelectedPath()
    {
        if (CandList.SelectedItem is not CandidateItem c) return "";
        return c?.PathText ?? "";
    }

    public event Action Browse;
    public event Action AutoPick;
    public event Action Exit;
    public event Action Enter;
    public event Action Back;
    public event Action Pick;
    public event Action Input;
}
