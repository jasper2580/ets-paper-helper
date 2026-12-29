# -*- coding: utf-8 -*-
"""
ETS 试卷助手（桌面版）
====================================
讯飞E听说 学生PC端 · 本地缓存试卷提取 + 整卷编排 + 答案显示

功能：
  - 自动识别套卷：扫描客户端下载目录里的**原始加密 zip**，强制解密
  - ★ 纯内存解密，零磁盘缓存：不落盘、不读取任何缓存目录 / 历史解密产物，
    每次都从头重新解密；解密结果用完即弃（导出 HTML 时才临时写一份图片）
  - 解密算法（逆向自客户端 JS）：尾部 336 字节密码信息块 -> md5(pwd).upper()+md5(前32).upper()
  - 套卷名称自动识别：接口响应 struct.set_name 优先，内容 real_id 反查兜底，绝不只用 ID 命名
  - 卷面结构：读取模板索引 template_<tid>/info.json（大题标题）与 res.json（满分/分值）
  - 左侧套卷列表（名称自动匹配）
  - 右侧整套试卷编排：5 种题型（选择/角色扮演/朗读/填空/看图）
  - 答案直接显示（无开关）
  - 听力/朗读音频一键播放；题目图片自动显示（需 Pillow）
  - 一键导出 HTML 试卷（可打印/分享）

运行：
  python ets_paper_gui.py            # 打开桌面窗口
  python ets_paper_gui.py --selftest # 仅测试扫描解析（不开窗口）
"""
import os, re, json, glob, html, argparse, subprocess, sys, datetime, threading, shutil, tempfile
import tkinter as tk
from tkinter import ttk, messagebox, filedialog

try:
    from PIL import Image, ImageTk
    HAS_PIL = True
except ImportError:
    HAS_PIL = False

# ---------------- Windows 高 DPI 适配 ----------------
# 不声明 DPI 感知时，系统在 125%/150% 缩放下会把整窗口位图放大 → 界面发虚、字号偏小、
# 控件排布被挤。这里在建立 Tk 之前先声明，保证 1 逻辑像素 = 1 设计像素。
if sys.platform == "win32":
    try:
        import ctypes
        _shcore = getattr(ctypes.windll, "shcore", None)
        if _shcore is not None:
            _shcore.SetProcessDpiAwareness(1)
        else:
            ctypes.windll.user32.SetProcessDPIAware()
    except Exception:
        pass

# ---------------- 路径与常量 ----------------
APP_DIR = os.path.dirname(os.path.abspath(__file__))
if APP_DIR not in sys.path:
    sys.path.insert(0, APP_DIR)
try:
    from ets_zipdecrypt import decode_tree_memory  # 内容包解密模块（纯内存，不落盘）
    HAS_DECRYPT = True
except Exception:
    HAS_DECRYPT = False

ROAMING_ETS = os.path.join(os.environ.get("APPDATA", os.path.expanduser("~")), "ETS")
ZIP_SOURCE = r"C:\Program Files (x86)\ETS\temp\resources"   # 加密内容包（zip）源目录（默认）
LOG_DIRS = [
    r"C:\Program Files (x86)\ETS\logs",
    r"C:\Program Files\ETS\logs",
]

# ---------------- 安装目录（用户可指定） ----------------
CONFIG_DIR = os.path.join(os.environ.get("APPDATA", os.path.expanduser("~")),
                          "ETSPaperViewer")
CONFIG_FILE = os.path.join(CONFIG_DIR, "config.ini")


def _cfg_load():
    """读取安装目录等设置（纯配置，不存放任何解密产物）"""
    cfg = {}
    try:
        import configparser
        cp = configparser.ConfigParser()
        cp.read(CONFIG_FILE, encoding="utf-8")
        if cp.has_section("MAIN"):
            cfg = dict(cp.items("MAIN"))
    except Exception:
        pass
    return cfg


def _cfg_save(key, value):
    try:
        os.makedirs(CONFIG_DIR, exist_ok=True)
        import configparser
        cp = configparser.ConfigParser()
        cp.read(CONFIG_FILE, encoding="utf-8")
        if not cp.has_section("MAIN"):
            cp.add_section("MAIN")
        cp.set("MAIN", str(key), str(value))
        with open(CONFIG_FILE, "w", encoding="utf-8") as f:
            cp.write(f)
    except Exception:
        pass


def _registry_install_dirs():
    """从注册表卸载项里找 ETS 客户端的安装目录"""
    dirs = []
    try:
        import winreg
        bases = [
            (winreg.HKEY_LOCAL_MACHINE,
             r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (winreg.HKEY_LOCAL_MACHINE,
             r"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (winreg.HKEY_CURRENT_USER,
             r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        ]
        for hive, path in bases:
            try:
                k = winreg.OpenKey(hive, path)
            except Exception:
                continue
            i = 0
            while True:
                try:
                    sub = winreg.EnumKey(k, i)
                    i += 1
                except OSError:
                    break
                try:
                    k2 = winreg.OpenKey(k, sub)
                    try:
                        dn = winreg.QueryValueEx(k2, "DisplayName")[0]
                        il = winreg.QueryValueEx(k2, "InstallLocation")[0]
                    finally:
                        winreg.CloseKey(k2)
                    if isinstance(dn, str) and isinstance(il, str) and il.strip():
                        if "ETS" in dn or "听说" in dn or "E听说" in dn:
                            dirs.append(il.strip())
                except Exception:
                    pass
    except Exception:
        pass
    return dirs


def _install_score(d):
    """目录"像不像"安装目录：含 temp\\resources 最像，含 logs / 客户端 exe 次之"""
    if not d or not os.path.isdir(d):
        return -1
    # 只认"强信号"：内容包目录 / 客户端主程序 / 目录名带 ets·听说
    # （单纯有 logs 或 bin 的不算，免得把别的软件目录也列进来）
    s = 0
    name = os.path.basename(os.path.normpath(d))
    low = name.lower()
    if "ets" in low or "听说" in name:
        s += 30
    if os.path.isdir(os.path.join(d, "temp", "resources")):
        s += 100
    try:
        for fn in os.listdir(d):                                 # 客户端主程序
            low2 = fn.lower()
            if low2.endswith(".exe") and ("ets" in low2 or "听说" in fn):
                s += 50
                break
    except Exception:
        pass
    if s >= 30:                                                  # 才算"命中"
        if os.path.isdir(os.path.join(d, "logs")):
            s += 10
    return s


def detect_install_dirs():
    """自动搜索可能的 ETS 安装目录，返回按"像不像"排序的候选列表"""
    cands = []

    def add(p):
        if p:
            cands.append(p)

    # 1) 注册表卸载项里的安装位置
    for p in _registry_install_dirs():
        add(p)
        add(os.path.join(p, "ETS"))
        add(os.path.join(p, "bin"))

    # 2) 系统 / 用户目录（装在非 C 盘也能覆盖到：逐个盘符根找一遍）
    for key in ("ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA", "APPDATA",
                "SystemDrive"):
        base = os.environ.get(key, "")
        if not base:
            continue
        add(base)
        add(os.path.join(base, "ETS"))
        try:
            for sub in os.listdir(base):
                add(os.path.join(base, sub))
                add(os.path.join(base, sub, "ETS"))
        except Exception:
            pass
    for ch in "CDEFGHIJKLMNOP":
        drv = ch + ":\\"
        if not os.path.isdir(drv):
            continue
        for sub in ("Program Files", "Program Files (x86)"):
            add(os.path.join(drv, sub))
        try:
            for sub in os.listdir(drv):
                low = sub.lower()
                if ("ets" in low or "听说" in sub) and \
                        os.path.isdir(os.path.join(drv, sub)):
                    add(os.path.join(drv, sub))
                    add(os.path.join(drv, sub, "ETS"))
        except Exception:
            pass

    # 3) 本 exe 所在目录附近（绿色免安装版）
    try:
        here = os.path.dirname(os.path.abspath(sys.argv[0]))
        add(here)
        add(os.path.join(here, "ETS"))
        add(os.path.join(here, "bin"))
    except Exception:
        pass

    seen, scored = set(), []
    for c in cands:
        if not c or not os.path.isdir(c):
            continue
        c = os.path.abspath(c)
        if c in seen:
            continue
        seen.add(c)
        scored.append((_install_score(c), c))
    scored.sort(key=lambda x: -x[0])
    # 只保留"像安装目录"的：有内容包目录 / 客户端 exe / ets 字样
    return [d for s, d in scored if s >= 12]


def resources_dir_of(install_dir):
    """由安装目录推出内容包目录 <安装目录>\\temp\\resources"""
    if not install_dir:
        return None
    if os.path.basename(os.path.normpath(install_dir)).lower() == "resources":
        return install_dir
    return os.path.join(install_dir, "temp", "resources")


def logs_dir_of(install_dir):
    if not install_dir:
        return None
    return os.path.join(install_dir, "logs")

GLOBAL = {}      # 运行期统计（解密情况等）

TYPE_LABEL = {
    "collector.choose": "选择题",
    "collector.role":   "角色扮演",
    "collector.read":   "朗读短文",
    "collector.fill":   "短文填空",
    "collector.picture": "看图说话",
}
TYPE_COLOR = {
    "选择题": "#2b6cb0", "角色扮演": "#805ad5", "朗读短文": "#d69e2e",
    "短文填空": "#2f9e57", "看图说话": "#dd6b20",
}

# ---------------- 解析逻辑 ----------------

def _strip_tag(s):
    return re.sub(r"ets_th\d+", "", s or "")

def _clean_html(s):
    s = (s or "").replace("</br>", "\n").replace("<br>", "\n").replace("<br/>", "\n")
    s = re.sub(r"</p>\s*<p[^>]*>", "\n", s)
    s = re.sub(r"<[^>]+>", "", s)
    return html.unescape(s).strip()

def _log_json_arrays(txt):
    """从客户端日志里抽出所有 return=[...] 的完整 JSON 数组"""
    for m in re.finditer(r"return=(\[)", txt):
        depth, instr, esc, end = 0, False, False, None
        for i in range(m.start(1), len(txt)):
            c = txt[i]
            if esc:
                esc = False
                continue
            if c == "\\":
                esc = True
                continue
            if c == '"':
                instr = not instr
                continue
            if instr:
                continue
            if c == "[":
                depth += 1
            elif c == "]":
                depth -= 1
                if depth == 0:
                    end = i + 1
                    break
        if not end:
            continue
        try:
            yield json.loads(txt[m.start(1):end])
        except Exception:
            pass


def _walk_dicts(o):
    """递归展开成 dict 序列"""
    stack = [o]
    while stack:
        cur = stack.pop()
        if isinstance(cur, dict):
            yield cur
            stack.extend([v for v in cur.values() if isinstance(v, (dict, list))])
        elif isinstance(cur, list):
            stack.extend([v for v in cur if isinstance(v, (dict, list))])


def _silent_unlink(path):
    """删除临时文件，失败就算了"""
    try:
        if os.path.exists(path):
            os.remove(path)
    except Exception:
        pass


_CATALOG_CACHE = None

def load_set_catalog(force=False, logs_dirs=None):
    """构建套卷目录索引（来自客户端日志里记录的全部接口响应）
    返回 (by_id, by_entity)
      by_id     : {set_id: {"title":真实卷名, "unit":单元名, "column":栏目}}
      by_entity : {内容real_id: set_id}   用于根据内容反查所属套卷
    名称优先级：struct.set_name > set_name > name（name 需像卷名才采用）
    ★ 同一进程内只扫描一次 3.4MB 日志并缓存结果（force=True 强制重读）。
    logs_dirs：用户指定的安装目录下的 logs 会优先读取（ None 时用默认候选）。
    """
    global _CATALOG_CACHE
    if not force and _CATALOG_CACHE is not None:
        return _CATALOG_CACHE[0], _CATALOG_CACHE[1]
    by_id, by_entity = {}, {}
    dirs = list(LOG_DIRS)
    if logs_dirs:
        dirs = [logs_dirs] + [d for d in dirs if os.path.abspath(d) != os.path.abspath(logs_dirs)]
    for d in dirs:
        if not os.path.isdir(d):
            continue
        for fn in sorted(os.listdir(d)):
            if not fn.endswith(".log"):
                continue
            try:
                txt = open(os.path.join(d, fn), encoding="utf-8", errors="ignore").read()
            except Exception:
                continue
            for arr in _log_json_arrays(txt):
                first = arr[0] if isinstance(arr, list) and arr else arr
                body = first.get("body") if isinstance(first, dict) else None
                if body is None:
                    continue
                for dd in _walk_dicts(body):
                    sid = str(dd.get("set_id") or dd.get("id") or "")
                    if not sid.isdigit():
                        continue
                    st = dd.get("struct") if isinstance(dd.get("struct"), dict) else {}
                    # 内容 real_id -> 所属套卷
                    for c in (st.get("contents") or []):
                        if isinstance(c, dict) and str(c.get("real_id", "")).isdigit():
                            by_entity.setdefault(str(c["real_id"]), sid)
                    rec = by_id.setdefault(sid, {"title": "", "unit": "", "column": ""})
                    if rec.get("title"):
                        continue
                    title = ""
                    for candidate in (st.get("set_name"), dd.get("set_name"), dd.get("name")):
                        if isinstance(candidate, str) and candidate.strip():
                            if any(k in candidate for k in ("卷", "题", "模拟", "练习", "Test", "test")):
                                title = candidate.strip()
                                break
                    if title and not rec["title"]:
                        rec["title"] = title
                    for key, field in (("unit", "name"), ("column", "column")):
                        v = dd.get(field)
                        if isinstance(v, str) and v.strip() and not rec.get(key):
                            rec[key] = v.strip()
    _CATALOG_CACHE = (by_id, by_entity)
    return by_id, by_entity


def load_template_index(packs):
    """从内存解密出的包里读模板索引 template_<tid>/ 的
    info.json（大题标题与说明）与 res.json（卷面结构、满分）。"""
    for cid, pack in (packs or {}).items():
        if not str(cid).startswith("template_"):
            continue
        out = {"headings": [], "score": "", "types": []}
        info = pack.get("info.json")
        if isinstance(info, list):
            for e in info:
                v = (e.get("code_value") if isinstance(e, dict) else "") or ""
                v = str(v).strip()
                if v and re.match(r"^[一二三四五六七八九十]+、", v):
                    out["headings"].append(v)
        res = pack.get("res.json")
        if isinstance(res, dict):
            out["score"] = str(res.get("set_score") or "")
            for t in (res.get("exam_type_list") or []):
                if isinstance(t, dict):
                    out["types"].append(
                        f"{t.get('exam_type_name')}（{t.get('exam_type_score')}分）")
        if out["headings"] or out["types"]:
            return out
    return None

def _pack_data(pack, name, real=None):
    """按文件名取二进制（带缓存：同一个文件只解密一次，题目间共享音频/图片）"""
    if not name:
        return None
    real = real or name               # 包内带目录时用真实成员名，命中更快更准
    files = pack.get("_files") or {}
    if name in files:
        return files[name]
    cache = pack.setdefault("_bcache", {})
    if name in cache:
        return cache[name]
    r = pack.get("_read")
    if not callable(r):
        return None
    try:
        b = r(name)
    except Exception:
        b = None
    if b:
        cache[name] = b
    return b


def parse_item(pack, cid=""):
    """解析一个大题包 content_<id>（数据全部来自内存解密，不读任何磁盘缓存）"""
    obj = pack.get("content2.json") or pack.get("content.json") or {}
    if not obj:
        return None
    files = pack.get("_files") or {}
    stype = obj.get("structure_type", "unknown")
    info = obj.get("info", {}) or {}
    item = {"type": stype, "label": TYPE_LABEL.get(stype, stype), "cid": cid}

    def _match(basename):
        """按文件名取原始二进制：先在已读进内存的文件里找，
        找不到再走懒读闭包（解码包zip / 读明文目录里的那一个文件）。"""
        if not basename:
            return None
        for n, b in files.items():
            if n.split("/")[-1] == basename:
                return b
        reader = pack.get("_read")
        if callable(reader):
            try:
                return reader(basename)
            except Exception:
                return None
        return None

    # ★ 性能：这里只登记文件名，**不解压**二进制。
    # ZipCrypto 是纯 Python 逐字节解密（约 1MB/秒），早期版本在解析阶段就把
    # 音频/图片整个解压了一遍，3 套卷要 9 秒；现在改成渲染时才按需解压。
    # 包内成员常带目录（material/content.mp3），而 info.audio 只给文件名，
    # 所以建一层 basename -> 包内真实名字 的索引（纯字符串，不解压）。
    nidx = {}
    for n in (pack.get("_names") or tuple(files.keys())):
        nidx.setdefault(os.path.basename(n), n)
    audio = info.get("audio", "")
    if audio:
        nm = os.path.basename(audio)
        if nm in nidx:
            item["audio"] = {"name": nm, "pack": pack, "_rn": nidx[nm]}
    img = info.get("image", "")
    if img:
        base = img.split("/")[-1]
        if base in nidx:
            item["img"] = {"name": base, "pack": pack, "_rn": nidx[base]}

    if stype == "collector.choose":
        item["stem"] = _clean_html(info.get("st_nr", ""))
        subs = []
        for x in info.get("xtlist", []):
            opts = [{"mc": o.get("xx_mc", ""), "nr": _clean_html(o.get("xx_nr", ""))}
                    for o in x.get("xxlist", [])]
            subs.append({"no": x.get("xt_xh", ""),
                         "nr": _clean_html(x.get("xt_nr", "")),
                         "answer": x.get("answer", ""), "options": opts})
        item["subs"] = subs
    elif stype == "collector.role":
        turns = []
        for q in info.get("question", []):
            ask = _strip_tag(q.get("ask", ""))
            ask = _clean_html(ask.replace("</br>", "\n"))
            ans = "  /  ".join(s.get("value", "") for s in q.get("std", []) if s.get("value"))
            turns.append({"no": q.get("xh", ""), "ask": ask, "answer": ans})
        item["turns"] = turns
    elif stype == "collector.read":
        item["passage"] = _clean_html(info.get("value", ""))
        item["translate"] = _clean_html(info.get("translate", ""))
    elif stype == "collector.fill":
        item["passage"] = _clean_html(info.get("value", ""))
        item["blanks"] = [(str(s.get("xth", s.get("th", ""))), s.get("value", ""))
                          for s in info.get("std", [])]
    elif stype == "collector.picture":
        item["passage"] = _clean_html(info.get("value", ""))
        item["keypoint"] = _clean_html((info.get("keypoint", "") or "").replace("</br>", "\n"))
        item["models"] = [s.get("value", "") for s in info.get("std", []) if s.get("value")]
    return item

def _dir_to_packs(root):
    """把一个磁盘目录（ETS 客户端自解压的 content_* 目录）转成和内存解密一样的结构，
    这样无论数据来自强制解密还是客户端自解压，后面走同一套解析。"""
    packs = {}
    try:
        names = sorted(os.listdir(root))
    except Exception:
        return packs
    for cid in names:
        p = os.path.join(root, cid)
        if not (os.path.isdir(p)
                and (cid.startswith("content_") or cid.startswith("template_"))):
            continue
        pack, files = {}, {}
        binfiles = []
        for fn in sorted(os.listdir(p)):
            fp = os.path.join(p, fn)
            if not os.path.isfile(fp):
                continue
            if not fn.lower().endswith(".json"):
                binfiles.append((fn, fp))       # 图片/音频：只记路径，不预读
                continue
            data = open(fp, "rb").read()
            files[fn] = data
            try:
                pack[fn] = json.loads(data.decode("utf-8", "ignore"))
            except Exception:
                pass
        if pack:
            def _read(nm, binfiles=binfiles):
                for n, fp in binfiles:
                    if n == nm:
                        return open(fp, "rb").read()
                return None
            pack["_files"] = files
            pack["_names"] = [n for n, _ in binfiles] + list(files)
            pack["_read"] = _read
            packs[cid] = pack
    return packs


def _collect_items(packs):
    """从内存解密出的包字典 {content_911134: pack, ...} 收集排序后的 item 列表"""
    items = []
    for cid in sorted(packs.keys(),
                      key=lambda c: int(re.search(r"(\d+)$", c).group(1))
                      if re.search(r"(\d+)$", c) else 0):
        it = parse_item(packs[cid], cid)
        if it:
            items.append(it)
    return items


def _resolve_names(sd, root, by_id, by_entity):
    """确定套卷显示名：优先接口里的 struct.set_name；
    再按内容 real_id 反查所属套卷；最后才用 ID 兜底。返回 (title, subtitle)"""
    rec = by_id.get(sd) or {}
    title, unit = rec.get("title", ""), rec.get("unit", "")
    if not title:
        rids = []
        for cid in (root.keys() if isinstance(root, dict) else []):
            m = re.fullmatch(r"content_(\d+)", str(cid))
            if m:
                rids.append(m.group(1))
        for rid in sorted(rids):
            owner = by_entity.get(rid)
            if not owner:
                continue
            r2 = by_id.get(owner) or {}
            if r2.get("title"):
                title, unit = r2["title"], r2.get("unit", "")
                break
    if not title:
        title = "套卷 " + sd          # 仅在日志里完全找不到名称时兜底
    sub = " · ".join(x for x in [unit, rec.get("column", "")] if x)
    return title, sub


def scan_sets(resources_dir=None, logs_dir=None):
    """自动识别所有套卷 -> {set_id: {"name":..., "items":[...]}}

    resources_dir / logs_dir：界面上用户指定的安装目录对应的
    temp\\resources（内容包）与 logs（卷名索引）目录；都为空则回到默认路径。

     硬规则：
      1. 不落盘、不读取任何缓存目录（%LOCALAPPDATA%\\ETSPaperViewer\\decoded、
         %TEMP% 下的解密产物等一律不用）——解密在内存里完成，用完即弃。
      2. 强制从客户端下载目录的原始加密 zip 重新解密，源文件没了就是没题。
      3. 兜底才读 ETS 客户端自己解压出来的明文目录（非本工具缓存，来源会明确标记）。

    resources_dir / logs_dir：用户在界面上指定的安装目录对应的
    temp\\resources（内容包）与 logs（卷名索引）目录。"""
    by_id, by_entity = load_set_catalog(logs_dirs=(logs_dir or None))
    sets = {}
    roots = [resources_dir] if resources_dir else None

    # 1) 纯内存强制解密
    if HAS_DECRYPT:
        try:
            tree = decode_tree_memory(roots=roots)
        except Exception as e:
            tree, err = {}, str(e)
            GLOBAL["decode_err"] = err
        else:
            err = ""
            for sd, packs in sorted(tree.items()):
                it = _collect_items(packs)
                if it:
                    title, sub = _resolve_names(sd, packs, by_id, by_entity)
                    sets[sd] = {"name": title, "sub": sub, "items": it,
                                "src": "解密（纯内存）",
                                "tpl": load_template_index(packs)}
        GLOBAL["decoded"] = {"ok": len(tree), "fail": [], "err": err}
    else:
        GLOBAL["decoded"] = {"ok": 0, "fail": [], "err": "解密模块未加载"}

    # 2) 兜底：ETS 客户端自己解压的明文目录
    if os.path.isdir(ROAMING_ETS):
        for sd in sorted(os.listdir(ROAMING_ETS)):
            if sd in sets:
                continue
            sp = os.path.join(ROAMING_ETS, sd)
            if not os.path.isdir(sp):
                continue
            packs = _dir_to_packs(sp)
            items = _collect_items(packs)
            if items:
                title, sub = _resolve_names(sd, packs, by_id, by_entity)
                sets[sd] = {"name": title, "sub": sub, "items": items,
                            "src": "客户端自解压目录", "tpl": load_template_index(packs)}
    return sets, by_id

# ---------------- 渲染 HTML 导出 ----------------
def export_html(sets, sid, path):
    import html as H
    esc = H.escape
    data = sets[sid]
    parts = ["<!doctype html><html lang=zh-CN><head><meta charset=utf-8>",
             "<title>" + esc(data["name"]) + "</title><style>",
             "body{font-family:'Microsoft YaHei';max-width:820px;margin:24px auto;padding:0 16px;color:#1f2329}",
             "h1{font-size:22px;border-bottom:2px solid #2b6cb0;padding-bottom:8px}",
             ".q{border:1px solid #e2e5e9;border-radius:10px;padding:14px 18px;margin:14px 0}",
             ".badge{background:#2b6cb0;color:#fff;border-radius:20px;padding:2px 10px;font-size:12px}",
             ".opt{padding:5px 10px;margin:3px 0;background:#f7f9fb;border-radius:6px}",
             ".ok{background:#e6f7ec;font-weight:600}",
             ".ans{color:#2f9e57;margin-top:6px}",
             "img{max-width:100%}",
             ".sub{color:#6b7280;font-size:14px;margin:2px 0 10px}",
             ".head{color:#3b5c86;font-size:14px;font-weight:600;margin:6px 0 2px}",
             ".score{display:inline-block;background:#fff7e0;color:#b7791f;",
             "border-radius:6px;padding:2px 10px;font-size:13px;font-weight:600;margin-right:10px}",
             "</style></head><body><h1>" + esc(data["name"]) + "</h1>"]
    if data.get("sub"):
        parts.append('<div class=sub>' + esc(data["sub"]) + "</div>")
    tpl = data.get("tpl")
    if tpl:
        if tpl.get("score"):
            parts.append('<span class=score>本卷满分 ' + esc(tpl["score"]) + " 分</span>")
        if tpl.get("types"):
            parts.append('<div class=sub>' + esc("　".join(tpl["types"])) + "</div>")
        for hd in tpl.get("headings", []):
            parts.append('<div class=head>' + esc(hd) + "</div>")
    for i, it in enumerate(data["items"], 1):
        parts.append('<div class=q><span class=badge>' + esc(it["label"]) + "</span> 第" + str(i) + "题")
        # 图片：导出时才落盘一份（平时解密产物不留在磁盘上）
        im = it.get("img")
        if im:
            base = os.path.splitext(os.path.basename(im["name"]))[0] or "img"
            ext = os.path.splitext(im["name"])[1] or ".png"
            fname = "img_%d%s" % (i, ext)
            try:
                data = _pack_data(im.get("pack") or {}, im["name"])
                if not data:
                    raise ValueError("图片数据为空")
                with open(os.path.join(os.path.dirname(path), fname), "wb") as f:
                    f.write(data)
                parts.append('<br><img src="' + esc(fname) + '">')
            except Exception:
                parts.append('<br>［图片：' + esc(im["name"]) + '］')
        if it["type"] == "collector.choose":
            if it.get("stem"):
                parts.append("<p>" + it["stem"] + "</p>")
            for s in it["subs"]:
                parts.append("<p><b>" + esc(str(s["no"])) + ".</b> " + s["nr"] + "</p>")
                for o in s["options"]:
                    cls = "opt ok" if o["mc"] == s["answer"] else "opt"
                    parts.append('<div class="' + cls + '">' + esc(o["mc"]) + ". " + esc(o["nr"]) + "</div>")
                parts.append('<div class=ans>答案：<b>' + esc(s["answer"]) + "</b></div>")
        elif it["type"] == "collector.role":
            for t in it["turns"]:
                parts.append("<p>" + t["ask"].replace("\n", "<br>") + "</p>")
                parts.append('<div class=ans>正确应答：<b>' + esc(t["answer"]) + "</b></div>")
        elif it["type"] == "collector.read":
            parts.append("<p>" + it["passage"].replace("\n", "<br>") + "</p>")
            if it.get("translate"):
                parts.append('<div class=ans>译文：' + it["translate"].replace("\n", "<br>") + "</div>")
        elif it["type"] == "collector.fill":
            parts.append("<p>" + it["passage"].replace("\n", "<br>") + "</p>")
            if it.get("blanks"):
                parts.append('<div class=ans>填空答案：' + "；".join(esc(k) + "→" + esc(v) for k, v in it["blanks"]) + "</div>")
        elif it["type"] == "collector.picture":
            parts.append("<p>" + it["passage"].replace("\n", "<br>") + "</p>")
            if it.get("keypoint"):
                parts.append('<div class=ans><b>要点：</b><br>' + it["keypoint"].replace("\n", "<br>") + "</div>")
            for j, m in enumerate(it.get("models", []), 1):
                parts.append('<div class=ans>范例' + str(j) + '：' + esc(m) + "</div>")
        parts.append("</div>")
    parts.append("<p style='color:#999;font-size:12px'>ETS 试卷助手导出 · " +
                 datetime.datetime.now().strftime("%Y-%m-%d %H:%M") + "</p></body></html>")
    open(path, "w", encoding="utf-8").write("\n".join(parts))
    return path

# ---------------- GUI ----------------
# ==================== 左侧：套卷列表（卡片式） ====================
class SetList(tk.Frame):
    """套卷列表：每张卡片显示卷名 / 题数 / 满分 / 大题数 / 音频图片 / 来源徽章。

    支持：鼠标悬停变亮、点击选中、↑↓ 键切换、滚轮滚动、选中蓝色左边条。
    """

    C_BG, C_HOVER, C_SEL = "#ffffff", "#f4f8fd", "#e9f2fd"
    BAR_IDLE, BAR_SEL = "#dde4ee", "#2b6cb0"
    SEP_IDLE, SEP_SEL = "#e5e9ef", "#bcd6f2"
    SRC_TAG = {"解密（纯内存）": "✔ 内存解密",
               "客户端自解压目录": "客户端目录"}

    def __init__(self, master, on_select=None):
        super().__init__(master, bg="#f7f9fc")
        self.on_select = on_select
        self.cards = []
        self._sel = -1
        self._wraps = []      # 需要随列表宽度自适应折行的标签

        head = tk.Frame(self, bg="#f7f9fc")
        head.pack(fill="x", padx=12, pady=(11, 8))
        tk.Label(head, text="套卷列表", bg="#f7f9fc", fg="#1f2937",
                 font=("Microsoft YaHei", 11, "bold")).pack(side="left")
        self.count = tk.Label(head, text="", bg="#e2eaf4", fg="#4b6d9c",
                              font=("Microsoft YaHei", 9), padx=8, pady=1)
        self.count.pack(side="left", padx=(6, 0))

        area = tk.Frame(self, bg="#f7f9fc")
        area.pack(fill="both", expand=True, padx=8, pady=(0, 9))
        self.vsb = ttk.Scrollbar(area, orient="vertical")
        self.vsb.pack(side="right", fill="y")
        self.canvas = tk.Canvas(area, bg="#f7f9fc", highlightthickness=0,
                                yscrollcommand=self.vsb.set)
        self.vsb.configure(command=self.canvas.yview)
        self.canvas.pack(side="left", fill="both", expand=True)
        self.win = tk.Frame(self.canvas, bg="#f7f9fc")
        self.cid = self.canvas.create_window((0, 0), window=self.win, anchor="nw")
        self.win.bind("<Configure>", self._on_win_cfg)
        self.canvas.bind("<Configure>", self._on_canvas_cfg)
        self.canvas.bind("<MouseWheel>", lambda e: self._wheel(1 if e.delta > 0 else -1))
        self.canvas.bind("<Button-4>", lambda e: self._wheel(-1))
        self.canvas.bind("<Button-5>", lambda e: self._wheel(1))
        self.canvas.bind("<Button-1>", self._on_click)
        self.canvas.bind("<Up>", lambda e: self.select(self._sel - 1))
        self.canvas.bind("<Down>", lambda e: self.select(self._sel + 1))

    # ---- 滚动 / 尺寸 ----
    def _wheel(self, d):
        self.canvas.yview_scroll(d, "units")
        return "break"

    def _on_win_cfg(self, _e):
        self.canvas.configure(scrollregion=self.canvas.bbox("all"))
        self.canvas.itemconfigure(self.cid, width=self.win.winfo_width())
        self.fit_wrap()

    # ---- 折行宽度自适应：列表被拖动/窗口缩放时，卡片文字跟着重排 ----
    def fit_wrap(self):
        avail = (self.win.winfo_width() or self.winfo_width() or 280) - 46
        for lb in self._wraps:
            try:
                lb.configure(wraplength=max(60, avail - lb._wrapw))
            except Exception:
                pass

    def reg_wrap(self, w, pad=8):
        w._wrapw = pad
        if not any(x is w for x in self._wraps):
            self._wraps.append(w)
        try:
            w.configure(wraplength=max(60, (self.win.winfo_width() or 300) - 46 - w._wrapw))
        except Exception:
            pass

    def _on_canvas_cfg(self, e):
        self.canvas.itemconfigure(self.cid, width=e.width)

    # ---- 数据 ----
    def set_items(self, items, sel=0):
        self._purge()
        for sid, d in items:
            self.cards.append(self._mk_card(sid, d))
        self.count.config(text="%d 套" % len(items))
        if not self.cards:
            box = tk.Frame(self.win, bg="#f7f9fc")
            box.pack(fill="x", padx=6, pady=10)
            tk.Label(box, text="— 未识别到套卷 —", bg="#f7f9fc", fg="#9aa3b2",
                     font=("Microsoft YaHei", 9)).pack(anchor="w", padx=12, pady=6)
        else:
            self.select(sel)

    def clear(self):
        self._purge()
        self.count.config(text="")

    def _purge(self):
        for w in self.win.winfo_children():
            w.destroy()
        self.cards = []
        self._wraps = []
        self._sel = -1

    def current_sid(self):
        if 0 <= self._sel < len(self.cards):
            return self.cards[self._sel]["sid"]
        return None

    # ---- 卡片 ----
    def _mk_card(self, sid, d):
        tpl = d.get("tpl") or {}
        score = (tpl.get("score") or "").strip()
        ntype = len(tpl.get("types") or [])
        items = d.get("items") or []
        n_aud = sum(1 for x in items if x.get("audio"))
        n_img = sum(1 for x in items if x.get("img"))
        src = d.get("src", "")
        badge = self.SRC_TAG.get(src, src or "")

        card = tk.Frame(self.win, bg=self.C_BG, highlightthickness=1,
                        highlightbackground=self.SEP_IDLE, cursor="hand2")
        card.pack(fill="x", padx=6, pady=4)
        bar = tk.Frame(card, bg=self.BAR_IDLE, width=3)
        bar.pack(side="left", fill="y")
        body = tk.Frame(card, bg=self.C_BG)
        body.pack(side="left", fill="both", expand=True, padx=9, pady=9)

        title = tk.Label(body, text=d.get("name", ""), bg=self.C_BG, fg="#1f2937",
                         font=("Microsoft YaHei", 10, "bold"), justify="left",
                         anchor="w", cursor="hand2")
        title.pack(fill="x")
        self.reg_wrap(title, 2)
        meta = "  ·  ".join(x for x in [f"{len(items)} 题",
                                        f"满分 {score}" if score else "",
                                        f"{ntype} 大题" if ntype else ""] if x)
        mlb = tk.Label(body, text=meta, bg=self.C_BG, fg="#8b95a5",
                       font=("Microsoft YaHei", 9), anchor="w", cursor="hand2")
        mlb.pack(fill="x", pady=(5, 0))
        self.reg_wrap(mlb, 2)
        row = tk.Frame(body, bg=self.C_BG)
        row.pack(fill="x", pady=(7, 0))
        for txt, bg, fg in ((badge, "#e6f0fb", "#2b6cb0"),
                            (f"音频 {n_aud}" if n_aud else "", "#eaf5ec", "#2f8f55"),
                            (f"图片 {n_img}" if n_img else "", "#fdf1e3", "#b7791f")):
            if txt:
                tk.Label(row, text=txt, bg=bg, fg=fg, font=("Microsoft YaHei", 8),
                         padx=7, pady=1, cursor="hand2").pack(side="left", padx=(0, 5))

        # 注意：bar 不进 subs，否则会被背景色循环覆盖掉选中蓝条
        subs = [card, body, title, row] + list(row.winfo_children())
        rec = {"sid": sid, "frame": card, "bar": bar, "subs": subs}
        for w in subs:
            w.bind("<Enter>", lambda e, i=len(self.cards): self._paint(i, False, hover=True))
            w.bind("<Leave>", lambda e, i=len(self.cards): self._paint(i, False))
            w.bind("<Button-1>", lambda e, i=len(self.cards): self.select(i))
        return rec

    # ---- 状态 ----
    def _paint(self, i, on=False, hover=False):
        if not (0 <= i < len(self.cards)):
            return
        c = self.cards[i]
        bg = self.C_SEL if on else (self.C_HOVER if hover else self.C_BG)
        c["bar"].configure(bg=self.BAR_SEL if on else self.BAR_IDLE)
        c["frame"].configure(bg=bg,
                             highlightbackground=self.SEP_SEL if on else self.SEP_IDLE)
        for w in c["subs"]:
            try:
                w.configure(bg=bg)
            except Exception:
                pass

    def select(self, i, fire=True):
        if not self.cards:
            return
        i = max(0, min(i, len(self.cards) - 1))
        if i == self._sel:
            return
        for k, c in enumerate(self.cards):
            self._paint(k, on=(k == i))
        self._sel = i
        self.canvas.yview_moveto(0)
        if fire and self.on_select:
            self.on_select(self.cards[i]["sid"])

    def _on_click(self, e):
        for i, c in enumerate(self.cards):
            f = c["frame"]
            x0, y0 = f.winfo_rootx(), f.winfo_rooty()
            if x0 <= e.x_root <= x0 + f.winfo_width() and \
               y0 <= e.y_root <= y0 + f.winfo_height():
                self.select(i)
                break
        return "break"


class App(tk.Tk):
    """★ 全程单窗口：协议页 → 安装目录页 → 主界面，都是同一个 tk.Tk 里的页面切换，
    任何时候都不会多出第二个窗口。"""

    def __init__(self):
        super().__init__()
        self._apply_window_icon()
        self.title("ETS 试卷助手 · 本地缓存整卷提取（含答案）")
        self.configure(bg="#f5f6f8")
        self.sets = {}
        self._photos = []   # 防图片被GC
        self._wraps = []    # 右侧区需要随宽度自适应的标签
        self._imgs = []     # 右侧区题目图片（可随宽度重绘）
        self._geo_key = None
        self._geo_size = None
        # 安装目录：优先用用户在界面里指定并保存过的，其次自动探测
        cfg = _cfg_load()
        self.install_dir = (cfg.get("install_dir") or "").strip()
        if not self.install_dir or _install_score(self.install_dir) < 0:
            auto = detect_install_dirs()
            if auto:
                self.install_dir = auto[0]
        self.agree_ack = str(cfg.get("agree_ack", "0")) == "1"   # 已确认过协议
        self._build_style()
        # ★ 初始窗口尺寸按屏幕自适应：小本/低分辨率也不会被切掉，大屏也不会小得难看
        self.fit_geometry(900, 620, 860, 560, cfg.get("geo_agree"))
        self.bind("<Configure>", self._on_win_cfg_event)
        # 向导容器（第 1、2 屏挂在这里，进主界面时整体销毁）
        self._wiz = tk.Frame(self, bg="#f5f6f8")
        self._wiz.pack(fill="both", expand=True)
        self._wiz_page = None
        self._show_agreement()

    # ================= 窗口图标 =================
    def _apply_window_icon(self):
        """把内嵌图标设成窗口标题栏 / 任务栏图标（失败也不影响主流程）"""
        try:
            from io import BytesIO
            data = _icon_bytes()
            if not data:
                return
            self.iconphoto(True, tk.PhotoImage(file=BytesIO(data)))
        except Exception:
            pass

    # ================= 尺寸自适应 =================
    def fit_geometry(self, want_w, want_h, min_w, min_h, saved=None):
        """按当前屏幕可用区域计算窗口初始大小：
        - 不超过屏幕（避免窗口底边被任务栏/屏幕切掉）
        - 不小于最小尺寸（但屏幕实在太小就退让到屏幕大小，至少能完整看到）
        - saved：上次用过的 "宽x高"，在合理范围内就优先沿用
        """
        try:
            sw, sh = self.winfo_screenwidth(), self.winfo_screenheight()
            max_w, max_h = max(640, sw - 16), max(440, sh - 48)   # 留出任务栏
            # 大屏 / 高 DPI 屏：等比放大一点，别开得空荡荡；小屏则原样或更小
            scale = min(1.30, max(1.0, sw / 1800.0))
            w = min(int(want_w * scale), max_w)
            h = min(int(want_h * scale), max_h)
            if saved:
                try:
                    sw2, sh2 = (int(x) for x in str(saved).split("x")[:2])
                    if 480 <= sw2 <= max_w and 320 <= sh2 <= max_h:
                        w, h = sw2, sh2
                except Exception:
                    pass
            self.minsize(min(min_w, max_w), min(min_h, max_h))
            x, y = max(0, (sw - w) // 2), max(0, (sh - h) // 6)
            self.geometry("%dx%d+%d+%d" % (w, h, x, y))
        except Exception:
            pass

    def _on_win_cfg_event(self, e):
        """窗口尺寸变化 → 顶栏/底栏/内容区统一重排（去抖，避免拖边框时闪）"""
        if getattr(self, "_adapt_id", None):
            return
        self._adapt_id = self.after(90, self._adapt_run)

    def _adapt_run(self):
        self._adapt_id = None
        if not self.winfo_exists():
            return
        w, h = self.winfo_width(), self.winfo_height()
        # 顶栏：窄屏时先砍副标题
        if getattr(self, "top_sub", None):
            try:
                self.top_sub.config(text="" if w < 1000 else self.top_sub_txt)
            except Exception:
                pass
        # 底栏：空间不够时按优先级依次隐藏次要声明
        self._adapt_footer()
        # 记住窗口大小（停手 1 秒后再存，拖边框时不狂写配置）
        if w > 400 and h > 300:
            key = "geo_agree" if self._wiz_page else "geo_main"
            if (self._geo_key, self._geo_size) != (key, (w, h)):
                self._geo_key, self._geo_size = key, (w, h)
                try:
                    self.after(1000, lambda k=key, a=w, b=h: _cfg_save(k, "%dx%d" % (a, b)))
                except Exception:
                    pass

    def _adapt_footer(self):
        """底栏空间不足时自动让位，保证「本工具 / 免费使用」始终可见"""
        footrow = getattr(self, "_footrow", None)
        if not footrow:
            return
        try:
            # 目录文字先按可用宽度截断（从左侧砍掉，保留盘符尾部）
            full = getattr(self, "_dir_full", "")
            avail_px = max(60, footrow.winfo_width() - 250)
            maxc = max(10, min(len(full), int(avail_px / 6.4)))
            self.dir_label.config(text=(("…" + full) if len(full) > maxc else full))
            need = footrow.winfo_reqwidth()
            for lb in (self.foot_dev, self.foot_free, self.foot_ban):
                lb.pack(side="left")
                self.update_idletasks()
                need = footrow.winfo_reqwidth()
                if need <= footrow.winfo_width():
                    break
                lb.pack_forget()
        except Exception:
            pass

    # ================= 第 1 屏：使用协议（不同意 = 直接退出） =================
    def _show_agreement(self):
        """同窗口内切到第 1 步：协议 / 免责声明（卡片式版式）"""
        self._wiz_page = "agree"
        for w in self._wiz.winfo_children():
            w.destroy()
        self._wiz_wraps = []          # [(label, 预留宽度), ...] 随窗口自适应

        # ---------- 顶部品牌条 ----------
        head = tk.Frame(self._wiz, bg="#2b6cb0")
        head.pack(fill="x")

        hl = tk.Frame(head, bg="#2b6cb0")
        hl.pack(fill="x", padx=20, pady=(16, 0))
        logo = tk.Frame(hl, bg="#ffffff")
        tk.Label(logo, text="ETS", bg="#ffffff", fg="#2b6cb0",
                 font=("Microsoft YaHei", 15, "bold"), padx=12, pady=5).pack()
        logo.pack(side="left")
        tk.Label(hl, text="使用协议与免责声明", bg="#2b6cb0", fg="#ffffff",
                 font=("Microsoft YaHei", 17, "bold")).pack(side="left", padx=(12, 0),
                                                            pady=(2, 0))
        tk.Label(hl, text="请完整阅读下方条款后再继续", bg="#2b6cb0", fg="#b9d3ee",
                 font=("Microsoft YaHei", 10)).pack(side="left", padx=(10, 0), pady=(8, 0))

        sl = tk.Frame(head, bg="#2b6cb0")
        sl.pack(fill="x", padx=20, pady=(0, 14))
        tk.Label(sl, text="第 1 / 2 步", bg="#2b6cb0", fg="#b9d3ee",
                 font=("Microsoft YaHei", 9)).pack(side="right", pady=(12, 0))
        tk.Label(sl, text="②  选择安装目录", bg="#2b6cb0", fg="#9dc0e4",
                 font=("Microsoft YaHei", 9), padx=10, pady=3,
                 highlightthickness=1, highlightbackground="#4b84c4").pack(side="left",
                                                                           padx=(0, 8))
        tk.Label(sl, text="①  协议与声明", bg="#ffffff", fg="#2b6cb0",
                 font=("Microsoft YaHei", 9, "bold"), padx=10, pady=3).pack(side="left")
        tk.Frame(head, bg="#1e4f85", height=2).pack(fill="x")

        # ---------- 可滚动主体 ----------
        body = tk.Frame(self._wiz, bg="#eef1f6")
        body.pack(fill="both", expand=True, padx=18, pady=(14, 8))
        cv = tk.Canvas(body, bg="#eef1f6", highlightthickness=0, bd=0)
        sb = ttk.Scrollbar(body, orient="vertical", command=cv.yview)
        cv.configure(yscrollcommand=sb.set)
        sb.pack(side="right", fill="y")
        cv.pack(side="left", fill="both", expand=True)
        inner = tk.Frame(cv, bg="#eef1f6")
        win = cv.create_window((0, 0), window=inner, anchor="nw")

        def _relayout(e=None):
            w = inner.winfo_width()
            if w < 50:
                return
            cv.configure(scrollregion=cv.bbox("all"))
            cv.itemconfigure(win, width=w)
            for lb, extra in getattr(self, "_wiz_wraps", []):
                try:
                    lb.configure(wraplength=max(220, w - 62 - extra))
                except Exception:
                    pass

        inner.bind("<Configure>", _relayout)

        # ---------- 卡片 ----------
        def card(parent, title, tip, accent):
            pad = tk.Frame(parent, bg="#eef1f6")
            pad.pack(fill="x", pady=(0, 13))
            box = tk.Frame(pad, bg="#ffffff", highlightthickness=1,
                           highlightbackground="#dde3ea")
            box.pack(fill="x")
            tk.Frame(box, bg=accent, height=4).pack(fill="x")
            hf = tk.Frame(box, bg="#ffffff")
            hf.pack(fill="x", padx=15, pady=(10, 9))
            tk.Label(hf, text=title, bg="#ffffff", fg=accent,
                     font=("Microsoft YaHei", 11, "bold")).pack(side="left")
            if tip:
                tk.Label(hf, text=tip, bg="#ffffff", fg="#9aa4b2",
                         font=("Microsoft YaHei", 9)).pack(side="right")
            b = tk.Frame(box, bg="#ffffff")
            b.pack(fill="x", padx=15, pady=(0, 13))
            return b

        def wrapable(lb, extra=0):
            self._wiz_wraps.append((lb, extra))

        # 卡片一：做什么
        b = card(inner, "一、本软件是做什么的", "5 秒看懂", "#2b6cb0")
        lb = tk.Label(b, text=AG_SECTIONS[0]["para"], bg="#ffffff", fg="#333a45",
                      justify="left", font=("Microsoft YaHei", 10), anchor="w")
        lb.pack(anchor="w")
        wrapable(lb)
        nf = tk.Frame(b, bg="#eef6ff", highlightthickness=0)
        nf.pack(fill="x", pady=(11, 0))
        nb = tk.Label(nf, text="★ " + AG_SECTIONS[0]["note"], bg="#eef6ff", fg="#1b4f80",
                      justify="left", font=("Microsoft YaHei", 10), padx=11, pady=8,
                      anchor="w")
        nb.pack(fill="x")
        wrapable(nb)

        # 卡片二：两步怎么用
        b = card(inner, "二、接下来两步怎么用", "按顺序走", "#3f7cc4")
        for no, s in zip(("①", "②", "③"), AG_SECTIONS[1]["steps"]):
            r = tk.Frame(b, bg="#ffffff")
            r.pack(fill="x", pady=(9, 0))
            tk.Label(r, text=no, bg="#e3edf8", fg="#2b6cb0", padx=9,
                     font=("Microsoft YaHei", 11, "bold")).pack(side="left", padx=(0, 11))
            tx = tk.Label(r, text=s, bg="#ffffff", fg="#333a45", justify="left",
                          font=("Microsoft YaHei", 10), anchor="w")
            tx.pack(side="left", fill="x", expand=True)
            wrapable(tx, 34)
        tf = tk.Frame(b, bg="#f2fbf7", highlightthickness=0)
        tf.pack(fill="x", pady=(11, 0))
        tb = tk.Label(tf, text=AG_SECTIONS[1]["note"], bg="#f2fbf7", fg="#1f6b4c",
                      justify="left", font=("Microsoft YaHei", 10), padx=11, pady=8,
                      anchor="w")
        tb.pack(fill="x")
        wrapable(tb)

        # 卡片三：免责声明
        b = card(inner, "三、免责声明", "请逐条确认", "#c0392b")
        wf = tk.Frame(b, bg="#fff3f1", highlightthickness=0)
        wf.pack(fill="x")
        tk.Label(wf, text="本软件免费使用，仅供个人学习与交流，禁止商业用途与非法分发",
                 bg="#fff3f1", fg="#b03a2e", font=("Microsoft YaHei", 11, "bold"),
                 padx=12, pady=9, anchor="w").pack(fill="x")
        sep = tk.Frame(b, bg="#f0e6e4", height=1)
        sep.pack(fill="x", pady=(11, 0))
        for s in AG_SECTIONS[2]["items"]:
            r = tk.Frame(b, bg="#ffffff")
            r.pack(fill="x", pady=(9, 0))
            head_txt, _, rest = s.partition(" ")
            tk.Label(r, text=head_txt, bg="#fdecea", fg="#c0392b", padx=9,
                     font=("Microsoft YaHei", 10, "bold")).pack(side="left", padx=(0, 11))
            tx = tk.Label(r, text=rest, bg="#ffffff", fg="#3a3f47", justify="left",
                          font=("Microsoft YaHei", 10), anchor="w")
            tx.pack(side="left", fill="x", expand=True)
            wrapable(tx, 34)

        # 卡片四：使用说明
        b = card(inner, "关于本工具", "仅供个人学习与交流使用", "#b7791f")
        dr = tk.Frame(b, bg="#fffaf0")
        dr.pack(fill="x")
        dr.pack_propagate(False)
        dr.configure(height=42)
        tk.Label(dr, text="本工具解密与还原均在本机完成，不联网、不上传。",
                 bg="#fffaf0", fg="#8a5a08",
                 font=("Microsoft YaHei", 11)).pack(side="left", padx=(12, 6),
                                                    pady=12)

        # ---------- 底部操作条 ----------
        bar = tk.Frame(self._wiz, bg="#ffffff", highlightthickness=1,
                       highlightbackground="#dde3ea")
        bar.pack(fill="x", padx=18, pady=(0, 14))
        bl = tk.Frame(bar, bg="#ffffff")
        bl.pack(side="left", padx=14, pady=11)
        self.agree_skip = tk.IntVar()

        def _toggle_bg():
            bl.configure(bg="#f4f8fc" if self.agree_skip.get() else "#ffffff")
            cb.configure(bg="#f4f8fc" if self.agree_skip.get() else "#ffffff")

        cb = tk.Checkbutton(bl, text="我已阅读并同意上述协议，下次启动不再提示",
                            variable=self.agree_skip, bg="#ffffff", fg="#3a3f47",
                            font=("Microsoft YaHei", 10), anchor="w", padx=6,
                            command=_toggle_bg)
        cb.pack(fill="x")

        br = tk.Frame(bar, bg="#ffffff")
        br.pack(side="right", padx=14, pady=11)
        b1 = tk.Button(br, text="不同意，退出", command=self._on_disagree, width=12,
                       bg="#b03a3a", fg="white", relief="flat", activebackground="#8f2c2c",
                       font=("Microsoft YaHei", 10), cursor="hand2")
        b1.pack(side="right", padx=(8, 0))
        b1.bind("<Enter>", lambda e: b1.configure(bg="#c0392b"))
        b1.bind("<Leave>", lambda e: b1.configure(bg="#b03a3a"))
        b2 = tk.Button(br, text="我同意，下一步", command=self._on_agree, width=16,
                       bg="#2b6cb0", fg="white", relief="flat", activebackground="#245a94",
                       font=("Microsoft YaHei", 10, "bold"), cursor="hand2")
        b2.pack(side="right")
        b2.bind("<Enter>", lambda e: b2.configure(bg="#3a7fc4"))
        b2.bind("<Leave>", lambda e: b2.configure(bg="#2b6cb0"))

        # 滚轮
        cv.bind("<MouseWheel>", lambda e: cv.yview_scroll(
            -2 if getattr(e, "delta", 0) > 0 else 2, "units"))
        cv.bind("<Button-4>", lambda e: cv.yview_scroll(-2, "units"))
        cv.bind("<Button-5>", lambda e: cv.yview_scroll(2, "units"))
        _relayout()

    def _on_disagree(self):
        """不同意 → 一个窗口都不留，直接退出"""
        try:
            self.quit()
        except Exception:
            pass
        try:
            self.destroy()
        except Exception:
            pass
        sys.exit(0)

    def _on_agree(self):
        if self.agree_skip.get():
            self.agree_ack = True
            _cfg_save("agree_ack", "1")
        self._show_install_page()

    # ================= 第 2 屏：选择安装目录 =================
    def _show_install_page(self):
        """第 2 / 2 步：在同一窗口里选 ETS 客户端安装目录"""
        self._wiz_page = "dir"
        for w in self._wiz.winfo_children():
            w.destroy()

        head = tk.Frame(self._wiz, bg="#2b6cb0")
        head.pack(fill="x")
        tk.Label(head, text="选择 ETS（讯飞 E 听说）客户端的安装目录",
                 bg="#2b6cb0", fg="white", font=("Microsoft YaHei", 13, "bold"),
                 pady=10).pack(padx=18)
        tk.Label(head, text="第 2 / 2 步　目录选错就扫不到题，选好后点「进入主界面」",
                 bg="#2b6cb0", fg="#cfe0f5", font=("Microsoft YaHei", 9)).pack(padx=18)

        box = tk.Frame(self._wiz, bg="#f5f6f8")
        box.pack(fill="both", expand=True, padx=18, pady=12)

        tk.Label(box, text="① 安装目录（可直接手动输入，或点「浏览…」选文件夹）：",
                 bg="#f5f6f8", fg="#333", font=("Microsoft YaHei", 10),
                 anchor="w").pack(fill="x")
        row1 = tk.Frame(box, bg="#f5f6f8")
        row1.pack(fill="x", pady=(4, 6))
        self.dir_entry = tk.Entry(row1, font=("Consolas", 10))
        self.dir_entry.pack(side="left", fill="x", expand=True, ipady=5)
        self.dir_entry.insert(0, self.install_dir or "")
        tk.Button(row1, text="浏览…", command=self._dirpage_browse, padx=14,
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="left", padx=(8, 0))
        self.dir_entry.bind("<Return>", lambda e: (self._dirpage_sync(), "break"))
        self.dir_entry.bind("<FocusOut>", lambda e: self._dirpage_sync())

        tk.Label(box, text="② 本机搜到的目录（单击 / 双击即可选中，✔ 表示已找到内容包）：",
                 bg="#f5f6f8", fg="#333", font=("Microsoft YaHei", 10),
                 anchor="w").pack(fill="x", pady=(2, 4))
        lf = tk.Frame(box, bg="white")
        lf.pack(fill="both", expand=True)
        self.dir_lb = tk.Listbox(lf, font=("Consolas", 9), selectbackground="#bcd6f2",
                                 highlightbackground="#d8dee6")
        for d in detect_install_dirs():
            ok, _ = _dir_report(d)
            self.dir_lb.insert(tk.END, f"  [{'✔' if ok else '·'}] {d}")
        dsb = ttk.Scrollbar(lf, orient="vertical", command=self.dir_lb.yview)
        self.dir_lb.configure(yscrollcommand=dsb.set)
        dsb.pack(side="right", fill="y")
        hsb = ttk.Scrollbar(lf, orient="horizontal", command=self.dir_lb.xview)
        self.dir_lb.configure(xscrollcommand=hsb.set)
        hsb.pack(side="bottom", fill="x")
        self.dir_lb.pack(side="left", fill="both", expand=True)
        self.dir_lb.bind("<MouseWheel>", lambda e: self.dir_lb.yview_scroll(
            -1 if getattr(e, "delta", 0) > 0 else 1, "units"))
        self.dir_lb.bind("<Double-Button-1>", lambda e: (self._dirpage_pick(), "break"))
        self.dir_lb.bind("<<ListboxSelect>>", lambda e: self._dirpage_pick())
        if detect_install_dirs():
            self.dir_lb.selection_set(0)

        self.dir_info = tk.Label(box, text="", bg="#f5f6f8", fg="#2f7d32",
                                 font=("Microsoft YaHei", 10), anchor="w", justify="left")
        self.dir_info.pack(fill="x", pady=(8, 2))

        # 按钮行：窄屏自动折行（左/右分组各自靠边），不会挤成一团
        btns = tk.Frame(box, bg="#f5f6f8")
        btns.pack(fill="x", pady=(8, 0))
        leftg = tk.Frame(btns, bg="#f5f6f8")
        rightg = tk.Frame(btns, bg="#f5f6f8")
        leftg.pack(side="left")
        rightg.pack(side="right")
        tk.Button(leftg, text="自动选第一个可用目录", command=self._dirpage_auto,
                  font=("Microsoft YaHei", 9), cursor="hand2",
                  padx=10).pack(side="left")
        tk.Button(rightg, text="进入主界面", command=self._dirpage_enter,
                  bg="#2b6cb0", fg="white", relief="flat", padx=14,
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="right")
        tk.Button(rightg, text="退出", command=self._on_disagree, padx=12,
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="right", padx=(8, 0))
        # 自适应：一行装不下就折成两行（左边按钮一组、右边按钮一组各占一行）
        self._dir_btns = (btns, leftg, rightg, [False])
        btns.bind("<Configure>", lambda e: self._layout_dir_btns())

    def _layout_dir_btns(self):
        try:
            row, leftg, rightg, st = self._dir_btns
            if not leftg.winfo_exists() or not rightg.winfo_exists():
                return
            need = leftg.winfo_reqwidth() + rightg.winfo_reqwidth() + 26
            one_row = need <= row.winfo_width()
            if one_row == st[0]:
                return
            st[0] = one_row
            leftg.pack_forget()
            rightg.pack_forget()
            if one_row:
                leftg.pack(side="left")
                rightg.pack(side="right")
            else:
                leftg.pack(fill="x")
                rightg.pack(fill="x")
        except Exception:
            pass

        self._dirpage_sync()

    def _dirpage_cur(self):
        return (self.dir_entry.get() or "").strip()

    def _dirpage_pick(self):
        sel = self.dir_lb.curselection()
        if not sel:
            return
        line = self.dir_lb.get(sel[0])
        d = line[line.index("]") + 2:].strip() if "] " in line else line
        self.dir_entry.delete(0, tk.END)
        self.dir_entry.insert(0, d)
        self._dirpage_sync()

    def _dirpage_browse(self):
        cur = self._dirpage_cur()
        d = filedialog.askdirectory(
            initialdir=cur if os.path.isdir(cur) else None,
            title="选择 ETS 客户端安装目录")
        if not d:
            return
        if os.path.basename(d).lower() == "resources":
            d = os.path.dirname(os.path.dirname(d))       # 选到深层时自动往上找安装根
        self.dir_entry.delete(0, tk.END)
        self.dir_entry.insert(0, d)
        self._dirpage_sync()

    def _dirpage_auto(self):
        for d in detect_install_dirs():
            ok, _ = _dir_report(d)
            if ok:
                self.dir_entry.delete(0, tk.END)
                self.dir_entry.insert(0, d)
                self._dirpage_sync()
                return

    def _dirpage_sync(self):
        ok, msg = _dir_report(self._dirpage_cur())
        self.dir_info.config(text=msg, fg="#2f7d32" if ok else "#c0392b")

    def _dirpage_enter(self):
        d = self._dirpage_cur()
        if not d or not os.path.isdir(d):
            messagebox.showwarning("目录无效", "这个路径不是有效文件夹，请重新选择。")
            return
        ok, msg = _dir_report(d)
        if not ok:
            if not messagebox.askyesno("目录可能不对", msg + "\n\n仍然保存并进入主界面？"):
                return
        self.enter_main(d)

    # ================= 进入主界面（同窗口内容切换） =================
    def enter_main(self, d=None):
        # 先把目录存好（不重扫：此时主界面还没建，setlist 还不存在）
        if d:
            self.install_dir = d
            _cfg_save("install_dir", d)
        for w in self._wiz.winfo_children():
            w.destroy()
        self._wiz.destroy()
        self._wiz = None
        self._wiz_page = None
        # 主界面尺寸同样按屏幕自适应，并沿用上次调整过的窗口大小
        try:
            cfg2 = _cfg_load()
        except Exception:
            cfg2 = {}
        self.fit_geometry(1180, 760, 900, 560, cfg2.get("geo_main"))
        self._build_ui()          # 建好主界面（含 setlist）之后再启动扫描
        self._refresh_dir_label()
        self.after(200, self.refresh_scan)

    # ---- 安装目录（主界面里用内联条切换，不再弹窗） ----
    def set_install_dir(self, d, rescan=True):
        self.install_dir = d or ""
        _cfg_save("install_dir", self.install_dir)
        self._refresh_dir_label()
        if rescan:
            self.refresh_scan()

    def _toggle_dir_bar(self):
        """点击顶栏/底栏的目录信息 → 窗口内展开/收起安装目录选择条（不弹窗）"""
        if getattr(self, "dirbar", None) is not None and self.dirbar.winfo_ismapped():
            self.dirbar.pack_forget()
            return
        if getattr(self, "dirbar", None) is None:
            self._build_dir_bar()
        if getattr(self, "body", None) is not None:
            self.dirbar.pack(fill="x", before=self.body)
        else:
            self.dirbar.pack(fill="x")
        self.update_idletasks()
        self._refresh_dir_label()

    def _build_dir_bar(self):
        bar = tk.Frame(self, bg="#ffffff", highlightbackground="#d8dee6",
                       highlightthickness=1)
        self.dirbar = bar
        row = tk.Frame(bar, bg="#ffffff")
        row.pack(fill="x", padx=12, pady=(8, 4))
        tk.Label(row, text="安装目录", bg="#ffffff", fg="#555",
                 font=("Microsoft YaHei", 9)).pack(side="left")
        self.dir_entry2 = tk.Entry(row, font=("Consolas", 10))
        self.dir_entry2.pack(side="left", fill="x", expand=True, ipady=4, padx=(8, 8))
        self.dir_entry2.insert(0, self.install_dir or "")
        self.dir_entry2.bind("<Return>", lambda e: (self._dirbar_apply(), "break"))
        tk.Button(row, text="浏览…", command=self._dirbar_browse, padx=12,
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="left")
        tk.Button(row, text="保存并重扫", command=self._dirbar_apply, padx=12,
                  bg="#2b6cb0", fg="white", relief="flat",
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="left", padx=(8, 0))
        tk.Button(row, text="收起", command=self._toggle_dir_bar, padx=12,
                  font=("Microsoft YaHei", 10), cursor="hand2").pack(side="left", padx=(8, 0))
        self.dir_info2 = tk.Label(bar, text="", bg="#ffffff", fg="#2f7d32",
                                  font=("Microsoft YaHei", 9), anchor="w", justify="left")
        self.dir_info2.pack(fill="x", padx=12, pady=(0, 8))
        self._dirbar_sync()

    def _dirbar_browse(self):
        cur = (self.dir_entry2.get() or "").strip()
        d = filedialog.askdirectory(
            initialdir=cur if os.path.isdir(cur) else None,
            title="选择 ETS 客户端安装目录")
        if not d:
            return
        if os.path.basename(d).lower() == "resources":
            d = os.path.dirname(os.path.dirname(d))
        self.dir_entry2.delete(0, tk.END)
        self.dir_entry2.insert(0, d)
        self._dirbar_sync()

    def _dirbar_sync(self):
        ok, msg = _dir_report((self.dir_entry2.get() or "").strip())
        self.dir_info2.config(text=msg, fg="#2f7d32" if ok else "#c0392b")

    def _dirbar_apply(self):
        d = (self.dir_entry2.get() or "").strip()
        if not d or not os.path.isdir(d):
            messagebox.showwarning("目录无效", "这个路径不是有效文件夹，请重新选择。")
            return
        ok, msg = _dir_report(d)
        if not ok:
            if not messagebox.askyesno("目录可能不对", msg + "\n\n仍然保存并重新扫描？"):
                return
        self._toggle_dir_bar()
        self.set_install_dir(d)

    def _dir_status(self):
        """当前安装目录的体检信息（给状态栏和对话框共用）"""
        d = self.install_dir
        if not d or not os.path.isdir(d):
            return "未指定安装目录 —— 点右上角「⚙ 安装目录」选一下", "#c0392b"
        rd = resources_dir_of(d)
        nsets = nzips = 0
        if rd and os.path.isdir(rd):
            try:
                for sid in os.listdir(rd):
                    sp = os.path.join(rd, sid)
                    if not os.path.isdir(sp):
                        continue
                    nsets += 1
                    nzips += len([f for f in os.listdir(sp) if f.lower().endswith(".zip")])
            except Exception:
                pass
        if nsets == 0:
            return (f"安装目录：{d}（未找到 temp\\resources 内容包）—— 请确认目录选对了，"
                    f"或先打开一套卷子让客户端下载内容包"), "#c0392b"
        return f"安装目录：{d} · 发现内容包 {nsets} 组 / {nzips} 个 zip", "#2f7d32"

    def _refresh_dir_label(self):
        lb = getattr(self, "dir_label", None)
        if not lb:
            return
        txt, color = self._dir_status()
        self._dir_full = txt
        self.dir_label.config(text=txt, fg=color, cursor="hand2")
        if getattr(self, "_footrow", None) and self._footrow.winfo_exists():
            self._adapt_footer()

    # ---- 滚动 ----

    # ---- 样式 ----
    def _build_style(self):
        st = ttk.Style(self)
        try:
            st.theme_use("vista")
        except Exception:
            pass
        st.configure("TButton", padding=(10, 5))
        st.configure("Card.TFrame", background="#ffffff")
        st.configure("Bg.TFrame", background="#f5f6f8")

    # ---- 界面 ----
    def _build_ui(self):
        # 顶栏
        top = tk.Frame(self, bg="#2b6cb0", height=52)
        top.pack(fill="x")
        top.pack_propagate(False)
        tk.Label(top, text="ETS 试卷助手", bg="#2b6cb0", fg="white",
                 font=("Microsoft YaHei", 14, "bold")).pack(side="left", padx=16)
        self.top_sub_txt = "自动识别本地缓存套卷 · 整卷编排 · 显示答案"
        self.top_sub = tk.Label(top, text=self.top_sub_txt, bg="#2b6cb0",
                                fg="#cfe0f5", font=("Microsoft YaHei", 10))
        self.top_sub.pack(side="left", padx=4)
        tk.Button(top, text="导出 HTML", command=self.on_export, bg="#3f7cc4", fg="white",
                  relief="flat", font=("Microsoft YaHei", 10), padx=12, cursor="hand2"
                  ).pack(side="right", padx=4, pady=9)
        tk.Button(top, text="↻ 重新扫描", command=self.refresh_scan, bg="#3f7cc4", fg="white",
                  relief="flat", font=("Microsoft YaHei", 10), padx=12, cursor="hand2"
                  ).pack(side="right", padx=4, pady=9)
        # ⚙ 安装目录：窗口内内联展开选择条（不弹窗，保持单窗口）
        tk.Button(top, text="⚙ 安装目录", command=self._toggle_dir_bar,
                  bg="#2b6cb0", fg="white", relief="flat",
                  font=("Microsoft YaHei", 10), padx=12, cursor="hand2",
                  activebackground="#245a94"
                  ).pack(side="right", padx=4, pady=9)

        # ★ 左列表 / 右试卷区用可拖动分栏：宽度随手感和窗口一起变，不是写死的 306
        body = ttk.PanedWindow(self, orient="horizontal")
        body.pack(fill="both", expand=True)
        self.body = body

        # 左：套卷列表（卡片式）
        left = tk.Frame(body, bg="#f7f9fc", width=300)
        left.pack_propagate(False)
        self.setlist = SetList(left, on_select=self.render_paper)
        self.setlist.pack(fill="both", expand=True)
        body.add(left, weight=1)

        # 右：试卷区（可滚动）
        wrap = tk.Frame(body, bg="#f5f6f8")
        body.add(wrap, weight=3)
        self.canvas = tk.Canvas(wrap, bg="#f5f6f8", highlightthickness=0)
        self.vsb = ttk.Scrollbar(wrap, orient="vertical", command=self.canvas.yview)
        self.canvas.configure(yscrollcommand=self.vsb.set)
        self.vsb.pack(side="right", fill="y")
        self.canvas.pack(side="left", fill="both", expand=True)
        self.inner = tk.Frame(self.canvas, bg="#f5f6f8")
        self._win = self.canvas.create_window((0, 0), window=self.inner, anchor="nw")
        # 内容区宽度一变 → 题目文字折行 + 图片重绘跟着重算
        self.inner.bind("<Configure>", lambda e: (self._on_inner_cfg(e), self.reflow()))
        self.canvas.bind("<Configure>", self._on_canvas_cfg)
        # 滚轮
        self.canvas.bind_all("<MouseWheel>", self._on_wheel)
        self.canvas.bind_all("<Button-4>", self._on_wheel)
        self.canvas.bind_all("<Button-5>", self._on_wheel)

        # 状态栏
        self.status = tk.Label(self, text="就绪", bg="#e9edf2", fg="#555",
                               font=("Microsoft YaHei", 9), anchor="w", padx=10)
        self.status.pack(fill="x", side="bottom")

        # 底部开发者声明（独立底栏，不参与主内容布局）
        self._build_footer()

    # ---- 底部声明 ----
    # 一条独立的极简底栏（分隔线 + 一行文字），高度固定 28px，
    # 只占状态栏下方的一条空间，主体（左列表 + 右试卷区）布局完全不受影响。
    def _build_footer(self):
        foot = tk.Frame(self, bg="#eef2f7", height=32)
        foot.pack(fill="x", side="bottom")
        foot.pack_propagate(False)
        # 顶部细分隔线
        tk.Frame(foot, bg="#d5dce6", height=1).pack(fill="x")
        footrow = tk.Frame(foot, bg="#eef2f7")
        footrow.pack(fill="both", expand=True, padx=14, pady=4)
        self._footrow = footrow

        self.foot_dev = tk.Label(footrow, text="本工具", bg="#eef2f7", fg="#98a2b3",
                                 font=("Microsoft YaHei", 9))
        self.foot_dev.pack(side="left")
        tk.Label(footrow, text="解密与还原均在本机完成", bg="#eef2f7", fg="#2b6cb0",
                 font=("Microsoft YaHei", 10, "bold")).pack(side="left", padx=(5, 12))

        self.foot_free = tk.Label(footrow, text="本软件免费使用，仅供个人学习与交流",
                                  bg="#eef2f7", fg="#98a2b3",
                                  font=("Microsoft YaHei", 9))
        self.foot_free.pack(side="left", padx=(12, 0))
        self.foot_ban = tk.Label(footrow, text="禁止任何形式商业用途及非法分发",
                                 bg="#eef2f7", fg="#98a2b3",
                                 font=("Microsoft YaHei", 9))
        self.foot_ban.pack(side="left", padx=(12, 0))
        # 右侧：当前安装目录（可点击重选），同时撑开避免左边文字挤成一片
        self.dir_label = tk.Label(footrow, text="", bg="#eef2f7", fg="#8a94a6",
                                  font=("Microsoft YaHei", 9), anchor="e", cursor="hand2")
        self.dir_label.pack(side="left", fill="x", expand=True)
        self.dir_label.bind("<Button-1>", lambda e: self._toggle_dir_bar())
        self._refresh_dir_label()

    # ---- 滚动 ----
    def _on_inner_cfg(self, _e):
        self.canvas.configure(scrollregion=self.canvas.bbox("all"))

    def _on_canvas_cfg(self, e):
        self.canvas.itemconfigure(self._win, width=e.width)

    # ================= 内容区自适应重排 =================
    def _inner_w(self):
        try:
            w = self.inner.winfo_width()
        except Exception:
            w = 0
        return w or 860

    def reg_wrap(self, w, pad=28):
        """登记一个「宽度随内容区变化」的标签，reflow 时统一重算折行"""
        w._wrapw = pad
        if not any(x is w for x in self._wraps):
            self._wraps.append(w)

    def reflow(self, _e=None):
        """防抖入口：拖动窗口/分栏时只排一次重排"""
        if getattr(self, "_reflow_id", None):
            return
        self._reflow_id = self.after(110, self._reflow_run)

    def _reflow_run(self):
        self._reflow_id = None
        if not self.winfo_exists():
            return
        avail = max(240, self._inner_w())
        for lb in list(self._wraps):
            try:
                lb.configure(wraplength=max(120, avail - lb._wrapw))
            except Exception:
                pass
        for rec in list(self._imgs):
            try:
                self._draw_img(rec, avail - rec["pad"])
            except Exception:
                pass
        try:
            self.canvas.configure(scrollregion=self.canvas.bbox("all"))
        except Exception:
            pass

    def _draw_img(self, rec, avail):
        """按当前可用宽度重绘题目图片（窗口变窄不再溢出/被裁掉）"""
        if not HAS_PIL:
            return
        im = rec["pil"]
        aw = max(80, min(avail, im.width))
        disp = im if aw == im.width else im.resize(
            (aw, max(1, int(im.height * aw / im.width))), Image.LANCZOS)
        ph = ImageTk.PhotoImage(disp)
        rec["label"].configure(image=ph)
        rec["label"].image = ph          # 抓住引用，防被 GC
        self._photos.append(ph)

    def _on_wheel(self, e):
        try:                       # 指针不在主窗口里（比如在看说明弹窗）时不抢滚轮
            rx, ry = e.x_root, e.y_root
            x0, y0 = self.winfo_rootx(), self.winfo_rooty()
            if not (x0 <= rx <= x0 + self.winfo_width()
                    and y0 <= ry <= y0 + self.winfo_height()):
                return
        except Exception:
            pass
        if getattr(e, "num", None) == 4 or e.delta > 0:
            self.canvas.yview_scroll(-2, "units")
        elif getattr(e, "num", None) == 5 or e.delta < 0:
            self.canvas.yview_scroll(2, "units")

    def set_status(self, s):
        self.status.config(text=s)
        self.update_idletasks()

    # ---- 扫描（后台线程，界面不假死）----
    def refresh_scan(self):
        if getattr(self, "_scan_busy", False):
            return
        self._scan_busy = True
        self.setlist.clear()
        self._clear_paper()
        self.set_status("正在解密内容包，请稍候…")
        threading.Thread(target=self._scan_worker, daemon=True).start()

    def _scan_worker(self):
        try:
            res = resources_dir_of(self.install_dir) if self.install_dir else None
            sets, names = scan_sets(resources_dir=res,
                                    logs_dir=logs_dir_of(self.install_dir)
                                    if self.install_dir else None)
        except Exception as e:
            sets, names = {}, {}
            GLOBAL["decode_err"] = str(e)
        try:                            # 窗口已关就别再排程
            alive = self.winfo_exists()
        except Exception:
            alive = False
        if not alive:
            return
        self.after(0, self._apply_scan, sets, names)

    def _apply_scan(self, sets, names=False):
        self.sets, self.names = sets, names
        dec = GLOBAL.get("decoded") or {}
        self._scan_busy = False
        self._refresh_dir_label()
        self.setlist.set_items(list(self.sets.items()))
        if not self.sets:
            # 区分两种「没扫到」：zip 源没有 vs 解密失败
            if dec.get("ok", 0) == 0 and dec.get("err"):
                self.set_status("解密出错：" + dec["err"])
            else:
                self.set_status("当前安装目录下没有可解密的内容包 —— "
                                "请点右上角「⚙ 安装目录」重新选择安装目录，"
                                "或先打开一套卷子让客户端把内容包下下来")
            self._clear_paper()
            return
        msg = f"识别到 {len(self.sets)} 套卷 · 本次强制解密 {dec.get('ok', 0)} 个加密内容包"
        if not HAS_PIL:
            msg += "  · 未装 Pillow，题目图片不显示"
        self.set_status(msg)

    def _clear_paper(self):
        for w in self.inner.winfo_children():
            w.destroy()
        self._wraps, self._imgs = [], []
        self._photos.clear()

    # ---- 渲染试卷 ----
    def render_paper(self, sid):
        self._clear_paper()
        self.canvas.yview_moveto(0)
        data = self.sets[sid]
        head = tk.Frame(self.inner, bg="white")
        head.pack(fill="x", padx=14, pady=(14, 6))
        t = tk.Label(head, text=data["name"], bg="white", fg="#1f2329",
                     font=("Microsoft YaHei", 15, "bold"), justify="left")
        t.pack(anchor="w", padx=14, pady=(12, 2))
        self.reg_wrap(t, 28)
        if data.get("sub"):
            s2 = tk.Label(head, text=data["sub"], bg="white", fg="#6b7280",
                          font=("Microsoft YaHei", 10), justify="left")
            s2.pack(anchor="w", padx=14, pady=(0, 4))
            self.reg_wrap(s2, 28)

        # 卷面结构（来自模板索引 info.json / res.json）
        tpl = data.get("tpl")
        if tpl and (tpl.get("headings") or tpl.get("types")):
            ib = tk.Frame(head, bg="#fbfcfe")
            ib.pack(fill="x", padx=14, pady=(4, 0))
            score_txt = ("本卷满分 " + tpl["score"] + " 分") if tpl.get("score") else ""
            types_txt = "　".join(tpl.get("types", []))
            tk.Label(ib, text=score_txt, bg="#fbfcfe", fg="#b7791f",
                     font=("Microsoft YaHei", 10, "bold")).pack(side="left", padx=(10, 14), pady=5)
            if types_txt:
                tt = tk.Label(ib, text=types_txt, bg="#fbfcfe", fg="#4a5568",
                              font=("Microsoft YaHei", 10), justify="left")
                tt.pack(side="left", padx=(0, 10), pady=5)
                self.reg_wrap(tt, 20)
            for hd in tpl.get("headings", []):
                hl = tk.Label(head, text="　" + hd, bg="white", fg="#3b5c86",
                              font=("Microsoft YaHei", 10, "bold"),
                              justify="left")
                hl.pack(anchor="w", padx=(24, 14), pady=(2, 0))
                self.reg_wrap(hl, 38)

        toc = "　".join(f"{i}.{it['label']}" for i, it in enumerate(data["items"], 1))
        tcl = tk.Label(head, text="试卷目录：" + toc, bg="#eef3fb", fg="#3b5c86",
                       font=("Microsoft YaHei", 9), justify="left", padx=10, pady=6)
        tcl.pack(anchor="w", padx=14, pady=(8, 12), fill="x")
        self.reg_wrap(tcl, 28)

        for i, it in enumerate(data["items"], 1):
            self._render_card(it, i)
        # 渲染完先按当前宽度算一遍折行 / 图片大小
        self._reflow_run()

    def _card(self, idx, label):
        card = tk.Frame(self.inner, bg="white", highlightbackground="#e2e5e9",
                        highlightthickness=1)
        card.pack(fill="x", padx=14, pady=6)
        top = tk.Frame(card, bg="white")
        top.pack(fill="x", padx=14, pady=(10, 4))
        color = TYPE_COLOR.get(label, "#2b6cb0")
        tk.Label(top, text=label, bg=color, fg="white",
                 font=("Microsoft YaHei", 9, "bold"), padx=10, pady=2
                 ).pack(side="left")
        tk.Label(top, text=f"第 {idx} 题", bg="white", fg="#888",
                 font=("Microsoft YaHei", 9)).pack(side="left", padx=10)
        return card, top

    def _txt(self, parent, text, size=11, fg="#1f2329", bold=False):
        lb = tk.Label(parent, text=text, bg="white", fg=fg,
                      justify="left", font=("Microsoft YaHei", size, "bold" if bold else "normal"))
        self.reg_wrap(lb, 28)
        return lb

    def _ans_label(self, parent, prefix, text, big=False):
        lb = tk.Label(parent, text=prefix + text, bg="#e6f7ec", fg="#22874a",
                      justify="left",
                      font=("Microsoft YaHei", 10 if not big else 11, "bold"), padx=8, pady=4)
        self.reg_wrap(lb, 28)
        lb._is_answer = True
        return lb

    def _render_card(self, it, idx):
        card, top = self._card(idx, it["label"])
        body = tk.Frame(card, bg="white")
        body.pack(fill="x", padx=14, pady=(0, 10))

        # 图片（来自内存解密，不落盘）
        im = it.get("img")
        if im:
            try:
                import io
                pil = Image.open(io.BytesIO(_pack_data(im.get("pack") or {}, im["name"])))
                pil.load()
                lbl = tk.Label(body, bg="white")
                lbl.pack(anchor="w", pady=4)
                rec = {"pil": pil.copy(), "label": lbl, "pad": 28}
                self._imgs.append(rec)
                self._draw_img(rec, self._inner_w() - 28)
            except Exception:
                pass
        # 音频按钮
        au = it.get("audio")
        if au:
            tk.Button(top, text="▶ 播放音频", relief="flat", bg="#eef3fb", fg="#2b6cb0",
                      font=("Microsoft YaHei", 9), padx=10, cursor="hand2",
                      command=lambda a=au: self._play(a)).pack(side="right")

        t = it["type"]
        if t == "collector.choose":
            if it.get("stem"):
                self._txt(body, it["stem"]).pack(anchor="w", pady=(2, 4))
            for s in it["subs"]:
                row = tk.Frame(body, bg="white")
                row.pack(fill="x", pady=(6, 0))
                self._txt(row, f"{s['no']}. {s['nr']}", bold=True).pack(anchor="w")
                for o in s["options"]:
                    correct = (o["mc"] == s["answer"])
                    lb = tk.Label(
                        row, text=f"  {o['mc']}. {o['nr']}", bg="#e6f7ec" if correct else "#f7f9fb",
                        fg="#22874a" if correct else "#333",
                        font=("Microsoft YaHei", 10, "bold" if correct else "normal"),
                        justify="left", padx=10, pady=4, anchor="w")
                    lb.pack(fill="x", pady=2)
                    self.reg_wrap(lb, 20)
                al = self._ans_label(row, "答案：", s["answer"])
                al.pack(anchor="w", pady=(2, 0))
        elif t == "collector.role":
            for tn in it["turns"]:
                row = tk.Frame(body, bg="white")
                row.pack(fill="x", pady=(6, 0))
                self._txt(row, f"{tn['no']}. {tn['ask']}", bold=True).pack(anchor="w")
                self._ans_label(row, "正确应答：", tn["answer"]).pack(anchor="w", pady=(2, 0))
        elif t == "collector.read":
            self._txt(body, it["passage"], size=12).pack(anchor="w", pady=4)
            if it.get("translate"):
                self._ans_label(body, "译文：", it["translate"]).pack(anchor="w", pady=2, fill="x")
        elif t == "collector.fill":
            self._txt(body, it["passage"], size=12).pack(anchor="w", pady=4)
            if it.get("blanks"):
                txt = "；".join(f"第{k}空 → {v}" for k, v in it["blanks"])
                self._ans_label(body, "填空答案：", txt).pack(anchor="w", pady=2, fill="x")
        elif t == "collector.picture":
            self._txt(body, it["passage"], size=12).pack(anchor="w", pady=4)
            if it.get("keypoint"):
                self._txt(body, "要点：" + it["keypoint"], size=10, fg="#555").pack(anchor="w", pady=2)
            for j, m in enumerate(it.get("models", []), 1):
                self._ans_label(body, f"范例{j}：", m).pack(anchor="w", pady=2, fill="x")

    # ---- 行为 ----
    def _play(self, au):
        """播放内存里的音频：临时文件交给系统播放器，播完自动删，不留缓存"""
        try:
            ext = os.path.splitext(au.get("name", ""))[1] or ".mp3"
            data = _pack_data(au.get("pack") or {}, au["name"])
            if not data:
                raise KeyError("找不到音频文件：" + au.get("name", ""))
            fd, tmp = tempfile.mkstemp(suffix=ext, prefix="ets_aud_")
            try:
                with os.fdopen(fd, "wb") as f:
                    f.write(data)
            except Exception:
                os.close(fd)
            os.startfile(tmp)
            threading.Timer(25.0, lambda p=tmp: _silent_unlink(p)).start()
        except Exception as e:
            messagebox.showerror("播放失败", str(e))

    def on_export(self):
        sid = self.setlist.current_sid()
        if not sid or sid not in self.sets:
            messagebox.showinfo("提示", "请先在左侧选择一套卷子")
            return
        path = filedialog.asksaveasfilename(
            defaultextension=".html", initialfile=self.sets[sid]["name"] + ".html",
            filetypes=[("HTML 试卷", "*.html")])
        if not path:
            return
        try:
            export_html(self.sets, sid, path)
            self.set_status("已导出：" + path)
            if messagebox.askyesno("导出成功", "已导出到：\n" + path + "\n\n现在打开查看吗？"):
                os.startfile(path)
        except Exception as e:
            messagebox.showerror("导出失败", str(e))

# ---------------- 安装目录选择 ----------------
def _dir_report(d):
    """体检一个安装目录，返回 (是否可用, 说明文字)"""
    if not d or not os.path.isdir(d):
        return False, "目录不存在"
    rd = resources_dir_of(d)
    if rd and os.path.isdir(rd):
        nsets = nzip = 0
        try:
            for sid in os.listdir(rd):
                sp = os.path.join(rd, sid)
                if not os.path.isdir(sp):
                    continue
                nsets += 1
                nzip += len([f for f in os.listdir(sp) if f.lower().endswith(".zip")])
        except Exception:
            pass
        if nsets:
            return True, (f"✔ 找到内容包目录 temp\\resources：{nsets} 组 / {nzip} 个加密 zip"
                          f"（共 {nzip} 个待解密）")
        return True, ("✔ 是安装目录（有 temp\\resources），但里面还没有内容包 —— "
                      "请先打开一套卷子，等客户端下载完再扫描")
    lg = logs_dir_of(d)
    if lg and os.path.isdir(lg):
        return True, "△ 是安装目录（有 logs），但没找到 temp\\resources —— 请先做过一套题再扫描"
    return False, "✘ 这个目录既没有 temp\\resources 内容包也没有 logs —— 不是 ETS 安装目录，请重选"


# ---------------- 启动协议（第 1 屏，纯文本不用弹窗） ----------------
AG_SECTIONS = [
    {
        "para": "把本机「讯飞 E 听说」客户端已经下载到本地的考试内容包（加密 zip）就地解密，"
                "按整卷顺序还原成一套完整试卷：题目、选项、听力与朗读音频、题目图片、"
                "参考答案、要点与范例，全部直接显示，可一键导出 HTML 留存或打印。",
        "note": "全程只读本机已有的本地文件：不联网、不上传、不改客户端、"
                "不往硬盘写任何解密产物（解密只在内存里做，用完即弃）。",
    },
    {
        "steps": [
            "看完本协议，点「我同意，下一步」。",
            "选 ETS 客户端的安装目录（通常是 C:\\Program Files (x86)\\ETS，装在 D 盘就选 D 盘那个；"
            "可以直接输入、点「浏览…」，也可以从候选列表里双击选中，✔ 表示已找到内容包），"
            "然后点「进入主界面」。",
            "进主界面后：左侧点套卷卡片（或用 ↑ ↓ 键切换），右侧就是整卷题目与答案，"
            "答案直接显示；题目里的 ▶ 可播放音频，图片自动显示；要留存就点「导出 HTML」。",
        ],
        "note": "选错目录就会扫不到题 —— 任何时候点顶栏或底栏的「安装目录」，"
                "都能在窗口内重新选（不会弹出新窗口）。",
    },
    {
        "items": [
            "1. 本软件免费使用，仅供个人学习与交流，开发者不收取任何费用。",
            "2. 本软件仅对本机已存在的数据做读取、解密与本地展示，不破解在线接口、"
            "不破解账号、不联网上传；解密只在本机内存完成，用完即弃，"
            "不会在你的硬盘上留下任何解密产物。",
            "3. 试卷内容、音频、图片等资料的版权归原出版社 / 出题机构 / 平台所有，"
            "本工具不生产、不转载任何题目内容。",
            "4. 请勿将本软件及解密所得内容用于任何商业用途、付费教学、公开传播或二次分发，"
            "仅限个人学习使用。",
            "5. 使用者须自行承诺不将上述内容用于侵权目的；因违规使用产生的一切法律后果"
            "由使用者自行承担，与开发者无关。",
            "6. 本软件按「现状」提供，不做任何担保；因系统环境或客户端版本变化导致功能失效，"
            "属于正常现象。",
        ],
    },
]



# ---------------- 入口 ----------------
def selftest():
    print("扫描目录:", ROAMING_ETS)
    print("Pillow:", HAS_PIL)
    sets, _cat = scan_sets()
    print("识别到套卷数:", len(sets))
    for sid, d in sets.items():
        print(f"\n== {d['name']}  [set_id={sid}] {len(d['items'])} 题" +
              (f"  副标题: {d['sub']}" if d.get("sub") else "") +
              ("  卷面满分: " + d["tpl"]["score"] if d.get("tpl") and d["tpl"].get("score") else ""))
        n_ans = 0
        for i, it in enumerate(d["items"], 1):
            line = f"  {i}. [{it['label']}]"
            if it["type"] == "collector.choose":
                a = ", ".join(s["answer"] for s in it["subs"])
                line += f" 答案: {a}"; n_ans += len(it["subs"])
            elif it["type"] == "collector.role":
                line += f" 应答数: {len(it['turns'])} 首答: {it['turns'][0]['answer'][:30]}"; n_ans += len(it["turns"])
            elif it["type"] == "collector.fill":
                line += f" 空数: {len(it['blanks'])} 答案: {it['blanks']}"; n_ans += len(it["blanks"])
            elif it["type"] == "collector.picture":
                line += f" 范例: {len(it['models'])}个"; n_ans += len(it["models"])
            elif it["type"] == "collector.read":
                line += " 朗读文本 " + str(len(it["passage"])) + "字"
            print(line)
        print(f"  -> 本卷共 {n_ans} 个答案点")

# ---- 内嵌程序图标（128x128 PNG，用于窗口/任务栏图标，避免依赖外部文件）----
_ICON_PNG_B64 = (
        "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"
        "BenUxXT7lVaPe7zLwsaPfST6AClAyMyPD/hr//H/jf/k//Sf8qd+5kf5ge//DF0rJXXMia7tiVFRVQ7r1J75RFFvUTsVNLKm"
        "61qRATEGHWMcF72q653+7h5/vO/7ogMkQ5ChT1xdriTJKLTwtm0JwQMCtjTNhMXigK7rMMZR1xPOn1/hrKhrhhDxwTNUIc45"
        "ptMJldUQA/1mxRsP7vLpT7xJZTVPnj6R3+cqLp5foI3ijYd3uHv7CIPo/9kSjrfbLevVmrPjY1IWupbayYC8mjH+Cpx+53S6"
        "qz5SURkZZuCHH5fBEINOGTMYZ8eM8uKq6kP4+uxdgJDIPqCCZPo5JebHc/7eL/4KP/Wn/zz/oz/4L/Pf+r3/DfrWC68yBrbb"
        "lpQTdeOwzrxyVmAQ/VBA23al5yK9Ap0Krw8ydVWy7T13aaUMvg83etoxJbrOs1mtIWcqV9H23ciacc6Sc+TW6THOWTabNXVT"
        "EzK88+77siFcJerdlRBK+75nubyi73smruZgJs4WTx8/5fnTc6qqJqfMk8dPqCrH/bu3mdYT+jbgvcdo0SqLKfP0+Tmz6Qxt"
        "9R5Gvlv/r6ey9aLm4dDDoHgBWq3FFajM/g9XpmD/kURE54SKYVRVHbyRXkL9BnGuBKmPhM4T+yAMKpWYHcz54Ok5/6sf+6P8"
        "c//cP83/5A/+q2I/4zR939N3/SiEbUzGlLG9cfx7VPdRKAy9T+XQiqaxUgqb9tqjauTYF+WLAuP2fb/zAywP5eLikjc+dlci"
        "h3NslrIQKaei+CX3zZ3bt3jvg0dcXy9ZLOb4vuft33iX27dPy8YTzR+JGAuc04SN5+pyxZOnF4QYePjwASFErq+vOTs+5OTo"
        "EOtEUu5qK4MkqQ/MJhOeXJ7jqorpdFqGWdVLU8Ivtn5fhca9yOHfVzUyMg5EyBFd7bWhrUSg1HkJEEahrMFYe/OaGSDgWOTs"
        "Q0T3xbt56FsY0Tb+wz/xZ6gmNT/5E39oFOncbjtyVtR1vUflvyF+cmM0PieDj3JVaGPAiKJrTEmAoOGPsRqMISfBtZXPZAI+"
        "BFDFhIEhaVMCiaZEM62ITyFEkUm02pCt/ILppOLhg3u8/+gJz54/42BxwGy2IKbAwXxC00xoJhOcMWzXa9bLFUpprpbXzOYN"
        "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"
)


def _icon_bytes():
    import base64
    if not _ICON_PNG_B64:
        return None
    try:
        return base64.b64decode(_ICON_PNG_B64)
    except Exception:
        return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--selftest", action="store_true", help="仅测试扫描解析")
    args = ap.parse_args()
    if args.selftest:
        selftest()
        return
    App().mainloop()

if __name__ == "__main__":
    main()
