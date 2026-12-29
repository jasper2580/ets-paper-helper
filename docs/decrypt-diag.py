#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
ETS 试卷助手 —— 诊断日志解密脚本（独立工具，零依赖，离线可直接跑）

用法：
    python decrypt-diag.py                      # 自动找 %LOCALAPPDATA%\\ETSPaperHelper\\diag.log
    python decrypt-diag.py <diag.log 路径>       # 指定文件
    python decrypt-diag.py <diag.log> -o out.txt # 输出到指定文件
    （也可以直接把 diag.log 拖到这个脚本上）

需要 Python 3.6+。不需要任何第三方库。

密码学部分全部用标准库实现：
    PBKDF2-HMAC-SHA256  -> hashlib
    AES-256             -> 本文件内附实现
    GCM 认证 / 解密      -> 本文件内附实现
"""
import base64
import hashlib
import os
import sys

# ============================================================================
#  1. 与程序里完全一致的参数（改这些就等于换密钥 / 换格式）
# ============================================================================

MASTER = "e7Kq2XvB9mN4tR8pL1wY6cJ3hZ5sD0gF7aU2iE4oP9nM1bV8x"  # 写死在 exe 里的口令
ROUNDS = 120000                                                # PBKDF2 迭代轮数
HEADER = "ETSLOG1"                                             # 日志首行标识
SALT_TAG = "ETSPaperHelper|diag|v1|"                           # 进 PBKDF2 的盐前缀
NONCE_LEN = 12
TAG_LEN = 16

DEFAULT_LOG = os.path.join(
    os.environ.get("LOCALAPPDATA", os.path.expanduser("~")),
    "ETSPaperHelper", "diag.log")


# ============================================================================
#  2. 密钥派生：口令 + 文件首行的盐  ->  32 字节密钥
# ============================================================================

def derive_key(salt_b64: str) -> bytes:
    """复刻 C# DiagLog.DeriveKey：PBKDF2 12 万轮，再混盐做一次 SHA-256。"""
    salt = (SALT_TAG + salt_b64).encode("utf-8")
    k1 = hashlib.pbkdf2_hmac("sha256", MASTER.encode("utf-8"), salt, ROUNDS, 32)
    return hashlib.sha256(k1 + salt).digest()          # 第二轮混合


# ============================================================================
#  3. AES-256（纯 Python，无依赖）
# ============================================================================

SBOX = (
    0x63, 0x7c, 0x77, 0x7b, 0xf2, 0x6b, 0x6f, 0xc5, 0x30, 0x01, 0x67, 0x2b, 0xfe, 0xd7, 0xab, 0x76,
    0xca, 0x82, 0xc9, 0x7d, 0xfa, 0x59, 0x47, 0xf0, 0xad, 0xd4, 0xa2, 0xaf, 0x9c, 0xa4, 0x72, 0xc0,
    0xb7, 0xfd, 0x93, 0x26, 0x36, 0x3f, 0xf7, 0xcc, 0x34, 0xa5, 0xe5, 0xf1, 0x71, 0xd8, 0x31, 0x15,
    0x04, 0xc7, 0x23, 0xc3, 0x18, 0x96, 0x05, 0x9a, 0x07, 0x12, 0x80, 0xe2, 0xeb, 0x27, 0xb2, 0x75,
    0x09, 0x83, 0x2c, 0x1a, 0x1b, 0x6e, 0x5a, 0xa0, 0x52, 0x3b, 0xd6, 0xb3, 0x29, 0xe3, 0x2f, 0x84,
    0x53, 0xd1, 0x00, 0xed, 0x20, 0xfc, 0xb1, 0x5b, 0x6a, 0xcb, 0xbe, 0x39, 0x4a, 0x4c, 0x58, 0xcf,
    0xd0, 0xef, 0xaa, 0xfb, 0x43, 0x4d, 0x33, 0x85, 0x45, 0xf9, 0x02, 0x7f, 0x50, 0x3c, 0x9f, 0xa8,
    0x51, 0xa3, 0x40, 0x8f, 0x92, 0x9d, 0x38, 0xf5, 0xbc, 0xb6, 0xda, 0x21, 0x10, 0xff, 0xf3, 0xd2,
    0xcd, 0x0c, 0x13, 0xec, 0x5f, 0x97, 0x44, 0x17, 0xc4, 0xa7, 0x7e, 0x3d, 0x64, 0x5d, 0x19, 0x73,
    0x60, 0x81, 0x4f, 0xdc, 0x22, 0x2a, 0x90, 0x88, 0x46, 0xee, 0xb8, 0x14, 0xde, 0x5e, 0x0b, 0xdb,
    0xe0, 0x32, 0x3a, 0x0a, 0x49, 0x06, 0x24, 0x5c, 0xc2, 0xd3, 0xac, 0x62, 0x91, 0x95, 0xe4, 0x79,
    0xe7, 0xc8, 0x37, 0x6d, 0x8d, 0xd5, 0x4e, 0xa9, 0x6c, 0x56, 0xf4, 0xea, 0x65, 0x7a, 0xae, 0x08,
    0xba, 0x78, 0x25, 0x2e, 0x1c, 0xa6, 0xb4, 0xc6, 0xe8, 0xdd, 0x74, 0x1f, 0x4b, 0xbd, 0x8b, 0x8a,
    0x70, 0x3e, 0xb5, 0x66, 0x48, 0x03, 0xf6, 0x0e, 0x61, 0x35, 0x57, 0xb9, 0x86, 0xc1, 0x1d, 0x9e,
    0xe1, 0xf8, 0x98, 0x11, 0x69, 0xd9, 0x8e, 0x94, 0x9b, 0x1e, 0x87, 0xe9, 0xce, 0x55, 0x28, 0xdf,
    0x8c, 0xa1, 0x89, 0x0d, 0xbf, 0xe6, 0x42, 0x68, 0x41, 0x99, 0x2d, 0x0f, 0xb0, 0x54, 0xbb, 0x16,
)

_REDUCE = 0xE1000000000000000000000000000000  # GHASH 用的 R 常量


def _xtime(a):
    return ((a << 1) ^ 0x1B) & 0xFF if a & 0x80 else (a << 1)


def _expand_key(key):
    """AES-256 密钥扩展（Nk=8, Nr=14, 60 个字）。"""
    nk, nr = 8, 14
    w = [list(key[4 * i:4 * i + 4]) for i in range(nk)]
    rcon = 1
    for i in range(nk, 4 * (nr + 1)):
        t = list(w[i - 1])
        if i % nk == 0:
            t = t[1:] + t[:1]                 # RotWord
            t = [SBOX[b] for b in t]          # SubWord
            t[0] ^= rcon
            rcon = _xtime(rcon)
        elif i % nk == 4:
            t = [SBOX[b] for b in t]
        w.append([w[i - nk][j] ^ t[j] for j in range(4)])
    return w


def _round_key(w, rnd):
    return bytes(b for i in range(4) for b in w[4 * rnd + i])


def _shift_rows(s):
    # 列主序：state[r + 4c]，第 r 行左移 r
    return [s[r + 4 * ((c + r) % 4)] for c in range(4) for r in range(4)]


def _mix_columns(s):
    out = [0] * 16
    for c in range(4):
        a = s[4 * c:4 * c + 4]
        t = a[0] ^ a[1] ^ a[2] ^ a[3]
        out[4 * c + 0] = a[0] ^ t ^ _xtime(a[0] ^ a[1])
        out[4 * c + 1] = a[1] ^ t ^ _xtime(a[1] ^ a[2])
        out[4 * c + 2] = a[2] ^ t ^ _xtime(a[2] ^ a[3])
        out[4 * c + 3] = a[3] ^ t ^ _xtime(a[3] ^ a[0])
    return out


class AES:
    def __init__(self, key):
        self.w = _expand_key(key)

    def encrypt_block(self, block):
        s = [block[i] ^ _round_key(self.w, 0)[i] for i in range(16)]
        for rnd in range(1, 14):
            s = [SBOX[b] for b in s]
            s = _shift_rows(s)
            s = _mix_columns(s)
            k = _round_key(self.w, rnd)
            s = [s[i] ^ k[i] for i in range(16)]
        s = [SBOX[b] for b in s]
        s = _shift_rows(s)
        k = _round_key(self.w, 14)
        return bytes(s[i] ^ k[i] for i in range(16))


# ============================================================================
#  4. GCM：GHASH + 计数器 + 认证标签
# ============================================================================

def _gmul(a, b):
    z, v = 0, b
    for i in range(128):
        if (a >> (127 - i)) & 1:
            z ^= v
        v = (v >> 1) ^ _REDUCE if v & 1 else v >> 1
    return z


def _ghash(h, data):
    y = 0
    for i in range(0, len(data), 16):
        blk = data[i:i + 16]
        if len(blk) < 16:
            blk = blk + b"\x00" * (16 - len(blk))
        y = _gmul(y ^ int.from_bytes(blk, "big"), h)
    return y


def _pad16(b):
    return b"\x00" * ((16 - len(b) % 16) % 16)


def aes_gcm_decrypt(key, nonce, ct, tag):
    """AES-256-GCM 解密；认证失败抛 ValueError。返回明文字节。"""
    aes = AES(key)
    h = int.from_bytes(aes.encrypt_block(b"\x00" * 16), "big")

    if len(nonce) == 12:
        j0 = nonce + b"\x00\x00\x00\x01"
    else:  # 本项目 nonce 固定 12 字节；这里留个兜底
        j0 = hashlib.sha256(nonce).digest()[:16]
        j0 = j0[:12] + (int.from_bytes(j0[12:], "big") & 0xFFFFFFFF).to_bytes(4, "big")

    # --- CTR 解密：第一个计数器块是 inc32(J0)
    out = bytearray()
    ctr = int.from_bytes(j0[12:], "big")
    for i in range(0, len(ct), 16):
        ctr = (ctr + 1) % (1 << 32)
        blk = j0[:12] + ctr.to_bytes(4, "big")
        ks = aes.encrypt_block(blk)
        chunk = ct[i:i + 16]
        out += bytes(x ^ y for x, y in zip(chunk, ks))
    pt = bytes(out)

    # --- 认证标签：S = GHASH(AAD(len=0) || C || len块)
    lens = (0).to_bytes(8, "big") + (len(ct) * 8).to_bytes(8, "big")
    s = _ghash(h, _pad16(b"") + ct + _pad16(ct) + lens)
    ek = int.from_bytes(aes.encrypt_block(j0), "big")
    expect = (s ^ ek).to_bytes(16, "big")

    if expect != tag:
        raise ValueError("GCM 认证失败（密钥/盐不对，或文件被改过）")
    return pt


# ============================================================================
#  5. 解整份日志
# ============================================================================

def decrypt_log(path):
    with open(path, "rb") as f:
        raw = f.read()

    text = raw.decode("ascii", errors="replace").replace("\r\n", "\n").split("\n")
    if not text or not text[0].startswith(HEADER + " "):
        raise SystemExit("✗ 这不是本程序的日志（首行缺少 '%s' 标识）：%s" % (HEADER, path))

    salt_b64 = text[0][len(HEADER) + 1:].strip()
    key = derive_key(salt_b64)

    lines = []
    bad = 0
    for ln in text[1:]:
        ln = ln.strip()
        if not ln:
            continue
        try:
            rec = base64.b64decode(ln)
            nonce = rec[:NONCE_LEN]
            tag = rec[NONCE_LEN:NONCE_LEN + TAG_LEN]
            ct = rec[NONCE_LEN + TAG_LEN:]
            lines.append(aes_gcm_decrypt(key, nonce, ct, tag).decode("utf-8", errors="replace"))
        except Exception:
            bad += 1
            lines.append("  <这行解密失败，可能是旧格式或文件被截断>")

    if bad:
        lines.append("")
        lines.append("（%d 行解密失败 / 共 %d 行）" % (bad, bad + len(lines) - 1))
    return lines


def main(argv):
    out_path = None
    args = []
    i = 0
    while i < len(argv):
        if argv[i] in ("-o", "--out") and i + 1 < len(argv):
            out_path = argv[i + 1]
            i += 2
            continue
        args.append(argv[i])
        i += 1

    path = args[0] if args else DEFAULT_LOG
    if not os.path.exists(path):
        print("✗ 找不到日志文件：%s" % path)
        print("  （正常位置：%LOCALAPPDATA%\\ETSPaperHelper\\diag.log，先让程序扫一次卷）")
        return 1

    lines = decrypt_log(path)
    body = "\n".join(lines)

    if out_path:
        with open(out_path, "w", encoding="utf-8") as f:
            f.write(body + "\n")
        print("✓ 已解密 %d 行 -> %s" % (len(lines), out_path))
    else:
        print("==== %s ====" % path)
        print(body)
        print("==== 共 %d 行 ====" % len(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
