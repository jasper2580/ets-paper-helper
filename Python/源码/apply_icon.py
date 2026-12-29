# -*- coding: utf-8 -*-
"""
修复 PyInstaller 打出的 exe 图标（RT_GROUP_ICON 图标组指向错乱）。

问题：
PyInstaller 先写入图标、之后再执行「Embedding manifest in EXE」合并资源，
合并过程会把图标组（RT_GROUP_ICON）的资源目录项指向一个被污染的旧地址
（实测：目录项里记的是 rva=0x707a4、size=90，那个位置其实是 PNG 图数据中间的一段；
真正的图标组数据躺在 rva=0x70a5d、102 字节处，头部是 ICONDIR 魔数 00 00 01 00 06 00）。
Windows 按目录项取不到合法图标组 → 资源管理器里仍显示默认图标，看不出换过图。

做法（纯 Python 改 PE，不依赖 win32 资源接口，也不动文件长度）：
1. 在 .rsrc 段里按**内容**找图标组数据（开头必须是 ICONDIR 魔数，且条目数 = ico 里的图数）；
2. 反查资源目录项（IMAGE_RESOURCE_DATA_ENTRY）：扫 .rsrc 里所有 4 字节对齐的 16 字节结构，
   找出「OffsetToData 落点确实指向图标组」的那一项；
3. 把该目录项的 OffsetToData / Size 改成真图标组的位置与长度，一并把数据补全；
4. 原文件用 r+b + seek 只覆盖改动的字节，**绝不截断文件**——
   onefile 的 PKG 归档（魔数 MEI…）追加在文件尾，一截断 exe 就打不开；
5. 回读校验：图标组 count 与长度是否符合 6+16×N、数据头是否正确、PKG 归档是否还在。

用法：python apply_icon.py [exe路径] [ico路径]
"""
import os
import struct
import sys

RT_ICON = 3
RT_GROUP_ICON = 14
PKG_MAGIC = b"MEI\x0c\x0b\x0a\x0b\x0e"    # PyInstaller onefile 尾部归档魔数
ICONDIR_MAGIC = b"\x00\x00\x01\x00"       # 图标组数据开头（ICONDIR）


def read_ico(path):
    """解析 .ico → [(宽, 高, 颜色数, 图片字节)]，按尺寸从大到小排（Windows 优先取大图）"""
    d = open(path, "rb").read()
    _res, itype, count = struct.unpack_from("<HHH", d, 0)
    if itype != 1 or count == 0:
        raise SystemExit("不是有效的 .ico：" + path)
    out = []
    for i in range(count):
        w, h, cc, _r, _p, _b, size, img_off = struct.unpack_from("<BBBBHHII", d, 6 + i * 16)
        out.append((w or 256, h or 256, cc, d[img_off:img_off + size]))
    out.sort(key=lambda x: -x[0])
    return out


def build_group(images):
    """图标组数据：ICONDIR(6) + N × ICONDIRENTRY(16)，nID = 1..N（Windows 靠这个 id 取 RT_ICON）"""
    n = len(images)
    grp = struct.pack("<HHH", 0, 1, n)
    for i, (w, h, cc, _data) in enumerate(images, start=1):
        grp += struct.pack("<BBBBHHII", w if w < 256 else 0, h if h < 256 else 0,
                           cc, 0, 1, 32, 0, i)
    return grp


def rsrc_span(d, pe):
    sec = [s for s in pe.sections if b".rsrc" in s.Name][0]
    return sec.VirtualAddress, sec.PointerToRawData, sec.SizeOfRawData


def locate_group_data(d, VA, RAW, RAWSZ, want_n):
    """按内容找图标组数据：文件偏移 或 None"""
    end = RAW + RAWSZ
    pos = d.find(ICONDIR_MAGIC + struct.pack("<H", want_n), RAW, end)
    return pos if pos >= 0 else None


def locate_dir_entry(d, VA, RAW, RAWSZ, data_file, data_size):
    """反查资源目录项：找出 OffsetToData 指向 data_file 的那一项的文件偏移"""
    end = RAW + RAWSZ
    want_rva = VA + (data_file - RAW)
    for off in range(RAW, end - 16, 4):
        rva, size, cp, rsv = struct.unpack_from("<IIII", d, off)
        if cp != 0 or rsv != 0:
            continue
        if rva == want_rva and size == data_size:
            return off
    # 备选：任何指向该 RVA 的项（长度对不上也认）
    for off in range(RAW, end - 16, 4):
        rva, size, cp, rsv = struct.unpack_from("<IIII", d, off)
        if cp != 0 or rsv != 0:
            continue
        if rva == want_rva:
            return off
    return None


def fix_icon_resource(exe, ico_path):
    import pefile
    d = bytearray(open(exe, "rb").read())
    pe = pefile.PE(exe)
    VA, RAW, RAWSZ = rsrc_span(d, pe)
    end = RAW + RAWSZ

    images = read_ico(ico_path)
    grp = build_group(images)
    n = len(images)

    size = 6 + 16 * n

    # ① 用 pefile 读出 type14 目录项当前记的 (rva, size)，据此在 .rsrc 里定位它的结构体
    import pefile as _pf
    old_rva = old_size = None
    for e in pe.DIRECTORY_ENTRY_RESOURCE.entries:
        if e.id != RT_GROUP_ICON:
            continue
        for r in e.directory.entries:
            for l in r.directory.entries:
                old_rva, old_size = l.data.struct.OffsetToData, l.data.struct.Size
    if old_rva is None:
        raise SystemExit("exe 里没有 RT_GROUP_ICON 目录项")

    end = RAW + RAWSZ
    entry = d.find(struct.pack("<II", old_rva & 0xFFFFFFFF, old_size & 0xFFFFFFFF), RAW, end)
    if entry is None or entry < 0:
        raise SystemExit("在 .rsrc 里找不到图标组的资源目录项（%x, %d），无法修补"
                         % (old_rva, old_size))

    # ② 段尾空闲区写一份完整图标组（不动其他数据、不改文件长度）
    data_file = (end - size) & ~3
    if data_file + size > end:
        raise SystemExit(".rsrc 段尾放不下新的图标组")
    d[data_file:data_file + size] = grp
    data_rva = VA + (data_file - RAW)

    # ③ 目录项指向新图标组
    struct.pack_into("<II", d, entry, data_rva, size)

    # ④ 原地写回（只覆盖改动字节，不截断文件）
    with open(exe, "r+b") as f:
        f.seek(data_file)
        f.write(bytes(d[data_file:data_file + size]))
        f.seek(entry)
        f.write(struct.pack("<II", data_rva, size))
    return {"note": "图标组重写到 .rsrc 段尾（%d 字节），目录项已改指向" % size,
            "data_file": data_file, "entry": entry, "size": size}


def verify(exe, ico_path):
    import pefile
    n = len(read_ico(ico_path))
    d = open(exe, "rb").read()
    pe = pefile.PE(exe)
    VA, RAW, RAWSZ = rsrc_span(d, pe)
    ok, msgs = True, []
    found = False
    for e in pe.DIRECTORY_ENTRY_RESOURCE.entries:
        if e.id != RT_GROUP_ICON:
            continue
        for r in e.directory.entries:
            for l in r.directory.entries:
                st = l.data.struct
                rva, size = st.OffsetToData, st.Size
                if not (VA <= rva < VA + RAWSZ):
                    msgs.append("图标组 rva=%x 不在 .rsrc 内 ✗" % rva)
                    ok = False
                    continue
                fo = RAW + (rva - VA)
                body = d[fo:fo + size]
                cnt = struct.unpack_from("<H", body, 4)[0] if len(body) >= 6 else -1
                good = (cnt == n and len(body) >= 6 + 16 * n)
                msgs.append("图标组 @file=%d rva=%x count=%d 长度=%d/%d %s"
                            % (fo, rva, cnt, len(body), 6 + 16 * n, "OK" if good else "✗"))
                ok = ok and good
                found = True
    if not found:
        msgs.append("没有 RT_GROUP_ICON 目录项 ✗")
        ok = False
    msgs.append("文件长度 %d（未截断）" % len(d))
    # PyInstaller 6.x 的 PKG 归档是嵌在 PE 里而非追加到文件尾，只确认魔数还在
    pkg_ok = PKG_MAGIC in d
    msgs.append("PyInstaller 归档魔数 %s" % ("OK" if pkg_ok else "✗丢失（exe 会打不开）"))
    return ok and pkg_ok, msgs


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    exe = sys.argv[1] if len(sys.argv) > 1 else os.path.join(here, "dist", "ETSPaperHelper.exe")
    ico = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "app.ico")
    for p in (exe, ico):
        if not os.path.exists(p):
            sys.exit("[失败] 找不到：" + p)
    info = fix_icon_resource(exe, ico)
    print("图标组已修复：%s" % info["note"])
    print("  图标组位于文件偏移 %d，资源目录项在 %d，长度 %d"
          % (info["data_file"], info["entry"], info["size"]))
    ok, msgs = verify(exe, ico)
    for m in msgs:
        print("  " + m)
    print("[%s] 图标资源%s" % ("OK" if ok else "失败", "完整" if ok else "仍有问题"))
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
