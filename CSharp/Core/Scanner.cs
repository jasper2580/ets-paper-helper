using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EtsPaperHelper.Core;


internal sealed class MediaRef
{
    public string Name = "";
    public Pack Pack;
}

internal sealed class Option { public string Mc = ""; public string Nr = ""; }
internal sealed class SubQuestion
{
    public string No = ""; public string Nr = ""; public string Answer = "";
    public List<Option> Options = new();
}
internal sealed class Turn { public string No = ""; public string Ask = ""; public string Answer = ""; }

internal sealed class PaperItem
{
    public string Type = "";
    public string Label = "";
    public string Cid = "";
    public string Stem = "";
    public List<SubQuestion> Subs = new();
    public List<Turn> Turns = new();
    public string Passage = ""; public string Translate = ""; public string Keypoint = "";
    public List<KeyValuePair<string, string>> Blanks = new();
    public List<string> Models = new();
    public MediaRef Audio; public MediaRef Img;
}

internal sealed class TemplateInfo
{
    public List<string> Headings = new();
    public string Score = "";
    public List<string> Types = new();
}

internal sealed class SetData
{
    public string Id = "";
    public string Name = "";
    public string Sub = "";
    public List<PaperItem> Items = new();
    public TemplateInfo Tpl;
    public string Src = "";
}

internal sealed class Pack
{
    public readonly Dictionary<string, string> JsonText = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]> _bin = new(StringComparer.OrdinalIgnoreCase);
    readonly Func<string, byte[]> _reader;
    readonly HashSet<string> _names;

    public Pack(Func<string, byte[]> reader, IEnumerable<string> names)
    {
        _reader = reader;
        _names = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    public bool HasName(string name) => _names.Contains(name);

    public byte[] Read(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_bin.TryGetValue(name, out var hit)) return hit;
        byte[] data = null;
        try { data = _reader?.Invoke(name); } catch { data = null; }
        if (data != null) _bin[name] = data;
        return data;
    }

    public string Json(string file)
        => JsonText.TryGetValue(file, out var t) ? t : null;
}


internal static class Scanner
{
    static readonly string RoamingEts = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ETS");

    static readonly List<string> LogDirs = new()
    {
        @"C:\Program Files (x86)\ETS\logs",
        @"C:\Program Files\ETS\logs",
    };

    public static string ResourcesDirOf(string installDir)
    {
        if (string.IsNullOrEmpty(installDir)) return null;
        if (Path.GetFileName(Path.TrimEndingDirectorySeparator(installDir)).Equals(
                "resources", StringComparison.OrdinalIgnoreCase)) return installDir;
        return Path.Combine(installDir, "temp", "resources");
    }

    public static string LogsDirOf(string installDir)
        => string.IsNullOrEmpty(installDir) ? null : Path.Combine(installDir, "logs");


    static int InstallScore(string d)
    {
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) return -1;
        int s = 0;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(d));
        if (name.ToLower().Contains("ets") || name.Contains("听说")) s += 30;
        if (Directory.Exists(Path.Combine(d, "temp", "resources"))) s += 100;
        try
        {
            foreach (var fn in Directory.EnumerateFileSystemEntries(d))
            {
                var low = fn.ToLower();
                if (low.EndsWith(".exe") && (low.Contains("ets") || fn.Contains("听说"))) { s += 50; break; }
            }
        }
        catch { }
        if (s >= 30 && Directory.Exists(Path.Combine(d, "logs"))) s += 10;
        return s;
    }

    static IEnumerable<string> RegistryInstallDirs()
    {
        var dirs = new List<string>();
        var bases = new (Microsoft.Win32.RegistryHive hive, Microsoft.Win32.RegistryView view, string p)[]
        {
            (Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64,
             @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32,
             @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Microsoft.Win32.RegistryHive.CurrentUser,  Microsoft.Win32.RegistryView.Registry64,
             @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        };
        foreach (var (hive, view, path) in bases)
        {
            Microsoft.Win32.RegistryKey root;
            try { root = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view); }
            catch { continue; }
            using (root)
            {
                Microsoft.Win32.RegistryKey k;
                try { k = root.OpenSubKey(path); } catch { continue; }
                using (k)
                {
                    if (k == null) continue;
                    for (int i = 0; ; i++)
                    {
                        string sub;
                        try { sub = k.GetSubKeyNames()[i]; } catch { break; }
                        Microsoft.Win32.RegistryKey k2;
                        try { k2 = k.OpenSubKey(sub); } catch { continue; }
                        using (k2)
                        {
                            if (k2 == null) continue;
                            string dn = null, il = null;
                            try { dn = (string)k2.GetValue("DisplayName"); } catch { }
                            try { il = (string)k2.GetValue("InstallLocation"); } catch { }
                            if (dn != null && il != null && il.Trim().Length > 0
                                && (dn.Contains("ETS") || dn.Contains("听说") || dn.Contains("E听说")))
                                dirs.Add(il.Trim());
                        }
                    }
                }
            }
        }
        return dirs;
    }

    public static List<string> DetectInstallDirs()
    {
        var cands = new List<string>();
        void Add(string p) { if (!string.IsNullOrEmpty(p)) cands.Add(p); }

        foreach (var p in RegistryInstallDirs())
        {
            Add(p); Add(Path.Combine(p, "ETS")); Add(Path.Combine(p, "bin"));
        }
        foreach (var key in new[] { "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA", "APPDATA", "SystemDrive" })
        {
            var baseDir = Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrEmpty(baseDir)) continue;
            Add(baseDir);
            Add(Path.Combine(baseDir, "ETS"));
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(baseDir))
                {
                    Add(sub); Add(Path.Combine(sub, "ETS"));
                }
            }
            catch { }
        }
        foreach (var ch in "CDEFGHIJKLMNOP")
        {
            var drv = ch + ":\\";
            if (!Directory.Exists(drv)) continue;
            foreach (var sub in new[] { "Program Files", "Program Files (x86)" }) Add(Path.Combine(drv, sub));
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(drv))
                {
                    var low = Path.GetFileName(sub).ToLower();
                    if (low.Contains("ets") || Path.GetFileName(sub).Contains("听说"))
                    {
                        Add(sub); Add(Path.Combine(sub, "ETS"));
                    }
                }
            }
            catch { }
        }
        try
        {
            var here = AppContext.BaseDirectory;
            Add(here); Add(Path.Combine(here, "ETS")); Add(Path.Combine(here, "bin"));
        }
        catch { }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scored = new List<KeyValuePair<int, string>>();
        foreach (var c in cands)
        {
            if (!Directory.Exists(c)) continue;
            string full;
            try { full = Path.GetFullPath(c); } catch { continue; }
            if (!seen.Add(full)) continue;
            scored.Add(new KeyValuePair<int, string>(InstallScore(full), full));
        }
        var arr = scored.OrderByDescending(x => x.Key).ToList();
        return arr.Where(x => x.Key >= 12).Select(x => x.Value).ToList();
    }

    public static (bool Ok, string Msg) DirReport(string d)
    {
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) return (false, "目录不存在");
        var rd = ResourcesDirOf(d);
        if (!string.IsNullOrEmpty(rd) && Directory.Exists(rd))
        {
            int nsets = 0, nzip = 0;
            try
            {
                foreach (var sid in Directory.EnumerateDirectories(rd))
                {
                    nsets++;
                    try
                    {
                        nzip += Directory.EnumerateFiles(sid, "*.zip").Count();
                    }
                    catch { }
                }
            }
            catch { }
            if (nsets > 0)
                return (true, $"已找到内容包目录 temp\\resources：{nsets} 组 / {nzip} 个加密 zip（共 {nzip} 个待解密）");
            return (true, "是安装目录（有 temp\\resources），但里面还没有内容包。请先打开一套卷子，等客户端下载完再扫描");
        }
        var lg = LogsDirOf(d);
        if (!string.IsNullOrEmpty(lg) && Directory.Exists(lg))
            return (true, "是安装目录（有 logs），但没找到 temp\\resources。先做过一套题再扫描");
        return (false, "这个目录既没有 temp\\resources 内容包也没有 logs，不是 ETS 安装目录，请重选");
    }


    static readonly Dictionary<string, (string Title, string Unit, string Column)> CatalogCache =
        new(StringComparer.Ordinal);

    public static int LogEmptyFiles;

    public static int NumberedSets;

    static string _cacheResFp;
    static string _cacheNameFp;
    static List<SetData> _cacheSets;
    static int _cacheOk;

    static string FingerprintResources(string resourcesDir)
    {
        if (string.IsNullOrEmpty(resourcesDir) || !Directory.Exists(resourcesDir)) return null;
        var sb = new StringBuilder();
        try
        {
            foreach (var sid in Directory.EnumerateDirectories(resourcesDir).OrderBy(x => x, StringComparer.Ordinal))
            {
                sb.Append(Path.GetFileName(sid)).Append('|');
                foreach (var f in Directory.EnumerateFiles(sid, "*.zip").OrderBy(x => x, StringComparer.Ordinal))
                {
                    long len = 0; long ticks = 0;
                    try { var fi = new FileInfo(f); len = fi.Length; ticks = fi.LastWriteTimeUtc.Ticks; } catch { }
                    sb.Append(Path.GetFileName(f)).Append(':').Append(len).Append(':').Append(ticks).Append(';');
                }
                sb.Append('\n');
            }
        }
        catch { return null; }
        return sb.ToString();
    }

    static string FingerprintNames(string logsDir, string resourcesDir)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(logsDir) && Directory.Exists(logsDir))
        {
            long total = 0, newest = 0; int files = 0;
            foreach (var f in LogFiles(logsDir))
            {
                try
                {
                    var fi = new FileInfo(f);
                    total += fi.Length; files++;
                    if (fi.LastWriteTimeUtc.Ticks > newest) newest = fi.LastWriteTimeUtc.Ticks;
                }
                catch { }
            }
            sb.Append('L').Append(files).Append(':').Append(total).Append(':').Append(newest);
        }
        foreach (var d in new[] { logsDir, resourcesDir, ParentOf(resourcesDir) })
        {
            if (string.IsNullOrEmpty(d)) continue;
            foreach (var dn in new[] { "卷名对照.txt", "names.txt", "setnames.txt" })
            {
                try
                {
                    var p = Path.Combine(d, dn);
                    if (File.Exists(p)) sb.Append('|').Append(dn).Append(':').Append(File.GetLastWriteTimeUtc(p).Ticks);
                }
                catch { }
            }
        }
        return sb.ToString();
    }

    static void ResetNameCaches()
    {
        CatalogCache.Clear();
        RealIds.Clear();
        NameOverride.Clear();
    }

    const int LogFileKeep = 12;

    static IEnumerable<string> LogFiles(string dir)
    {
        var list = new List<(string Path, long Ticks)>();
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (fi.Length > (64L << 20)) continue;
                    list.Add((f, fi.LastWriteTimeUtc.Ticks));
                }
                catch (Exception ex) { Program.Log($"[scan] 读日志属性失败 {f}: {ex.Message}"); }
            }
        }
        catch (Exception ex) { Program.Log($"[scan] 枚举日志目录失败 {dir}: {ex}"); }
        return list.OrderByDescending(x => x.Ticks).Take(LogFileKeep).Select(x => x.Path).ToList();
    }

    static void Touch(string path)
    {
        try
        {
            using (new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete)) { }
        }
        catch { }
    }

    static string TryReadText(string path, int maxBytes)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            long len = fs.Length;            // 目录项可能是 0，句柄才是真实大小
            int cap = (int)Math.Min(Math.Max(len, 8192), maxBytes);
            var buf = new byte[cap];
            int n = 0;
            while (n < cap)
            {
                int r = fs.Read(buf, n, cap - n);
                if (r <= 0) break;
                n += r;
            }
            return n > 0 ? Encoding.UTF8.GetString(buf, 0, n) : "";
        }
        catch { return ""; }
    }

    static void LoadSetCatalog(string logsDir)
    {
        if (CatalogCache.Count > 0) return;
        LogEmptyFiles = 0;
        int filesSeen = 0, keyHits = 0, arrays = 0;
        var dirs = new List<string>();
        if (!string.IsNullOrEmpty(logsDir)) dirs.Add(logsDir);
        foreach (var d in LogDirs)
            if (!dirs.Contains(d, StringComparer.OrdinalIgnoreCase)) dirs.Add(d);

        foreach (var d in dirs)
        {
            if (!Directory.Exists(d)) continue;
            foreach (var fn in LogFiles(d))
            {
                Touch(fn);
                var txt = TryReadText(fn, 6 << 20);
                filesSeen++;

                if (string.IsNullOrEmpty(txt))
                {
                    LogEmptyFiles++;
                    continue;
                }
                if (!txt.Contains("set_id") && !txt.Contains("set_name")
                    && !txt.Contains("set_title") && !txt.Contains("paper_id"))
                    continue;
                keyHits++;
                foreach (var arr in JsonArraysFromLog(txt))
                {
                    arrays++;
                    IndexLogArray(arr);
                }
            }
        }
        Program.Log($"[scan] 日志 {filesSeen} 份 / 含关键词 {keyHits} 份 / JSON数组 {arrays} 个 / 目录表 {CatalogCache.Count} 条 / realId {RealIds.Count} 条 / 空文件 {LogEmptyFiles}");
    }

    static readonly Dictionary<string, string> NameOverride = new(StringComparer.Ordinal);

    static void LoadNameOverride(params string[] dirs)
    {
        if (NameOverride.Count > 0) return;
        foreach (var dn in new[] { "卷名对照.txt", "names.txt", "setnames.txt" })
            foreach (var d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                var p = Path.Combine(d, dn);
                if (!File.Exists(p)) continue;
                string[] lines;
                try { lines = File.ReadAllLines(p, Encoding.UTF8); } catch { continue; }
                foreach (var raw in lines)
                {
                    var line = (raw ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    var kv = line.Split(new[] { '=', '：', '，', ',', '\t' }, 2);
                    if (kv.Length < 2)
                    {
                        var sp = line.Split(new[] { ' ', '　' }, 2);
                        if (sp.Length < 2) continue;
                        kv = sp;
                    }
                    var id = kv[0].Trim();
                    var nm = kv[1].Trim();
                    if (id.Length == 0 || !id.All(char.IsDigit) || nm.Length == 0) continue;
                    NameOverride[id] = nm;
                }
            }
    }

    static void IndexLogArray(JsonElement arr)
    {
        if (arr.ValueKind != JsonValueKind.Array) return;
        JsonElement first = default;
        bool hasFirst = false;
        foreach (var el in arr.EnumerateArray())
        {
            first = el; hasFirst = true; break;
        }
        if (!hasFirst || first.ValueKind != JsonValueKind.Object) return;
        if (!first.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object) return;

        foreach (var d2 in WalkDicts(body))
        {
            string sid = "";
            if (d2.TryGetProperty("set_id", out var v1) && v1.ValueKind == JsonValueKind.String) sid = v1.GetString();
            else if (d2.TryGetProperty("id", out var v2) && v2.ValueKind == JsonValueKind.String) sid = v2.GetString();
            if (string.IsNullOrEmpty(sid) || !sid.All(char.IsDigit)) continue;

            JsonElement st = default;
            if (d2.TryGetProperty("struct", out var s) && s.ValueKind == JsonValueKind.Object) st = s;

            if (st.ValueKind == JsonValueKind.Object
                && st.TryGetProperty("contents", out var cs) && cs.ValueKind == JsonValueKind.Array)
                foreach (var c in cs.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Object) continue;
                    if (c.TryGetProperty("real_id", out var rid) && rid.ValueKind == JsonValueKind.String
                        && rid.GetString()?.All(char.IsDigit) == true)
                    {
                        lock (RealIds) RealIds.TryAdd(rid.GetString(), sid);
                    }
                }

            var rec = CatalogCache.TryGetValue(sid, out var r) ? r : (Title: "", Unit: "", Column: "");
            if (!string.IsNullOrEmpty(rec.Title)) continue;

            string title = "";
            foreach (var cand in new[]
            {
                Str(st, "set_name"), Str(d2, "set_name"), Str(d2, "name"),
            })
            {
                if (string.IsNullOrWhiteSpace(cand)) continue;
                if (cand.Contains("卷") || cand.Contains("题") || cand.Contains("模拟")
                    || cand.Contains("练习") || cand.Contains("Test") || cand.Contains("test"))
                { title = cand.Trim(); break; }
            }
            var unit = Str(d2, "name");
            var column = Str(d2, "column");
            if (string.IsNullOrEmpty(title)) continue;
            // 走到这里 rec.Title 必为空（上方已 continue），分支 B 永不可达，直接无条件写入
            CatalogCache[sid] = (title, unit, column);
        }
    }

    static void IndexManifest(string resourcesDir)
    {
        if (string.IsNullOrEmpty(resourcesDir) || !Directory.Exists(resourcesDir)) return;

        var files = new List<string>();
        try { files.AddRange(Directory.EnumerateFiles(resourcesDir, "*.json")); }
        catch { }
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(resourcesDir).Take(120))
                try { files.AddRange(Directory.EnumerateFiles(sub, "*.json")); } catch { }
        }
        catch { }

        foreach (var fp in files)
        {
            string t;
            try { t = File.ReadAllText(fp, Encoding.UTF8); } catch { continue; }
            try
            {
                using var doc = JsonDocument.Parse(t);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) continue;
                    string sid = "";
                    foreach (var k in new[] { "set_id", "paper_id", "id" })
                        if (el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
                            && v.GetString()?.All(char.IsDigit) == true)
                        { sid = v.GetString(); break; }
                    if (string.IsNullOrEmpty(sid)) continue;
                    foreach (var d in Expand(el))
                        foreach (var k in StrictKeys)
                        {
                            if (!d.TryGetProperty(k, out var vv) || vv.ValueKind != JsonValueKind.String) continue;
                            if (!LooksLikeTitle(vv.GetString(), true)) continue;
                            CatalogCache.TryAdd(sid, (vv.GetString().Trim(), Str(d, "name"), Str(d, "column")));
                            break;
                        }
                }
            }
            catch { }
        }
    }

    static readonly Dictionary<string, string> RealIds = new(StringComparer.Ordinal);

    static IEnumerable<JsonElement> JsonArraysFromLog(string txt)
    {
        const string needle = "return=[";
        int idx = 0;
        while ((idx = txt.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            int start = idx + needle.Length - 1;
            int depth = 0; bool inStr = false, esc = false; int end = -1;
            for (int i = start; i < txt.Length; i++)
            {
                char c = txt[i];
                if (esc) { esc = false; continue; }
                if (c == '\\') { esc = true; continue; }
                if (c == '"') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == '[') depth++;
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0) { end = i + 1; break; }
                }
            }
            if (end < 0) { idx += needle.Length; continue; }
            string seg = txt.Substring(start, end - start);
            JsonElement arr;
            try
            {
                using var doc = JsonDocument.Parse(seg);
                arr = doc.RootElement.Clone();
            }
            catch { idx = end; continue; }
            yield return arr;
            idx = end;
        }
    }

    static IEnumerable<JsonElement> WalkDicts(JsonElement root)
    {
        var stack = new Stack<JsonElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            switch (cur.ValueKind)
            {
                case JsonValueKind.Object:
                    yield return cur;
                    foreach (var p in cur.EnumerateObject()) stack.Push(p.Value);
                    break;
                case JsonValueKind.Array:
                    foreach (var it in cur.EnumerateArray()) stack.Push(it);
                    break;
            }
        }
    }

    static string Str(JsonElement o, string name)
        => o.ValueKind == JsonValueKind.Object
           && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";


    static readonly Regex ReTag = new(@"ets_th\d+", RegexOptions.Compiled);
    static readonly Regex ReAllTag = new(@"<[^>]+>", RegexOptions.Compiled);
    static readonly Regex RePToP = new(@"</p>\s*<p[^>]*>", RegexOptions.Compiled);

    static string CleanHtml(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("</br>", "\n").Replace("<br>", "\n").Replace("<br/>", "\n");
        s = RePToP.Replace(s, "\n");
        s = ReAllTag.Replace(s, "");
        return System.Net.WebUtility.HtmlDecode(s).Trim();
    }


    static readonly Dictionary<string, string> TypeLabel = new()
    {
        ["collector.choose"] = "选择题",
        ["collector.role"] = "角色扮演",
        ["collector.read"] = "朗读短文",
        ["collector.fill"] = "短文填空",
        ["collector.picture"] = "看图说话",
    };

    public static string TypeLabelOf(string t) => TypeLabel.TryGetValue(t, out var v) ? v : t;

    static PaperItem ParseItem(Pack pack, string cid)
    {
        var text = pack.Json("content2.json") ?? pack.Json("content.json");
        if (string.IsNullOrEmpty(text)) return null;
        using var doc = JsonDocument.Parse(text);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object) return null;

        string stype =Str(obj, "structure_type");
        if (stype.Length == 0) stype = "unknown";

        var info = default(JsonElement);
        obj.TryGetProperty("info", out info);

        var item = new PaperItem { Type = stype, Label = TypeLabelOf(stype), Cid = cid };

        if (info.ValueKind == JsonValueKind.Object)
        {
            var audio = Str(info, "audio");
            if (!string.IsNullOrEmpty(audio) && pack.HasName(Path.GetFileName(audio)))
                item.Audio = new MediaRef { Name = Path.GetFileName(audio), Pack = pack };
            var image = Str(info, "image");
            if (!string.IsNullOrEmpty(image))
            {
                var baseName = Path.GetFileName(image.Replace('\\', '/'));
                if (pack.HasName(baseName)) item.Img = new MediaRef { Name = baseName, Pack = pack };
            }
        }

        if (stype == "collector.choose")
        {
            item.Stem = CleanHtml(Str(info, "st_nr"));
            if (info.TryGetProperty("xtlist", out var xl) && xl.ValueKind == JsonValueKind.Array)
                foreach (var x in xl.EnumerateArray())
                {
                    var sub = new SubQuestion
                    {
                        No = Str(x, "xt_xh"), Nr = CleanHtml(Str(x, "xt_nr")),
                        Answer = Str(x, "answer"),
                    };
                    if (x.TryGetProperty("xxlist", out var xx) && xx.ValueKind == JsonValueKind.Array)
                        foreach (var o in xx.EnumerateArray())
                            sub.Options.Add(new Option { Mc = Str(o, "xx_mc"), Nr = CleanHtml(Str(o, "xx_nr")) });
                    item.Subs.Add(sub);
                }
        }
        else if (stype == "collector.role")
        {
            if (info.TryGetProperty("question", out var qs) && qs.ValueKind == JsonValueKind.Array)
                foreach (var q in qs.EnumerateArray())
                {
                    var ans = new StringBuilder();
                    if (q.TryGetProperty("std", out var sd) && sd.ValueKind == JsonValueKind.Array)
                        foreach (var s in sd.EnumerateArray())
                        {
                            var v = Str(s, "value");
                            if (!string.IsNullOrEmpty(v)) { if (ans.Length > 0) ans.Append("  /  "); ans.Append(v); }
                        }
                    item.Turns.Add(new Turn { No = Str(q, "xh"), Ask = CleanHtml(Str(q, "ask").Replace("</br>", "\n")), Answer = ans.ToString() });
                }
        }
        else if (stype == "collector.read")
        {
            item.Passage = CleanHtml(Str(info, "value"));
            item.Translate = CleanHtml(Str(info, "translate"));
        }
        else if (stype == "collector.fill")
        {
            item.Passage = CleanHtml(Str(info, "value"));
            if (info.TryGetProperty("std", out var st) && st.ValueKind == JsonValueKind.Array)
                foreach (var s in st.EnumerateArray())
                {
                    string k = Str(s, "xth"); if (string.IsNullOrEmpty(k)) k = Str(s, "th");
                    item.Blanks.Add(new KeyValuePair<string, string>(k, Str(s, "value")));
                }
        }
        else if (stype == "collector.picture")
        {
            item.Passage = CleanHtml(Str(info, "value"));
            item.Keypoint = CleanHtml((Str(info, "keypoint") ?? "").Replace("</br>", "\n"));
            if (info.TryGetProperty("std", out var sd2) && sd2.ValueKind == JsonValueKind.Array)
                foreach (var s in sd2.EnumerateArray())
                {
                    var v = Str(s, "value");
                    if (!string.IsNullOrEmpty(v)) item.Models.Add(v);
                }
        }
        return item;
    }

    static List<PaperItem> CollectItems(Dictionary<string, Pack> packs)
    {
        var items = new List<PaperItem>();
        foreach (var cid in packs.Keys.OrderBy(k =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(k, @"(\d+)$");
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }))
        {
            var it = ParseItem(packs[cid], cid);
            if (it != null) items.Add(it);
        }
        return items;
    }

    static TemplateInfo LoadTemplateIndex(Dictionary<string, Pack> packs)
    {
        foreach (var kv in packs)
        {
            if (!kv.Key.StartsWith("template_", StringComparison.Ordinal)) continue;
            var outp = new TemplateInfo();
            var infoText = kv.Value.Json("info.json");
            if (!string.IsNullOrEmpty(infoText) && infoText.TrimStart().StartsWith("["))
            {
                try
                {
                    using var doc = JsonDocument.Parse(infoText);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        foreach (var e in doc.RootElement.EnumerateArray())
                        {
                            var v = Str(e, "code_value");
                            if (!string.IsNullOrEmpty(v) && System.Text.RegularExpressions.Regex.IsMatch(
                                    v, @"^[一二三四五六七八九十]+、")) outp.Headings.Add(v.Trim());
                        }
                }
                catch { }
            }
            var resText = kv.Value.Json("res.json");
            if (!string.IsNullOrEmpty(resText))
            {
                try
                {
                    using var doc = JsonDocument.Parse(resText);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        outp.Score = Str(doc.RootElement, "set_score");
                        if (doc.RootElement.TryGetProperty("exam_type_list", out var tl) && tl.ValueKind == JsonValueKind.Array)
                            foreach (var t in tl.EnumerateArray())
                                outp.Types.Add($"{Str(t, "exam_type_name")}（{Str(t, "exam_type_score")}分）");
                    }
                }
                catch { }
            }
            if (outp.Headings.Count > 0 || outp.Types.Count > 0) return outp;
        }
        return null;
    }


    static readonly string[] TitleHint =
    {
        "卷", "题", "练", "测", "考", "册", "模拟", "听力", "阅读", "Test", "test",
    };

    static readonly string[] Placeholders =
    {
        "none", "null", "n/a", "na", "unknown", "default", "undefined", "empty", "nil", "-", "--",
    };

    static readonly Regex ReSubPart = new(@"^第[^·]{0,6}(题|节|部分|小题|组|页|项)", RegexOptions.Compiled);

    static bool LooksLikeTitle(string s, bool strict)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        if (s.Length < 2 || s.Length > 48) return false;
        if (s.IndexOf('<') >= 0 || s.IndexOf('>') >= 0) return false;
        if (s.All(char.IsDigit)) return false;
        if (ReSubPart.IsMatch(s)) return false;
        if (strict) return !Placeholders.Any(p => string.Equals(s, p, StringComparison.OrdinalIgnoreCase));
        return TitleHint.Any(s.Contains) || s.Any(c => c >= 0x4E00 && c <= 0x9FFF);
    }

    static readonly string[] NoiseWords =
    {
        "选项", "答案", "音频", "图片", "题型", "按钮", "窗口", "提示", "错误", "格式",
        "样式", "内容包", "试卷包", "章节", "小节", "占位", "未知", "null", "undefined",
    };

    static readonly string[] StrictKeys = { "set_name", "paper_name", "exam_name", "set_title" };
    static readonly string[] LooseKeys = { "title", "name", "short_name" };

    static string TitleIn(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(text);
            root = doc.RootElement.Clone();
        }
        catch { return ""; }

        foreach (var d in Expand(root))
            foreach (var k in StrictKeys)
            {
                if (!d.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.String) continue;
                if (LooksLikeTitle(v.GetString(), true)) return v.GetString().Trim();
            }

        foreach (var d in Expand(root))
            foreach (var k in LooseKeys)
            {
                if (!d.TryGetProperty(k, out var v2) || v2.ValueKind != JsonValueKind.String) continue;
                var s = v2.GetString();
                if (!LooksLikeTitle(s, false)) continue;
                if (s.Trim().Length < 4) continue;
                if (NoiseWords.Any(s.Contains)) continue;
                return s.Trim();
            }
        return "";
    }

    static IEnumerable<JsonElement> Expand(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object) yield return root;
        foreach (var d in WalkDicts(root)) yield return d;
    }

    static string TitleFromSmall(Pack pack)
    {
        foreach (var nm in new[] { "info.json", "res.json", "info_list.json", "set.json" })
            if (pack.JsonText.TryGetValue(nm, out var t))
            {
                var s = TitleIn(t);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        return "";
    }

    static string TitleFromPacks(Dictionary<string, Pack> packs)
    {
        if (packs == null || packs.Count == 0) return "";

        foreach (var kv in packs)
        {
            var s = TitleFromSmall(kv.Value);
            if (!string.IsNullOrEmpty(s)) return s;
        }
        foreach (var kv in packs)
            foreach (var nm in kv.Value.JsonText.Keys)
            {
                if (!nm.StartsWith("content", StringComparison.OrdinalIgnoreCase)) continue;
                var s = TitleIn(kv.Value.JsonText[nm]);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        return "";
    }

    static string ParentOf(string dir)
    {
        if (string.IsNullOrEmpty(dir)) return null;
        try { return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dir)); } catch { return null; }
    }

    static string[] NameDirs(string resourcesDir, string logsDir)
    {
        var list = new List<string>();
        void Add(string d)
        {
            if (!string.IsNullOrEmpty(d) && !list.Contains(d, StringComparer.OrdinalIgnoreCase)) list.Add(d);
        }
        Add(resourcesDir);
        Add(logsDir);
        var temp = ParentOf(resourcesDir);
        Add(temp);
        Add(ParentOf(temp));
        Add(ParentOf(logsDir));
        return list.ToArray();
    }

    static (string Title, string Sub) ResolveNames(string sd, Dictionary<string, Pack> root)
    {
        string title = "", unit = "", column = "";
        if (NameOverride.TryGetValue(sd, out var ov) && !string.IsNullOrEmpty(ov)) title = ov;
        else if (CatalogCache.TryGetValue(sd, out var rec)) { title = rec.Title; unit = rec.Unit; column = rec.Column; }
        if (string.IsNullOrEmpty(title) && root != null)
        {
            var fromPack = TitleFromPacks(root);
            if (!string.IsNullOrEmpty(fromPack)) title = fromPack;
        }
        if (string.IsNullOrEmpty(title) && root != null)
        {
            var rids = root.Keys
                .Select(k => System.Text.RegularExpressions.Regex.Match(k, @"content_(\d+)"))
                .Where(m => m.Success).Select(m => m.Groups[1].Value).OrderBy(x => x);
            foreach (var rid in rids)
            {
                if (!RealIds.TryGetValue(rid, out var owner) || string.IsNullOrEmpty(owner)) continue;
                if (CatalogCache.TryGetValue(owner, out var r2) && !string.IsNullOrEmpty(r2.Title))
                { title = r2.Title; unit = r2.Unit; break; }
            }
        }
        if (string.IsNullOrEmpty(title)) title = "套卷 " + sd;
        var sub = string.Join(" · ", new[] { unit, column }.Where(x => !string.IsNullOrEmpty(x)));
        return (title, sub);
    }


    public static (List<SetData> Sets, int DecodedCount, string Error) Scan(
        string resourcesDir, string logsDir, Action<string> progress = null)
    {
        try
        {
            return ScanCore(resourcesDir, logsDir, progress, reset: true);
        }
        catch (Exception ex)
        {
            Program.Log("[scan] 致命异常: " + ex);
            Program.DumpCrash("扫描失败", ex);
            return (new List<SetData>(), 0, ex.Message);
        }
    }

    static (List<SetData> Sets, int DecodedCount, string Error) ScanCore(
        string resourcesDir, string logsDir, Action<string> progress, bool reset)
    {
        Program.Log("[scan] ScanCore 进入");
        var swPre = Stopwatch.StartNew();
        var resFp = FingerprintResources(resourcesDir);
        var nameFp = FingerprintNames(logsDir, resourcesDir);
        Program.Log($"[scan] 指纹计算 {swPre.ElapsedMilliseconds}ms");

        if (reset && resFp != null && resFp == _cacheResFp && _cacheSets != null)
        {
            if (nameFp != _cacheNameFp)
            {
                progress?.Invoke("正在按最新日志更新卷名");
                var swName = Stopwatch.StartNew();
                ResetNameCaches();
                LoadNameOverride(NameDirs(resourcesDir, logsDir));
                LoadSetCatalog(logsDir);
                IndexManifest(resourcesDir);
                foreach (var s in _cacheSets)
                {
                    var (t, sub) = ResolveNames(s.Id, null);
                    if (!t.StartsWith("套卷 ", StringComparison.Ordinal)) { s.Name = t; s.Sub = sub; }
                }
                _cacheNameFp = nameFp;
                Program.Log($"[scan] 仅更新卷名 {swName.ElapsedMilliseconds}ms（未重新解密）");
            }
            else
            {
                progress?.Invoke("内容没有变化，直接复用");
                Program.Log("[scan] 缓存命中，跳过解密");
            }
            return (_cacheSets, _cacheOk, null);
        }

        var swTotal = Stopwatch.StartNew();
        _cacheResFp = null;
        _cacheSets = null;

        if (nameFp != _cacheNameFp) ResetNameCaches();

        progress?.Invoke("正在读取客户端日志");
        LoadNameOverride(NameDirs(resourcesDir, logsDir));
        LoadSetCatalog(logsDir);
        progress?.Invoke("正在解析卷名");
        IndexManifest(resourcesDir);
        Program.Log($"[scan] 卷名解析 {swTotal.ElapsedMilliseconds}ms");

        var sets = new List<SetData>();
        int okCount = 0;
        NumberedSets = 0;

        if (!string.IsNullOrEmpty(resourcesDir) && Directory.Exists(resourcesDir))
        {
            var dirs = new List<string>();
            try
            {
                foreach (var d in Directory.EnumerateDirectories(resourcesDir).OrderBy(x => x, StringComparer.Ordinal))
                {
                    try { if (!Directory.EnumerateFiles(d, "*.zip").Any()) continue; }
                    catch { continue; }
                    dirs.Add(d);
                }
            }
            catch (Exception ex) { Program.Log("[scan] 枚举内容包目录失败: " + ex.Message); }

            var swDec = Stopwatch.StartNew();

            for (int i = 0; i < dirs.Count; i++)
            {
                var sid = dirs[i];
                progress?.Invoke($"正在解密内容包 {i + 1}/{dirs.Count}");
                try
                {
                    var packs = new Dictionary<string, Pack>(StringComparer.OrdinalIgnoreCase);
                    foreach (var zp in Directory.EnumerateFiles(sid, "*.zip").OrderBy(x => x, StringComparer.Ordinal))
                    {
                        try { DecompressPackInto(zp, packs); }
                        catch (Exception ex) { Program.Log($"[scan] 包解不开 {Path.GetFileName(zp)}: {ex.Message}"); }
                    }

                    if (packs.Count == 0) continue;
                    var items = CollectItems(packs);
                    if (items.Count == 0) continue;

                    okCount++;
                    var (title, sub) = ResolveNames(Path.GetFileName(sid), packs);
                    if (title.StartsWith("套卷 ", StringComparison.Ordinal)) NumberedSets++;

                    sets.Add(new SetData
                    {
                        Id = Path.GetFileName(sid), Name = title, Sub = sub, Items = items,
                        Tpl = LoadTemplateIndex(packs), Src = "解密（纯内存）",
                    });
                }
                catch (Exception ex)
                {
                    Program.Log($"[scan] 套卷 {Path.GetFileName(sid)} 失败: {ex}");
                }
            }
            Program.Log($"[scan] 解密 {dirs.Count} 套耗时 {swDec.ElapsedMilliseconds}ms，出题 {okCount} 套");
        }
        else
        {
            foreach (var rd in new[]
                     {
                         @"C:\Program Files (x86)\ETS\temp\resources",
                         @"C:\Program Files\ETS\temp\resources",
                     })
            {
                if (!Directory.Exists(rd)) continue;
                var inner = ScanCore(rd, logsDir, progress, reset: false);
                okCount += inner.DecodedCount;
                sets.AddRange(inner.Sets);
            }
        }

        progress?.Invoke("正在检查客户端目录");
        if (Directory.Exists(RoamingEts))
        {
            try
            {
                foreach (var sd in Directory.EnumerateDirectories(RoamingEts).OrderBy(x => x))
                {
                    try
                    {
                        if (sets.Any(s => s.Id == Path.GetFileName(sd))) continue;
                        var packs = DirToPacks(sd);
                        var items = CollectItems(packs);
                        if (items.Count == 0) continue;
                        var (title, sub) = ResolveNames(Path.GetFileName(sd), packs);
                        if (title.StartsWith("套卷 ", StringComparison.Ordinal)) NumberedSets++;
                        sets.Add(new SetData
                        {
                            Id = Path.GetFileName(sd), Name = title, Sub = sub, Items = items,
                            Tpl = LoadTemplateIndex(packs), Src = "客户端自解压目录",
                        });
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Program.Log("[scan] 枚举客户端目录失败: " + ex.Message); }
        }
        Program.Log($"[scan] 完成 总耗时 {swTotal.ElapsedMilliseconds}ms，套卷 {sets.Count}");
        _cacheResFp = resFp;
        _cacheNameFp = nameFp;
        _cacheSets = sets;
        _cacheOk = okCount;
        return (sets, okCount, null);
    }

    static void DecompressPackInto(string zipPath, Dictionary<string, Pack> packs)
    {
        var names = new List<string>();
        var jsonText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using (var z = Zip.EncryptedZip.Open(zipPath))
        {
            if (string.IsNullOrEmpty(z.Password))
            {
                // V-01：空密码不再静默跳过，失败原因已由 EncryptedZip 记入诊断日志，这里补一条定位信息
                Program.Log("[scan] 包解不开 " + Path.GetFileName(zipPath) + "（密码探测失败，详见诊断日志 [zip] 记录）");
                return;
            }
            foreach (var e in z.Entries) names.Add(e.Name);
            foreach (var e in z.Entries)
            {
                if (!e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var data = z.Read(e.Name);
                if (data == null) continue;
                jsonText[e.Name] = Encoding.UTF8.GetString(data, 0, data.Length);
            }
        }

        Func<string, byte[]> reader = nm =>
        {
            try
            {
                using var z = Zip.EncryptedZip.Open(zipPath);
                return z.Read(nm);
            }
            catch { return null; }
        };

        var pack = new Pack(reader, names);
        foreach (var kv in jsonText) pack.JsonText[kv.Key] = kv.Value;

        string key = Path.GetFileNameWithoutExtension(zipPath);
        packs[key] = pack;
    }

    static Dictionary<string, Pack> DirToPacks(string root)
    {
        var packs = new Dictionary<string, Pack>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root)) return packs;
        foreach (var cid in Directory.EnumerateDirectories(root).OrderBy(x => x))
        {
            var name = Path.GetFileName(cid);
            if (!name.StartsWith("content_", StringComparison.Ordinal)
                && !name.StartsWith("template_", StringComparison.Ordinal)) continue;

            var jsonText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var binNames = new List<string>();
            foreach (var fp in Directory.EnumerateFiles(cid))
            {
                var fn = Path.GetFileName(fp);
                if (!fn.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    binNames.Add(fn);
                    continue;
                }
                jsonText[fn] = File.ReadAllText(fp, Encoding.UTF8);
            }
            Func<string, byte[]> dirReader = nm =>
            {
                foreach (var b in binNames)
                    if (string.Equals(b, nm, StringComparison.OrdinalIgnoreCase))
                        return File.ReadAllBytes(Path.Combine(cid, b));
                return null;
            };
            var pack = new Pack(dirReader, binNames);
            foreach (var kv in jsonText) pack.JsonText[kv.Key] = kv.Value;
            packs[name] = pack;
        }
        return packs;
    }


    static string QNum(string no, string nr)
    {
        var t = (nr ?? "").Trim();
        if (t.Length == 0) return (no ?? "").Trim();
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^[0-9]{1,3}\s*[.、．)）]"))
            return t;
        var n = (no ?? "").Trim();
        return n.Length == 0 ? t : n + ". " + t;
    }

    public static bool ExportHtml(SetData data, string path)
    {
        try
        {
            var sb = new StringBuilder();
            Func<string, string> esc = System.Net.WebUtility.HtmlEncode;
            sb.Append("<!doctype html><html lang=zh-CN><head><meta charset=utf-8>");
            sb.Append("<title>").Append(esc(data.Name)).Append("</title><style>");
            sb.Append("body{font-family:'Microsoft YaHei';max-width:820px;margin:24px auto;padding:0 16px;color:#1f2329}");
            sb.Append("h1{font-size:22px;border-bottom:2px solid #2b6cb0;padding-bottom:8px}");
            sb.Append(".q{border:1px solid #e2e5e9;border-radius:10px;padding:14px 18px;margin:14px 0}");
            sb.Append(".badge{background:#2b6cb0;color:#fff;border-radius:20px;padding:2px 10px;font-size:12px}");
            sb.Append(".opt{padding:5px 10px;margin:3px 0;background:#f7f9fb;border-radius:6px}");
            sb.Append(".ok{background:#e6f7ec;font-weight:600}");
            sb.Append(".ans{color:#2f9e57;margin-top:6px}");
            sb.Append("img{max-width:100%}");
            sb.Append(".sub{color:#6b7280;font-size:14px;margin:2px 0 10px}");
            sb.Append(".head{color:#3b5c86;font-size:14px;font-weight:600;margin:6px 0 2px}");
            sb.Append(".score{display:inline-block;background:#fff7e0;color:#b7791f;");
            sb.Append("border-radius:6px;padding:2px 10px;font-size:13px;font-weight:600;margin-right:10px}");
            sb.Append("</style></head><body><h1>").Append(esc(data.Name)).Append("</h1>");
            if (!string.IsNullOrEmpty(data.Sub)) sb.Append("<div class=sub>").Append(esc(data.Sub)).Append("</div>");

            var tpl = data.Tpl;
            if (tpl != null)
            {
                if (!string.IsNullOrEmpty(tpl.Score))
                    sb.Append("<span class=score>本卷满分 ").Append(esc(tpl.Score)).Append(" 分</span>");
                if (tpl.Types.Count > 0)
                    sb.Append("<div class=sub>").Append(esc(string.Join('　', tpl.Types))).Append("</div>");
                foreach (var hd in tpl.Headings) sb.Append("<div class=head>").Append(esc(hd)).Append("</div>");
            }

            int i = 0;
            // V-13：图片文件名带卷标识 + 时间戳前缀，避免同目录多次导出互相覆盖
            string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            string tag = (data.Name ?? "").Trim() + "_" + stamp;
            foreach (var it in data.Items)
            {
                i++;
                sb.Append("<div class=q><span class=badge>").Append(esc(it.Label)).Append("</span> 第").Append(i).Append("题");
                var im = it.Img;
                if (im != null)
                {
                    var bytes = im.Pack.Read(im.Name);
                    if (bytes != null && bytes.Length > 0)
                    {
                        string ext = Path.GetExtension(im.Name);
                        if (string.IsNullOrEmpty(ext)) ext = ".png";
                        string fname = $"{tag}__q{i}{ext}";
                        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path), fname), bytes);
                        sb.Append("<br><img src='").Append(esc(fname)).Append("'>");
                    }
                }
                if (it.Type == "collector.choose")
                {
                    if (!string.IsNullOrEmpty(it.Stem)) sb.Append("<p>").Append(esc(it.Stem)).Append("</p>");
                    foreach (var s in it.Subs)
                    {
                        sb.Append("<p><b>").Append(esc(QNum(s.No, s.Nr))).Append("</b></p>");
                        foreach (var o in s.Options)
                        {
                            string cls = o.Mc == s.Answer ? "opt ok" : "opt";
                            sb.Append("<div class='").Append(cls).Append("'>").Append(esc(o.Mc)).Append(". ").Append(esc(o.Nr)).Append("</div>");
                        }
                        sb.Append("<div class=ans>答案：<b>").Append(esc(s.Answer)).Append("</b></div>");
                    }
                }
                else if (it.Type == "collector.role")
                {
                    foreach (var t in it.Turns)
                    {
                        sb.Append("<p>").Append(esc(t.Ask)).Append("</p>");
                        sb.Append("<div class=ans>正确应答：<b>").Append(esc(t.Answer)).Append("</b></div>");
                    }
                }
                else if (it.Type == "collector.read")
                {
                    sb.Append("<p>").Append(esc(it.Passage)).Append("</p>");
                    if (!string.IsNullOrEmpty(it.Translate))
                        sb.Append("<div class=ans>译文：").Append(esc(it.Translate)).Append("</div>");
                }
                else if (it.Type == "collector.fill")
                {
                    sb.Append("<p>").Append(esc(it.Passage)).Append("</p>");
                    if (it.Blanks.Count > 0)
                        sb.Append("<div class=ans>填空答案：").Append(esc(string.Join('；',
                            it.Blanks.Select(b => $"{b.Key}→{b.Value}")))).Append("</div>");
                }
                else if (it.Type == "collector.picture")
                {
                    sb.Append("<p>").Append(esc(it.Passage)).Append("</p>");
                    if (!string.IsNullOrEmpty(it.Keypoint))
                        sb.Append("<div class=ans><b>要点：</b><br>").Append(esc(it.Keypoint)).Append("</div>");
                    int j = 1;
                    foreach (var m in it.Models)
                        sb.Append("<div class=ans>范例").Append(j++).Append("：").Append(esc(m)).Append("</div>");
                }
                sb.Append("</div>");
            }
            sb.Append("<p style='color:#999;font-size:12px'>ETS 试卷助手导出 · ")
               .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append("</p></body></html>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }
}
