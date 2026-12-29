using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace EtsPaperHelper.Zip;

internal sealed class ZipEntryInfo
{
    public string Name = "";
    public int Method;
    public uint Crc;
    public long CompressedSize;
    public long UncompressedSize;
    public long LocalOffset;
    public bool Encrypted;
}

internal sealed class EncryptedZip : IDisposable
{
    const int PwdInfoSize = 336;
    const int ResourcePwdLen = 40;
    const string Company = "MSTCHINA";
    const string ProductId = "EPLAT";
    const int MaxCandidateProbe = 16384;

    FileStream _fs;
    bool _disposed;
    readonly Dictionary<string, ZipEntryInfo> _byName = new(StringComparer.Ordinal);
    readonly List<ZipEntryInfo> _list = new();
    string _password = "";

    public IReadOnlyList<ZipEntryInfo> Entries => _list;
    public string Password => _password;
    public FileStream FileStream => _fs;

    internal static uint[] CrcTable => Crc32.Table;

    public long GetDataStart(ZipEntryInfo e) => ResolveDataStart(e);


    // V-17：密码缓存加上限，避免长期运行内存无界累积
    static readonly Dictionary<string, string> PwdCache = new(StringComparer.OrdinalIgnoreCase);
    static readonly object PwdCacheGate = new();
    const int PwdCacheMax = 256;

    static bool TryCacheGet(string key, out string pwd)
    {
        lock (PwdCacheGate)
            return PwdCache.TryGetValue(key, out pwd);
    }

    static void CachePut(string key, string pwd)
    {
        lock (PwdCacheGate)
        {
            PwdCache[key] = pwd;
            if (PwdCache.Count > PwdCacheMax)
            {
                // 超出上限时丢弃最早写入的一半（Dictionary 不保序，近似 LRU 即可）
                var keys = PwdCache.Keys.Take(PwdCacheMax / 2).ToList();
                foreach (var k in keys) PwdCache.Remove(k);
            }
        }
    }

    public static EncryptedZip Open(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        try
        {
            var z = new EncryptedZip { _fs = fs };
            z.ReadCentralDirectory();

            string key = null;
            try
            {
                var fi = new FileInfo(path);
                key = path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            }
            catch { }

            if (key != null && TryCacheGet(key, out var cached))
            {
                z._password = cached;
            }
            else
            {
                z._password = z.DerivePassword();
                if (key != null && !string.IsNullOrEmpty(z._password))
                    CachePut(key, z._password);
            }
            return z;
        }
        catch
        {
            fs.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _fs?.Dispose();
    }


    sealed class PwdInfo
    {
        public string Company, Version, Pwd, ProductId, KeySerialNum, ThisAnswer;
    }

    // V-02：密码块字段异常不再静默，返回解析告警供上层落日志
    static PwdInfo ParsePwdInfo(byte[] blob, out string warn)
    {
        warn = null;
        if (blob == null || blob.Length < PwdInfoSize)
        {
            warn = $"文件末尾不足 {PwdInfoSize} 字节，无法解析密码信息块";
            return null;
        }
        var blk = new ReadOnlySpan<byte>(blob, blob.Length - PwdInfoSize, PwdInfoSize);
        var info = new PwdInfo
        {
            Company = Clean(blk.Slice(0, 8)),
            Version = Clean(blk.Slice(8, 8)),
            Pwd = Clean(blk.Slice(16, 128)),
            ProductId = Clean(blk.Slice(144, 32)),
            KeySerialNum = Clean(blk.Slice(176, 128)),
            ThisAnswer = Clean(blk.Slice(304, 32)),
        };
        var problems = new List<string>();
        if (info.Company != Company) problems.Add($"Company='{info.Company}' 期望 '{Company}'");
        if (info.ProductId != ProductId) problems.Add($"ProductId='{info.ProductId}' 期望 '{ProductId}'");
        if (string.IsNullOrEmpty(info.Pwd)) problems.Add("Pwd 字段为空");
        if (problems.Count > 0) warn = "密码信息块字段异常: " + string.Join("; ", problems);
        return info;
    }

    static string Clean(ReadOnlySpan<byte> s)
    {
        var sb = new StringBuilder();
        foreach (var b in s)
        {
            if (b == 0) continue;
            sb.Append((char)b);
        }
        return sb.ToString().Trim();
    }

    static string Md5Upper(string s) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(s)));

    List<string> BuildCandidates()
    {
        var fs = _fs;
        long len = fs.Length;
        var list = new List<string>();

        PwdInfo info = null;
        string parseWarn = null;
        if (len >= PwdInfoSize)
        {
            var buf = new byte[PwdInfoSize];
            fs.Position = len - PwdInfoSize;
            fs.ReadExactly(buf, 0, buf.Length);
            info = ParsePwdInfo(buf, out parseWarn);
        }

        string tailStr = "";
        if (len >= ResourcePwdLen)
        {
            var tbuf = new byte[ResourcePwdLen];
            fs.Position = len - ResourcePwdLen;
            fs.ReadExactly(tbuf, 0, tbuf.Length);
            tailStr = Encoding.UTF8.GetString(tbuf, 0, tbuf.Length);
        }

        if (info != null && !string.IsNullOrEmpty(info.Pwd)
            && info.Company == Company && info.ProductId == ProductId)
        {
            var m1 = Md5Upper(info.Pwd);
            var m2 = Md5Upper(m1);
            list.Add(m1 + m2);
        }
        if (tailStr.Length >= 8)
        {
            var t = tailStr.Substring(8);
            list.Add(Md5Upper(Md5Upper(t)));
        }
        if (info != null)
        {
            var p = info.Pwd;
            if (!string.IsNullOrEmpty(p))
            {
                var m1 = Md5Upper(p);
                list.Add(m1);
                list.Add(p);
                list.Add(p + m1);
                if (!string.IsNullOrEmpty(info.KeySerialNum)) list.Add(info.KeySerialNum);
            }
            if (!string.IsNullOrEmpty(info.ThisAnswer))
                list.Add(Md5Upper(info.ThisAnswer));
        }
        // V-03：候选扩展——PwdInfo 各非空字段的裸值与单 MD5，覆盖未知派生路径
        if (info != null)
        {
            foreach (var f in new[] { info.Pwd, info.Version, info.KeySerialNum, info.ThisAnswer })
            {
                if (string.IsNullOrEmpty(f)) continue;
                list.Add(f);
                list.Add(Md5Upper(f));
            }
        }
        // V-03：尾部 40 字节截取 32 字节的双 MD5 变体
        if (tailStr.Length >= 40)
        {
            var t40 = tailStr.Substring(8, 32);
            list.Add(Md5Upper(t40));
            list.Add(Md5Upper(Md5Upper(t40)));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var uniq = new List<string>();
        foreach (var c in list)
        {
            if (string.IsNullOrEmpty(c) || !seen.Add(c)) continue;
            uniq.Add(c);
        }
        if (parseWarn != null) Program.Log("[zip] " + parseWarn);
        return uniq;
    }

    // V-01：探测失败不再静默返回空，把原因写进诊断日志
    string DerivePassword()
    {
        var cands = BuildCandidates();
        if (cands.Count == 0)
        {
            Program.Log("[zip] 密码探测失败：候选集合为空（PwdInfo 未解析或尾部结构不匹配）");
            return "";
        }

        ZipEntryInfo probe = null;
        foreach (var e in _list)
        {
            if (!e.Encrypted || e.CompressedSize <= 0) continue;
            if (probe == null
                || e.UncompressedSize < probe.UncompressedSize
                || (e.UncompressedSize == probe.UncompressedSize && e.CompressedSize < probe.CompressedSize))
                probe = e;
        }
        if (probe == null)
        {
            Program.Log("[zip] 密码探测失败：包内没有可探测的加密条目");
            return "";
        }

        int tried = 0;
        foreach (var pwd in cands)
        {
            try
            {
                byte[] crypto = ZipCryptoCore.DecryptCompressed(this, probe, pwd);
                byte[] plain = ZipCryptoCore.Inflate(crypto, probe, out uint crc);
                if (plain != null && Crc32.Compute(plain) == probe.Crc) return pwd;
                if (plain != null && plain.Length == probe.UncompressedSize && probe.Crc == 0) return pwd;
            }
            catch { }
            tried++;
        }
        Program.Log($"[zip] 密码探测失败：尝试 {tried}/{cands.Count} 个候选全部失败，可能是 ETS 客户端升级了派生算法");
        return "";
    }


    void ReadCentralDirectory()
    {
        long len = _fs.Length;
        int want = (int)Math.Min(len, 66000);
        _fs.Position = len - want;
        var tail = new byte[want];
        _fs.ReadExactly(tail, 0, want);

        int eocd = -1;
        for (int i = want - 22; i >= 0; i--)
        {
            if (tail[i] == 0x50 && tail[i + 1] == 0x4B && tail[i + 2] == 0x05 && tail[i + 3] == 0x06)
            {
                eocd = i; break;
            }
        }
        if (eocd < 0) throw new InvalidDataException("不是合法的 zip（找不到 EOCD）");
        int count = BitConverter.ToUInt16(tail, eocd + 10);
        long cdOff = BitConverter.ToUInt32(tail, eocd + 16);

        _fs.Position = cdOff;
        var hdr = new byte[46];
        for (int i = 0; i < count; i++)
        {
            _fs.ReadExactly(hdr, 0, 46);
            if (hdr[0] != 0x50 || hdr[1] != 0x4B || hdr[2] != 0x01 || hdr[3] != 0x02)
                throw new InvalidDataException("中央目录解析失败（签名不对）");

            int flag = BitConverter.ToUInt16(hdr, 8);
            int method = BitConverter.ToUInt16(hdr, 10);
            uint crc = BitConverter.ToUInt32(hdr, 16);
            long csize = BitConverter.ToUInt32(hdr, 20);
            long usize = BitConverter.ToUInt32(hdr, 24);
            int fnLen = BitConverter.ToUInt16(hdr, 28);
            int exLen = BitConverter.ToUInt16(hdr, 30);
            int cmLen = BitConverter.ToUInt16(hdr, 32);
            uint locOff = BitConverter.ToUInt32(hdr, 42);

            var name = new byte[fnLen];
            _fs.ReadExactly(name, 0, fnLen);
            _fs.Position += exLen + cmLen;

            var entry = new ZipEntryInfo
            {
                Name = Encoding.UTF8.GetString(name),
                Method = method,
                Crc = crc,
                CompressedSize = csize,
                UncompressedSize = usize,
                LocalOffset = locOff,
                Encrypted = (flag & 1) != 0,
            };
            _list.Add(entry);
            var key = entry.Name;
            if (!_byName.ContainsKey(key)) _byName[key] = entry;
        }
    }


    public byte[] Read(string name)
    {
        if (!_byName.TryGetValue(name, out var e))
        {
            foreach (var c in _list)
                if (Path.GetFileName(c.Name) == name) { e = c; break; }
        }
        if (e == null) return null;

        lock (_cache)
        {
            if (_cache.TryGetValue(e, out var hit)) return hit;
        }

        long dataStart = ResolveDataStart(e);
        long csize = e.CompressedSize;
        _fs.Position = dataStart;
        var cipher = new byte[csize];
        _fs.ReadExactly(cipher, 0, cipher.Length);

        byte[] plain;
        if (e.Encrypted)
        {
            if (string.IsNullOrEmpty(_password)) return null;
            cipher = ZipCryptoCore.DecryptCompressed(this, e, _password);
        }
        if (cipher == null || cipher.Length == 0) return null;
        plain = ZipCryptoCore.Inflate(cipher, e, out _);
        if (plain == null) return null;

        lock (_cache) { _cache[e] = plain; }
        return plain;
    }

    readonly Dictionary<ZipEntryInfo, byte[]> _cache = new();

    long ResolveDataStart(ZipEntryInfo e)
    {
        _fs.Position = e.LocalOffset;
        var lh = new byte[30];
        _fs.ReadExactly(lh, 0, 30);
        if (lh[0] != 0x50 || lh[1] != 0x4B || lh[2] != 0x03 || lh[3] != 0x04)
            throw new InvalidDataException("本地文件头签名不对：" + e.Name);
        int fnLen = BitConverter.ToUInt16(lh, 26);
        int exLen = BitConverter.ToUInt16(lh, 28);
        return e.LocalOffset + 30 + fnLen + exLen;
    }

    public bool TryContains(string name)
    {
        if (_byName.ContainsKey(name)) return true;
        foreach (var c in _list)
            if (Path.GetFileName(c.Name) == name) return true;
        return false;
    }
}

internal sealed class ZipCryptoKeys
{
    uint _key0 = 0x12345678, _key1 = 0x23456789, _key2 = 0x34567890;
    static readonly uint[] CrcTable = Crc32.Table;

    public ZipCryptoKeys(byte[] password)
    {
        foreach (var b in password) Update(b);
    }

    void Update(byte c)
    {
        _key0 = CrcTable[(_key0 ^ c) & 0xFF] ^ (_key0 >> 8);
        _key1 = (_key1 + (_key0 & 0xFF)) * 134775813u + 1u;
        _key2 = CrcTable[(_key2 ^ ((_key1 >> 24) & 0xFF)) & 0xFF] ^ (_key2 >> 8);
    }

    byte NextKey()
    {
        uint k = _key2 | 2u;
        k *= k ^ 1u;
        return (byte)((k >> 8) & 0xFF);
    }

    public byte[] Decrypt(byte[] src, int offset, int count)
    {
        var outp = new byte[count];
        for (int i = 0; i < count; i++)
        {
            byte plain = (byte)(src[offset + i] ^ NextKey());
            Update(plain);
            outp[i] = plain;
        }
        return outp;
    }

    public byte[] DecryptCompressed(byte[] src, int count) => Decrypt(src, 0, count);
}

internal static class ZipCryptoCore
{
    public static byte[] DecryptCompressed(EncryptedZip zip, ZipEntryInfo e, string password)
    {
        long start = zip.GetDataStart(e);
        int n = (int)e.CompressedSize;
        var fs = zip.FileStream;
        fs.Position = start;
        var buf = new byte[n];
        fs.ReadExactly(buf, 0, n);
        if (!e.Encrypted) return buf;
        var keys = new ZipCryptoKeys(Encoding.UTF8.GetBytes(password));
        keys.Decrypt(buf, 0, 12);            // 先吃掉 12 字节加密头
        return keys.Decrypt(buf, 12, n - 12);
    }

    public static byte[] Inflate(byte[] data, ZipEntryInfo e, out uint crc)
    {
        crc = 0;
        if (e.Method == 0) { crc = Crc32.Compute(data); return data; }
        if (e.Method != 8) return null;
        using var src = new MemoryStream(data, false);
        using var ds = new DeflateStream(src, CompressionMode.Decompress);
        using var dst = new MemoryStream();
        ds.CopyTo(dst);
        var plain = dst.ToArray();
        crc = Crc32.Compute(plain);
        return plain;
    }
}

internal static class Crc32
{
    internal static readonly uint[] Table = Build();
    static uint[] Build()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[i] = c;
        }
        return t;
    }
    public static uint Compute(byte[] data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
