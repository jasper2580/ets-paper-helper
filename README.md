# ETS 试卷助手

把讯飞 E 听说（ETS）客户端**已下载到本地**的试卷内容包，解密还原成可读的整卷页面：看题、听音频、对答案、一键导出 HTML 打印。

> ⚠️ 使用前请阅读 [DISCLAIMER.md](DISCLAIMER.md)（免责声明）

## 功能

- 自动检测客户端安装目录，扫描本地内容包（ZipCrypto 加密，纯内存解密，无痕落地）
- 按题型渲染整卷：选择题 / 角色扮演 / 朗读短文 / 短文填空 / 看图说话
- 内置播放器直接听听力音频（MP3 / WAV / M4A，支持拖进度、滚轮调音量、空格暂停）
- 答案一键隐藏 / 显示（自测模式），状态会记住
- 导出含图片的整卷 HTML，浏览器打开即可打印
- 键盘全程可用：↑↓ 选卷、Alt+1~9 跳卷、Ctrl+F 搜索、F1 全部快捷键
- 主题色三套（蓝 / 靛 / 青）可切换，桌面窗口布局记忆

## 下载

请到本仓库的 **Releases** 页面下载打包好的单文件 exe（自带 .NET 运行时，Win10/11 全新系统双击即用）。

## 从源码构建

### C# 版（主力，推荐）

```bash
cd CSharp
dotnet build -c Release          # 需要 .NET 9 SDK（Windows）
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
```

技术栈：.NET 9 + Avalonia 11，无第三方业务依赖；zip / CRC32 / ZipCrypto / 音频播放（MCI）均为手写实现，见 `CSharp/Zip/`、`CSharp/Core/`。

### Python 版（旧版留档，不再维护）

见 [`Python/`](Python/) 及其中的 `二次开发文档.md`。

## 目录结构

```
├── CSharp/          C# / Avalonia 主程序源码（主力版本）
├── Python/          Python + Tkinter 旧版源码（留档）
├── docs/            使用说明、更新日志、诊断日志解密说明、UX 改进记录
├── DISCLAIMER.md    免责声明
└── LICENSE          MIT 协议
```

## 使用提示

- 首次使用需指定**客户端安装目录**（含 `resources` 或 `log` 的那一层）；也可以直接把文件夹拖进窗口。
- 客户端必须先打开并做过一套卷，本地才会有内容包；扫不到时软件会给出具体提示。
- 卷名显示为编号时：把客户端完全关掉再重新扫描即可。

## 开源说明

- 协议：[MIT](LICENSE)
- Python 旧版仅作历史留档，问题请以 C# 版为准
