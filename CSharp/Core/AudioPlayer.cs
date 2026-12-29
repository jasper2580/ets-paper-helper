using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EtsPaperHelper.Core;

internal static class AudioPlayer
{
    const string Alias = "etsmedia";

    [DllImport("winmm.dll", CharSet = CharSet.Auto, EntryPoint = "mciSendString")]
    static extern int MciSend(string cmd, StringBuilder buf, int bufLen, IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    static extern int GetShortPathName(string lpszPath, StringBuilder lpszBuf, int cchBuffer);

    public enum State { Idle, Playing, Paused, Stopped, Error }

    static string _path = "";
    static bool _opened;
    static int _volume = 700;
    static int _lastPosition;
    static bool _finishedFired;

    public static bool IsOpen => _opened;
    public static string Source => _path;

    public static event Action Finished;

    static int Send(string cmd)
    {
        var sb = new StringBuilder(128);
        return MciSend(cmd, sb, sb.Capacity, IntPtr.Zero);
    }

    static string Query(string cmd)
    {
        var sb = new StringBuilder(128);
        MciSend(cmd, sb, sb.Capacity, IntPtr.Zero);
        return sb.ToString().Trim();
    }

    public static string ShortPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        var shortPath = new StringBuilder(260);
        int r = GetShortPathName(path, shortPath, shortPath.Capacity);
        return r > 0 ? shortPath.ToString() : path;
    }

    static string TypeOf(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".wav" || ext == ".wave" || ext == ".aiff")
            return "waveaudio";
        if (ext == ".m4a" || ext == ".aac" || ext == ".mp4")
            return "mpegvideo";
        return "mpegvideo";
    }

    public static string Load(string path, bool autoPlay = true)
    {
        Close();
        if (!File.Exists(path)) return "音频文件不存在";

        _path = path;
        _lastPosition = 0;
        _finishedFired = false;

        string sp = ShortPath(path);
        int rc = Send($"open \"{sp}\" type {TypeOf(path)} alias {Alias}");
        if (rc != 0) return Describe(rc);
        _opened = true;

        Send($"set {Alias} volume to {_volume}");
        SetVolume(_volume);
        if (autoPlay) Start();
        return null;
    }

    public static void Start()
    {
        if (!_opened) return;
        if (Query($"status {Alias} mode") == "paused" && _lastPosition > 0)
            Send($"seek {Alias} to {_lastPosition}");
        Send($"play {Alias}");
    }

    public static void Pause()
    {
        if (!_opened) return;
        Send($"pause {Alias}");
    }

    public static void Stop()
    {
        if (!_opened) return;
        Send($"stop {Alias}");
        _lastPosition = 0;
    }

    public static void Close()
    {
        if (_opened)
        {
            Send($"stop {Alias}");
            Send($"close {Alias}");
            _opened = false;
        }
        _lastPosition = 0;
        _finishedFired = false;
    }

    public static State Current
    {
        get
        {
            if (!_opened) return State.Idle;
            var m = Query($"status {Alias} mode");
            if (m == "playing") { _finishedFired = false; return State.Playing; }
            if (m == "paused") return State.Paused;
            if (m == "stopped" || m == "not ready")
            {
                if (_finishedFired) return State.Stopped;
                _finishedFired = true;
                try { Finished?.Invoke(); } catch { }
                return State.Stopped;
            }
            return State.Idle;
        }
    }

    public static int LengthMs
    {
        get { if (!_opened) return 0; int.TryParse(Query($"status {Alias} length"), out var v); return v; }
    }

    public static int PositionMs
    {
        get { if (!_opened) return 0; int.TryParse(Query($"status {Alias} position"), out var v); return v; }
    }

    public static void SeekTo(int ms)
    {
        if (!_opened) return;
        _lastPosition = ms;
        Send($"seek {Alias} to {ms}");
    }

    public static void SetVolume(int percent)
    {
        _volume = Math.Clamp(percent * 10, 0, 1000);
        if (_opened) Send($"set {Alias} volume to {_volume}");
    }

    public static int GetVolume() => _volume / 10;

    static string Describe(int err) => err switch
    {
        0 => null,
        256 => "MCI 打开失败：音频格式不受支持（仅支持 MP3 / WAV / M4A）",
        257 => "MCI 设备忙：请稍后再试",
        274 => "MCI 命令无效",
        _ => "MCI 错误码 " + err,
    };
}
