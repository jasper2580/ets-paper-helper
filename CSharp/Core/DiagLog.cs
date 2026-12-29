using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace EtsPaperHelper.Core;

internal static class DiagLog
{
    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ETSPaperHelper");

    // 第一行是盐，后面每行一条密文
    internal static readonly string FilePath = Path.Combine(Dir, "diag.log");

    internal static string Folder => Dir;

    const string Master = "e7Kq2XvB9mN4tR8pL1wY6cJ3hZ5sD0gF7aU2iE4oP9nM1bV8x";

    const int Rounds = 120_000;

    const string HeaderPrefix = "ETSLOG1";

    const int NonceLen = 12;
    const int TagLen = 16;
    const int SaltLen = 16;

    static readonly object Gate = new();
    static byte[] _key;
    static string _saltB64;

    static byte[] DeriveKey(string saltB64)
    {
        var salt = Encoding.UTF8.GetBytes("ETSPaperHelper|diag|v1|" + saltB64);
        var pw = Encoding.UTF8.GetBytes(Master);

        var k1 = Rfc2898DeriveBytes.Pbkdf2(pw, salt, Rounds, HashAlgorithmName.SHA256, 32);

        var mix = new byte[k1.Length + salt.Length];
        Buffer.BlockCopy(k1, 0, mix, 0, k1.Length);
        Buffer.BlockCopy(salt, 0, mix, k1.Length, salt.Length);
        return SHA256.HashData(mix);
    }

    static (byte[] Key, string HeaderToWrite) EnsureKey()
    {
        if (_key != null) return (_key, null);

        TryRemoveLegacyKeyFile();

        string salt = null;
        var existing = TryReadSalt();
        if (existing != null) salt = existing;
        else
        {
            salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(SaltLen));
            try { File.WriteAllText(FilePath, "", Encoding.ASCII); } catch { }
        }

        _saltB64 = salt;
        _key = DeriveKey(salt);
        return (_key, HeaderPrefix + " " + salt);
    }

    static string TryReadSalt()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            using var sr = new StreamReader(FilePath, Encoding.ASCII);
            var first = sr.ReadLine();
            if (first == null) return null;
            if (!first.StartsWith(HeaderPrefix + " ", StringComparison.Ordinal)) return null;
            var salt = first.Substring(HeaderPrefix.Length + 1).Trim();
            return salt.Length > 0 ? salt : null;
        }
        catch { return null; }
    }

    static void TryRemoveLegacyKeyFile()
    {
        try
        {
            var legacy = Path.Combine(Dir, "diag.key");
            if (File.Exists(legacy)) File.Delete(legacy);
        }
        catch { }
    }

    public static void Write(string message)
    {
        if (message == null) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var (key, header) = EnsureKey();

                if (header != null)
                    File.AppendAllText(FilePath, header + Environment.NewLine, Encoding.ASCII);

                var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message;
                File.AppendAllText(FilePath, Encrypt(key, line) + Environment.NewLine, Encoding.ASCII);
            }
        }
        catch { }
    }

    // V-06：本方法是「加密」专用，不验证 GCM 认证标签。
    // 若未来误把它当作解密入口调用，会静默失败——加这行防御性断言让误用立刻显形。
    // 真正的解密只存在于随附的 decrypt-diag.py（刻意不内置进 exe）。
    static string Encrypt(byte[] key, string text)
    {
        if (key == null || key.Length != 32)
            throw new ArgumentException("Encrypt 仅接受 32 字节 AES-256 密钥，本方法不是解密入口");
        var plain = Encoding.UTF8.GetBytes(text);
        var nonce = RandomNumberGenerator.GetBytes(NonceLen);
        var tag = new byte[TagLen];
        var ct = new byte[plain.Length];

        using var aes = new AesGcm(key, TagLen);
        aes.Encrypt(nonce, plain, ct, tag);

        var rec = new byte[NonceLen + TagLen + ct.Length];
        Buffer.BlockCopy(nonce, 0, rec, 0, NonceLen);
        Buffer.BlockCopy(tag, 0, rec, NonceLen, TagLen);
        Buffer.BlockCopy(ct, 0, rec, NonceLen + TagLen, ct.Length);
        return Convert.ToBase64String(rec);
    }
}
