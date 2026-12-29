# -*- coding: utf-8 -*-
"""
ETS 内容包解密模块（讯飞E听说 / iFlytek E听说 学生PC端）
========================================================
从本地已下载的 content_*.zip 中直接解密出题目/答案，无需客户端、无需联网。

算法（逆向自客户端网页主 JS 包 f_000003）：
  1. 每个内容包尾部固定追加 336 字节的「密码信息块」(password info)：
       [0:8]    company      公司标识 -> "MSTCHINA"
       [8:16]   version      版本
       [16:144] pwd          原始密码（去 \\x00 后 trim）
       [144:176] productid   产品标识 -> "EPLAT"
       [176:304] keySerialNum
       [304:336] thisAnswer
  2. 解压密码 = md5(pwd).upper() + md5( md5(pwd).upper() ).upper()
  3. zip 为传统 ZipCrypto 加密（method=8），Python zipfile 带 pwd 即可解开。

另一条分支 getPasswordFromResourcePackage（资源包，尾部 40 字节）:
  取最后 40 字节 utf8 解码，从第 8 个字符起截取，密码 = md5(t).upper() 再套一次 md5。

调用：
    from ets_zipdecrypt import decode_zip, decode_tree, derive_password, parse_password_info
    decode_zip(r"..\\content_911134.zip", r"..\\_out\\content_911134")
"""
import os
import io
import re
import json
import time
import tempfile
import zipfile
import hashlib

__all__ = [
    "PASSWORD_INFO_SIZE",
    "parse_password_info",
    "derive_password",
    "derive_resource_password",
    "decode_zip",
    "decode_tree",
    "decode_tree_memory",
]

PASSWORD_INFO_SIZE = 336          # getPasswordInfoSize()
RESOURCE_PWD_LEN = 40             # getPasswordFromResourcePackage 读取长度
COMPANY, PRODUCTID = "MSTCHINA", "EPLAT"


def _buffer_to_str(b: bytes) -> str:
    return b.decode("utf-8", "ignore").replace("\x00", "").strip()


def parse_password_info(buf: bytes) -> dict:
    """解析尾部 336 字节的密码信息块"""
    if len(buf) < PASSWORD_INFO_SIZE:
        return {}
    blk = buf[-PASSWORD_INFO_SIZE:]
    return {
        "company":      _buffer_to_str(blk[0:8]),
        "version":      _buffer_to_str(blk[8:16]),
        "pwd":          _buffer_to_str(blk[16:144]),
        "productid":    _buffer_to_str(blk[144:176]),
        "keySerialNum": _buffer_to_str(blk[176:304]),
        "thisAnswer":   _buffer_to_str(blk[304:336]),
    }


def derive_password(info: dict) -> str:
    """getPasswordFromPackage -> md5(pwd).upper() + md5(md5(pwd).upper()).upper()"""
    pwd = (info.get("pwd") or "")
    if not pwd or info.get("company") != COMPANY or info.get("productid") != PRODUCTID:
        return ""
    m1 = hashlib.md5(pwd.encode("utf-8")).hexdigest().upper()
    m2 = hashlib.md5(m1.encode("utf-8")).hexdigest().upper()
    return m1 + m2


def derive_resource_password(buf: bytes) -> str:
    """getPasswordFromResourcePackage：尾部 40 字节，.substring(8) 后两次 md5"""
    if len(buf) < RESOURCE_PWD_LEN:
        return ""
    try:
        t = buf[-RESOURCE_PWD_LEN:].decode("utf-8", "ignore")[8:]
    except Exception:
        return ""
    r = hashlib.md5(t.encode("utf-8")).hexdigest().upper()
    return hashlib.md5(r.encode("utf-8")).hexdigest().upper()


def _candidates(info: dict, tail: bytes):
    """按优先级产出候选密码（资源包分支 + 普通包分支）"""
    out = []
    if info:
        out.append(derive_password(info))     # 尾部 336 块
    out.append(derive_resource_password(tail))  # 尾部 40 字节
    if info:
        pwd = info.get("pwd") or ""
        if pwd:
            m1 = hashlib.md5(pwd.encode()).hexdigest().upper()
            out += [m1, pwd, pwd + m1]
            ksn = info.get("keySerialNum") or ""
            if ksn:
                out.append(ksn)
        ta = info.get("thisAnswer") or ""
        if ta:
            out.append(hashlib.md5(ta.encode()).hexdigest().upper())
    seen, uniq = set(), []
    for c in out:
        if c and c not in seen:
            seen.add(c)
            uniq.append(c)
    return uniq


def decode_zip(zip_path: str, out_dir: str = None, verbose: bool = False) -> str:
    """解密一个加密 zip 并落盘到 out_dir（返回 out_dir；失败返回 None）"""
    zip_path = os.path.abspath(zip_path)
    if out_dir is None:
        out_dir = zip_path[:-4] if zip_path.lower().endswith(".zip") else zip_path + ".out"
    os.makedirs(out_dir, exist_ok=True)

    with open(zip_path, "rb") as f:
        blob = f.read()
    tail = blob[-RESOURCE_PWD_LEN:] if len(blob) >= RESOURCE_PWD_LEN else blob
    info = parse_password_info(blob) if len(blob) >= PASSWORD_INFO_SIZE else {}
    cands = _candidates(info, tail)
    if not cands:
        raise RuntimeError("未找到密码信息块（文件过短或尾部异常）: %s" % zip_path)

    zf = zipfile.ZipFile(zip_path)
    names = zf.namelist()
    last_err = None
    for pwd in cands:
        ok = True
        try:
            for n in names:
                data = zf.read(n, pwd=pwd.encode("utf-8"))
                dest = os.path.join(out_dir, n.replace("\\", "/"))
                os.makedirs(os.path.dirname(dest), exist_ok=True)
                # 只写一次：首次成功即落盘
                if not os.path.exists(dest) or os.path.getsize(dest) != len(data):
                    with open(dest, "wb") as f:
                        f.write(data)
        except Exception as e:
            last_err = e
            continue
        if verbose:
            print("  [OK] %s  密码来源=%s" % (os.path.basename(zip_path),
                                              "tail336" if pwd == cands[0] else "备用"))
        return out_dir
    raise RuntimeError("全部候选密码失败 %s (%s)" % (zip_path, last_err))


def open_decoded_zips(zip_path: str):
    """用候选密码打开加密 zip，返回 (ZipFile, password)；都失败返回 (None, None)

    性能关键：先用**体积最小的成员**做密码探针。
    若用 namelist()[0]（常常是几 MB 的 mp3/图片），每个候选密码都要完整解压一次大文件，
    几十个包下来会慢到十几秒；探针用最小文件几乎零成本。"""
    with open(zip_path, "rb") as f:
        blob = f.read()
    tail = blob[-RESOURCE_PWD_LEN:] if len(blob) >= RESOURCE_PWD_LEN else blob
    info = parse_password_info(blob) if len(blob) >= PASSWORD_INFO_SIZE else {}

    try:
        zf = zipfile.ZipFile(zip_path)
    except Exception:
        return None, None

    names = [n for n in zf.namelist() if not n.endswith("/")]
    probe = ""
    if names:
        probe = min(names, key=lambda n: (zf.getinfo(n).file_size, n))
    for pwd in _candidates(info, tail):
        if not probe:
            continue
        try:
            zf.read(probe, pwd=pwd.encode("utf-8"))
            return zf, pwd
        except Exception:
            continue
    try:
        zf.close()
    except Exception:
        pass
    return None, None


def decode_tree_memory(only_sets=None, verbose=False, roots=None):
    """
    纯内存解密：把客户端下载目录里的加密 zip 就地解开，**不落盘任何解密产物**。

    返回 {set_id: {包名(content_911134): {"content.json":obj, "info.json":obj,
                                          "content2.json":obj, "_files": {},
                                          "_read": 懒读闭包(name->bytes)}}}
    ★ 性能优化：只把 .json 读进内存；图片/音频（体积最大的部分）保持惰性，
      等到界面真正要显示图片/播放音频时才解压那一个文件。

    roots：客户端资源根目录（形如 <安装目录>\\temp\\resources）。
           传入则只解这些目录里的包——用于用户手动指定了别的安装目录。
    """
    tree = {}
    for root in (roots if roots is not None else _resources_roots()):
        if not os.path.isdir(root):
            continue
        for sid in sorted(os.listdir(root)):
            sp = os.path.join(root, sid)
            if not os.path.isdir(sp):
                continue
            if only_sets and str(sid) not in [str(s) for s in only_sets]:
                continue
            packs = tree.setdefault(str(sid), {})
            for fn in sorted(os.listdir(sp)):
                if not fn.lower().endswith(".zip"):
                    continue
                zp = os.path.join(sp, fn)
                zf, pwd = open_decoded_zips(zp)
                if zf is None:
                    if verbose:
                        print("  × 解密失败:", zp)
                    continue
                pack, files = {}, {}
                names = [n for n in zf.namelist() if not n.endswith("/")]
                try:
                    for n in names:
                        if not n.lower().endswith(".json"):
                            continue                      # 二进制走懒读，不整体解压
                        data = zf.read(n, pwd=pwd.encode("utf-8"))
                        files[n] = data
                        try:
                            pack[n] = json.loads(data.decode("utf-8", "ignore"))
                        except Exception:
                            pass
                except Exception as e:
                    if verbose:
                        print("  × 读取失败:", zp, e)

                def _make_reader(zf=zf, pwd=pwd, names=names):
                    """惰性读取：只解压调用方指定的那一个文件"""
                    def _read(nm):
                        for n in names:
                            if n == nm or n.split("/")[-1] == nm:
                                return zf.read(n, pwd=pwd.encode("utf-8"))
                        return None
                    return _read

                pack["_files"] = files
                pack["_names"] = names
                pack["_read"] = _make_reader()
                packs[fn[:-4]] = pack
                if verbose:
                    print("  √ 已解密(内存):", zp)
    return tree


def _resources_roots():
    """客户端资源根目录候选"""
    r = []
    for p in (r"C:\Program Files (x86)\ETS\temp\resources",
              r"C:\Program Files\ETS\temp\resources"):
        if os.path.isdir(p):
            r.append(p)
    return r


def default_work_root():
    """解密产物工作目录：%TEMP%\\ETSPaperViewer_dec_<时间戳>
    每次运行都是全新目录，绝不复用历史任何明文产物。"""
    d = os.path.join(tempfile.gettempdir(),
                     "ETSPaperViewer_dec_" + time.strftime("%Y%m%d_%H%M%S"))
    os.makedirs(d, exist_ok=True)
    return d


def decode_tree(cache_root: str = None, only_sets=None, verbose=False,
                use_cache=False):
    """
    扫描客户端下载目录，把所有 *.zip 重新解密到 cache_root。

    cache_root : 解密产物存放根目录（默认 %TEMP%\\ETSPaperViewer_dec_<时间戳>，每次全新）
    only_sets  : set/set_id 列表，限定只解某些套卷
    use_cache  : False（默认，推荐）= 从不复用任何历史明文产物，一律从头解密源文件
                 True              = 仅在本地已有该明文产物时跳过（会读历史缓存）
    返回 (decoded_map, ok_list, fail_list)
        decoded_map: {set_id: [本次解密出的目录...]}
    """
    if cache_root is None:
        cache_root = default_work_root()
    os.makedirs(cache_root, exist_ok=True)

    decoded_map, ok_list, fail_list = {}, [], []
    for root in _resources_roots():
        for sid in sorted(os.listdir(root)):
            sp = os.path.join(root, sid)
            if not os.path.isdir(sp):
                continue
            if only_sets and str(sid) not in [str(s) for s in only_sets]:
                continue
            outs = decoded_map.setdefault(str(sid), [])
            for fn in sorted(os.listdir(sp)):
                if not fn.lower().endswith(".zip"):
                    continue
                zp = os.path.join(sp, fn)
                cid = fn[:-4]                       # content_911134 / template_2272
                out = os.path.join(cache_root, str(sid), cid)
                # 只有显式 use_cache=True 才复用历史明文产物，默认一律重解源文件
                if use_cache and os.path.isdir(out) \
                        and os.path.exists(os.path.join(out, "content.json")):
                    outs.append(out)
                    ok_list.append(zp)
                    continue
                try:
                    decode_zip(zp, out, verbose=verbose)
                    outs.append(out)
                    ok_list.append(zp)
                    if verbose:
                        print("  √", zp, "->", out)
                except Exception as e:
                    fail_list.append((zp, str(e)))
                    if verbose:
                        print("  ×", zp, e)
    return decoded_map, ok_list, fail_list


if __name__ == "__main__":
    import argparse
    ap = argparse.ArgumentParser(description="ETS 内容包解密工具")
    ap.add_argument("zip", nargs="?", help="单个 zip 路径")
    ap.add_argument("-o", "--out", help="输出目录")
    ap.add_argument("-a", "--all", action="store_true", help="解密客户端目录下所有 zip")
    args = ap.parse_args()

    if args.zip:
        print("解密:", decode_zip(args.zip, args.out))
    elif args.all:
        m, ok, fail = decode_tree(verbose=True)
        print("\n成功 %d / 失败 %d" % (len(ok), len(fail)))
        for f in fail:
            print("  失败:", f)
    else:
        ap.print_help()
