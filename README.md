<div align="center">

# ETS 试卷助手

**把讯飞 E 听说客户端已下载到本地的试卷内容包，解密还原成可读的整卷页面**

看题 · 听音频 · 对答案 · 一键导出 HTML 打印

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-lightgrey)](#)
[![.NET](https://img.shields.io/badge/.NET-9.0-purple)](https://dotnet.microsoft.com/)
[![Release](https://img.shields.io/github/v/release/jasper2580/ets-paper-helper)](https://github.com/jasper2580/ets-paper-helper/releases)

</div>

---

> ⚠️ **使用前必读**：本工具只读取客户端**已经下载到你电脑上**的本地缓存，不访问任何服务器、不破解账号、不绕过付费。仅限个人学习研究、备份自己已下载过的内容使用。完整条款见 [DISCLAIMER.md](DISCLAIMER.md)。

## ✨ 功能

- 🔍 **自动扫描**：自动检测客户端安装目录，扫描本地内容包（ZipCrypto 加密，纯内存解密，无痕落地）；也支持直接把文件夹拖进窗口
- 📄 **整卷渲染**：按题型还原完整试卷——选择题 / 角色扮演 / 朗读短文 / 短文填空 / 看图说话
- 🔊 **内置播放器**：直接听听力音频（MP3 / WAV / M4A），支持拖进度条、滚轮调音量、空格键暂停
- 🙈 **自测模式**：答案一键隐藏 / 显示，状态自动记忆
- 🖨️ **导出打印**：导出含图片的整卷 HTML，浏览器打开即可打印
- ⌨️ **键盘友好**：↑↓ 选卷、Alt+1~9 跳卷、Ctrl+F 搜索、F1 全部快捷键
- 🎨 **三套主题色**（蓝 / 靛 / 青）可切换，窗口布局记忆
- 🧪 **零依赖**：无第三方业务库，zip / CRC32 / ZipCrypto 解密 / 音频播放（MCI）均为手写实现

## 📥 下载

到 [**Releases**](https://github.com/jasper2580/ets-paper-helper/releases) 页面下载单文件 exe（推荐压缩完整版，自带 .NET 运行时，全新系统双击即用）：

| 文件 | 对应 | 说明 |
|---|---|---|
| `ETSPaperHelper-compressed-full-44MB.exe` | 压缩完整版 | **推荐**：内置 .NET 9 运行时 + 程序集压缩 |
| `ETSPaperHelper-trimmed-lite-20MB.exe` | 裁剪精简版 | 体积最小（IL 裁剪构建，实验版） |
| `ETSPaperHelper-framework-dependent-23MB.exe` | 依赖运行时版 | 需先安装 [.NET 9 桌面运行时](https://dotnet.microsoft.com/download/dotnet/9.0) |

配置保存在 `%APPDATA%\ETSPaperViewer\config.ini`，删除即恢复初始状态。

## 🚀 快速开始

1. 启动 exe，阅读并同意使用声明
2. 指定**客户端安装目录**——选到含 `resources` 或 `log` 的那一层（也可以直接把文件夹拖进窗口）
3. 前提：客户端至少打开并做过一套卷，本地才会有内容包
4. 选一套卷 → 看题 / 听音频 / 对答案 → 需要打印就导出 HTML

> 小技巧：卷名显示为编号时，把客户端**完全关掉**再重新扫描即可。

## ⌨️ 快捷键

| 按键 | 功能 |
|---|---|
| `↑` / `↓` | 切换上/下一套卷 |
| `Alt + 1~9` | 跳转到第 N 套卷 |
| `Ctrl + F` | 搜索卷名 |
| `Ctrl + D` | 显示 / 隐藏答案 |
| `Ctrl + B` | 更换安装目录 |
| `Ctrl + E` | 导出当前试卷 |
| `空格` | 播放 / 暂停音频 |
| `Esc` | 停止播放 |
| `F1` | 使用说明 / 全部快捷键 |

## 🛠️ 从源码构建

### C# 版（主力）

```bash
cd CSharp
dotnet build -c Release          # 需要 .NET 9 SDK（Windows）
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
```

### Python 版（旧版留档）

```bash
cd Python/源码
python ets_paper_gui.py          # 需要 Python 3.13+（自带 tkinter）
python build_exe.py              # 打包 exe（需要 PyInstaller + Pillow）
```

Python 版为早期实现，**不再维护**，功能以 C# 版为准；打包 / 混淆 / 换图标的细节见 [二次开发文档](Python/二次开发文档.md)。

## 📁 目录结构

```
├── CSharp/                        C# / Avalonia 主程序源码（主力版本）
│   ├── Core/                      扫描器、音频播放、诊断日志
│   ├── Zip/                       手写 ZipCrypto 解密与 zip 解析
│   ├── Views/                     全部界面（Avalonia AXAML）
│   └── EtsPaperHelper.csproj
├── Python/                        Python + Tkinter 旧版（留档不再维护）
│   ├── 源码/                       旧版源码与打包脚本
│   └── 二次开发文档.md
├── docs/                          对外文档
│   ├── 使用说明.txt                面向使用者的完整说明
│   ├── 本次更新说明.txt             版本更新日志
│   ├── 诊断日志解密说明.md          诊断日志格式与解密方法
│   ├── decrypt-diag.py             日志解密脚本（纯标准库，零依赖）
│   └── UX改进文档.md                交互设计决策记录
├── DISCLAIMER.md                  免责声明
└── LICENSE                        MIT 协议
```

## 🧰 技术要点

- **解密原理**：内容包为 ZipCrypto 加密 zip，尾部带 336 字节 PwdInfo 信息块；
  解压密码由 `MD5(pwd).upper() + MD5(MD5(pwd).upper()).upper()` 派生，未对任何加密体系做攻击或逆向
- **双指纹分层缓存**：内容未变时密码缓存 1ms 级复用，日志变化只重算卷名
- **诊断日志**：AES-256-GCM 加密落盘（密钥派生参数见 [诊断日志解密说明](docs/诊断日志解密说明.md)），不存明文
- **音频播放**：Windows MCI 直调，不引第三方解码库

## ❓ 常见问题

<details>
<summary><b>扫描不到任何试卷？</b></summary>

确认三点：① 选的目录是客户端安装层（含 `resources` 或 `log`），不是 resources 子目录；② 客户端做过至少一套卷；③ 软件给出具体提示时会说明缺什么。
</details>

<details>
<summary><b>卷名显示为编号而不是题目名？</b></summary>

卷名来自客户端的索引日志，客户端运行中会锁定文件。把客户端完全退出后重新扫描即可。
</details>

<details>
<summary><b>M4A 音频进度条不能拖？</b></summary>

旧版本有此问题，v1.0 已修复（优先读 MCI 真实时长）。若仍遇到，换用 Releases 里的最新版。
</details>

<details>
<summary><b>杀毒软件报毒？</b></summary>

未打包签名的单文件 exe 可能被误报。可自行从源码构建（构建命令见上），或加入信任列表。
</details>

## ⚠️ 免责声明

本项目仅供个人学习研究与备份自己已下载过的内容使用：

- 试卷内容版权归讯飞及相关教育机构所有，**请勿传播导出的试卷**
- 不得用于商业用途或批量获取内容
- 本项目与讯飞官方无关，未获任何认可或授权

完整条款见 [DISCLAIMER.md](DISCLAIMER.md)。如涉及侵权，请联系仓库所有者删除。

## 📄 许可证

[MIT](LICENSE) © 2026
