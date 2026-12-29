# -*- coding: utf-8 -*-
"""生成混淆版源码到 build_obf/，供 PyInstaller 打包混淆版 exe。"""
import io, os, ast
import python_minifier

APP = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(APP, "build_obf")
os.makedirs(OUT, exist_ok=True)

FILES = ["ets_paper_gui.py", "ets_zipdecrypt.py"]

for name in FILES:
    src_path = os.path.join(APP, name)
    src = io.open(src_path, encoding="utf-8").read()
    # 先做一轮语法自检
    ast.parse(src)
    obf = python_minifier.minify(
        src,
        rename_locals=True,      # 局部变量名改成无意义短名
        rename_globals=False,    # 全局名保留（tkinter/反射依赖安全）
        remove_annotations=True,
        remove_pass=True,
        combine_imports=True,
        remove_object_base=True,
        convert_posargs_to_args=True,
        preserve_shebang=False,
    )
    ast.parse(obf)  # 混淆后再自检
    dst = os.path.join(OUT, name)
    io.open(dst, "w", encoding="utf-8", newline="\n").write(obf)
    print("%-22s %8d -> %8d bytes" % (name, len(src), len(obf)))

print("done ->", OUT)
