using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using EtsPaperHelper.Core;

namespace EtsPaperHelper.Views;

internal sealed partial class MediaBar : UserControl
{
    public static MediaBar Instance { get; private set; }

    string _queuePath = "";
    string _displayName = "";
    bool _dragging;
    DispatcherTimer _timer;

    public MediaBar()
    {
        InitializeComponent();
        Instance = this;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(320), DispatcherPriority.Normal, Tick);
        _timer.Stop();

        SliderProgress.PointerPressed += (_, _) =>
        {
            if (!SliderProgress.IsEnabled) return;
            _dragging = true;
        };
        SliderProgress.PointerReleased += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            AudioPlayer.SeekTo((int)(SliderProgress.Value * AudioPlayer.LengthMs / 100.0));
            RefreshTime();
        };
        SliderProgress.PointerCaptureLost += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            AudioPlayer.SeekTo((int)(SliderProgress.Value * AudioPlayer.LengthMs / 100.0));
            RefreshTime();
        };

        SliderVolume.ValueChanged += (_, _) =>
        {
            if (!IsInitialized) return;
            AudioPlayer.SetVolume((int)SliderVolume.Value);
            RefreshSoundIcon();
        };

        // 播放条上直接滚轮调音量（滑条太窄不好拖）
        PointerWheelChanged += (_, e) =>
        {
            if (!AudioPlayer.IsOpen) return;
            SliderVolume.Value = Math.Clamp(SliderVolume.Value + (e.Delta.Y > 0 ? 5 : -5), 0, 100);
            e.Handled = true;
        };
    }


    void RefreshButtons()
    {
        var st = AudioPlayer.Current;
        BtnPlay.Content = new Icon
        {
            Kind = st == AudioPlayer.State.Playing ? Icon.Pause : Icon.Play,
            Size = 16,
            Fill = Brushes.White,
        };
        BtnStop.IsEnabled = st != AudioPlayer.State.Idle;
        BtnPrev.IsEnabled = st != AudioPlayer.State.Idle;
    }

    void RefreshSoundIcon()
    {
        bool muted = SliderVolume.Value <= 0;
        IconSound.Kind = muted ? Icon.VolumeOff : Icon.Volume;
        IconSound.Fill = muted ? Brushes.Gray : AccentTheme.BrushOf("Ink3Brush", "#93a4b8");
    }


    public string PlayBytes(byte[] bytes, string name)
    {
        if (bytes == null || bytes.Length == 0) return "音频数据为空";

        string ext = Path.GetExtension(name);
        if (string.IsNullOrEmpty(ext)) ext = ".mp3";

        StopPlayback();
        ReleaseTemp();

        string tmp = Path.Combine(Path.GetTempPath(), "ets_media_" + Guid.NewGuid().ToString("N") + ext);
        try
        {
            File.WriteAllBytes(tmp, bytes);

            // 先让 MCI 打开（autoPlay=false），再读真实时长；
            // MCI 读不到（个别容器探测失败）时才回退到头部估值
            string err = AudioPlayer.Load(tmp, false);
            if (err != null)
            {
                try { File.Delete(tmp); } catch { }
                return err;
            }

            int lenMs = AudioPlayer.LengthMs;
            if (lenMs <= 0) lenMs = GuessLengthMs(bytes, ext);

            _queuePath = tmp;
            _displayName = name;
            IsVisible = true;

            SliderProgress.Value = 0;
            SliderVolume.Value = AudioPlayer.GetVolume();
            LblName.Text = name;
            LblTime.Text = "00:00 / " + Fmt(lenMs);

            if (lenMs > 0)
            {
                SliderProgress.IsEnabled = true;
                AudioPlayer.SeekTo(0);
            }
            else
            {
                SliderProgress.IsEnabled = false;
            }

            AudioPlayer.Start();
            _timer.Start();
            RefreshButtons();
            RefreshSoundIcon();
            return null;
        }
        catch (Exception ex)
        {
            try { File.Delete(tmp); } catch { }
            return "解码失败：" + ex.Message;
        }
    }

    public void StopBar()
    {
        StopPlayback();
        _timer.Stop();
        IsVisible = false;
    }

    // 空格键快捷播放 / 暂停
    public void TogglePlayPause()
    {
        if (!AudioPlayer.IsOpen) return;
        if (AudioPlayer.Current == AudioPlayer.State.Playing) AudioPlayer.Pause();
        else AudioPlayer.Start();
        RefreshButtons();
    }

    void StopPlayback()
    {
        AudioPlayer.Close();
        RefreshButtons();
    }

    void ReleaseTemp()
    {
        if (string.IsNullOrEmpty(_queuePath)) return;
        var p = _queuePath;
        _queuePath = "";
        // MCI 关掉后文件才不占用，等一下再删
        Dispatcher.UIThread.Post(async () =>
        {
            await System.Threading.Tasks.Task.Delay(800);
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        });
    }


    void OnPlayPause(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var st = AudioPlayer.Current;
        if (st == AudioPlayer.State.Playing)
            AudioPlayer.Pause();
        else if (st == AudioPlayer.State.Paused)
            AudioPlayer.Start();
        else
            AudioPlayer.Start();
        RefreshButtons();
    }

    void OnStop(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        AudioPlayer.Stop();
        AudioPlayer.SeekTo(0);
        SliderProgress.Value = 0;
        RefreshTime();
        RefreshButtons();
    }

    void OnPrev(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        AudioPlayer.SeekTo(0);
        SliderProgress.Value = 0;
        RefreshTime();
    }

    void OnClose(object sender, Avalonia.Interactivity.RoutedEventArgs e) => StopBar();


    void Tick(object sender, EventArgs e)
    {
        if (!AudioPlayer.IsOpen) { _timer.Stop(); return; }

        int total = AudioPlayer.LengthMs;
        int pos = AudioPlayer.PositionMs;

        if (total > 0 && !_dragging)
            SliderProgress.Value = Math.Clamp(pos * 100.0 / total, 0, 100);

        RefreshTime();

        var st = AudioPlayer.Current;
        RefreshButtons();
        if (st == AudioPlayer.State.Stopped && !_dragging)
        {
            SliderProgress.Value = 0;
            RefreshTime();
        }
    }

    void RefreshTime()
    {
        int total = AudioPlayer.LengthMs;
        int pos = (int)(SliderProgress.Value * total / 100.0);
        LblTime.Text = Fmt(pos) + " / " + Fmt(total);
    }

    static string Fmt(int ms)
    {
        var s = Math.Max(0, ms) / 1000;
        return $"{s / 60:00}:{s % 60:00}";
    }

    static int GuessLengthMs(byte[] b, string ext)
    {
        try
        {
            if (ext.ToLowerInvariant() == ".wav" && b.Length > 44)
            {
                int rate = BitConverter.ToInt32(b, 24);
                int bits = BitConverter.ToInt16(b, 34);
                int ch = BitConverter.ToInt16(b, 22);
                int data = BitConverter.ToInt32(b, 40);
                double bytesPerSec = rate * (bits / 8) * ch;
                if (bytesPerSec > 0 && data > 0)
                    return (int)(data / bytesPerSec * 1000) + 300;
            }
            else if (b.Length > 128 && b[0] == 'I' && b[1] == 'D' && b[2] == '3')
            {
                int frames = b.Length / 417;
                return frames * 26;
            }
        }
        catch { }
        return 0;
    }
}
