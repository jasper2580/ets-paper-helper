# -*- coding: utf-8 -*-
"""
ETS 试卷助手 · 一键打包脚本
------------------------------------
每次修改 ets_paper_gui.py 后运行本脚本：
  1. 用 PyInstaller 打包成单文件 exe（无需 Python 环境，换电脑直接双击）
  2. 自动把最新的 ETS试卷助手.exe 复制到桌面

用法：
  python build_exe.py            # 打包并放桌面
  python build_exe.py --no-copy  # 只打包不复制
"""
import os, sys, shutil, subprocess, datetime

APP_DIR = os.path.dirname(os.path.abspath(__file__))
EXE_NAME = "ETSPaperHelper"          # PyInstaller 内部名（ASCII，避免编码问题）
EXE_TITLE = "ETS试卷助手.exe"         # 桌面上显示的文件名
GUI_SRC = os.path.join(APP_DIR, "ets_paper_gui.py")
ICON_SRC = os.path.join(APP_DIR, "app.ico")   # 软件图标（同时用于 exe 与窗口）


def find_python():
    """返回当前解释器（必须是带 tkinter 的那个）"""
    return sys.executable


def build():
    print("=" * 50)
    print("ETS 试卷助手 · 开始打包", datetime.datetime.now().strftime("%H:%M:%S"))
    print("=" * 50)
    exe = find_python()
    cmd = [
        exe, "-m", "PyInstaller",
        "--onefile", "--windowed",
        "--name", EXE_NAME,
        "--clean", "--noconfirm",
        "--distpath", os.path.join(APP_DIR, "dist"),
        "--workpath", os.path.join(APP_DIR, "build"),
        "--specpath", APP_DIR,
        "--hidden-import", "ets_zipdecrypt",   # 内容包解密模块（同目录）
        "--collect-submodules", "ets_zipdecrypt",
        "--icon", ICON_SRC,                    # exe 文件图标（256/128/64/48/32/16 多尺寸）
        GUI_SRC,
    ]
    if not os.path.exists(ICON_SRC):
        print("[警告] 找不到图标文件：" + ICON_SRC + "（exe 将使用默认图标）")
    print(">", " ".join(cmd), "\n")
    r = subprocess.run(cmd, cwd=APP_DIR)
    if r.returncode != 0:
        print("\n[失败] PyInstaller 打包出错，请检查上方日志。")
        sys.exit(1)

    out = os.path.join(APP_DIR, "dist", EXE_NAME + ".exe")
    if not os.path.exists(out):
        print("[失败] 未找到产物：" + out)
        sys.exit(1)
    # ★ 补写并校验 exe 图标资源（PyInstaller 合并 manifest 会把图标组尾部截断）
    try:
        r = subprocess.run([exe, os.path.join(APP_DIR, "apply_icon.py"), out, ICON_SRC],
                           cwd=APP_DIR)
        if r.returncode != 0:
            print("\n[警告] 图标资源补写未通过校验，但 exe 本身已生成；请检查上方日志。")
    except Exception as e:
        print("\n[警告] 图标补写步骤异常（不影响主程序）：" + str(e))
    size_mb = os.path.getsize(out) / 1024 / 1024
    print(f"\n[OK] 打包完成：{out}  ({size_mb:.1f} MB)")
    return out


def deploy(exe_path):
    desktop = os.path.join(os.path.expanduser("~"), "Desktop")
    if not os.path.isdir(desktop):
        desktop = os.path.join(os.environ.get("USERPROFILE", ""), "Desktop")
    target = os.path.join(desktop, EXE_TITLE)
    shutil.copy2(exe_path, target)
    print(f"[OK] 已复制到桌面：{target}")
    return target


def main():
    exe = build()
    if "--no-copy" not in sys.argv:
        deploy(exe)
    print("\n全部完成 ✓  换电脑时只需拷走桌面上的 " + EXE_TITLE + " 双击即可。")


if __name__ == "__main__":
    main()
