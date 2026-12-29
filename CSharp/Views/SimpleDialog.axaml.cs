using System;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace EtsPaperHelper.Views;

internal sealed partial class SimpleDialog : Window
{
    readonly TaskCompletionSource<bool> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Action _onExtra;

    public SimpleDialog()
    {
        InitializeComponent();
        BtnYes.Click += (_, _) => _tcs.TrySetResult(true);
        BtnNo.Click += (_, _) => _tcs.TrySetResult(false);
        BtnExtra.Click += (_, _) => _onExtra?.Invoke();
    }

    public static Task<bool> Show(Window owner, string title, string message,
                                  bool yesNo = true, string yesText = "确定", string noText = "取消",
                                  Action onExtra = null, string extraText = "打开文件夹")
    {
        var dlg = new SimpleDialog();
        dlg.MsgText.Text = message;
        dlg.Title = title;
        dlg.HdTitle.Text = title;
        dlg.BtnYes.Content = yesText;
        dlg.BtnNo.Content = noText;
        dlg._onExtra = onExtra;
        dlg.BtnExtra.IsVisible = onExtra != null;

        if (onExtra != null)
        {
            dlg.BtnNo.IsVisible = false;
            dlg.BtnYes.IsDefault = true;
            dlg.BtnYes.IsCancel = false;
        }
        else if (yesNo)
        {
            dlg.BtnYes.Content = yesText;
            dlg.BtnNo.IsVisible = true;
            dlg.BtnNo.Content = noText;
            dlg.BtnYes.IsDefault = true;
            dlg.BtnNo.IsCancel = true;
        }
        else
        {
            dlg.BtnNo.IsVisible = false;
            dlg.BtnYes.IsDefault = true;
            dlg.BtnYes.IsCancel = true;
        }

        dlg.Owner = owner;
        dlg.SizeToContent = SizeToContent.WidthAndHeight;
        dlg.Show();
        return dlg._tcs.Task.ContinueWith(t =>
        {
            dlg.Close();
            return t.Result;
        });
    }
}
