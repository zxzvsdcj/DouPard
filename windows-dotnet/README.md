# 斗豹划词 · DouPard — Windows 版

本目录是 [DouPard](../README.md) 的 **Windows 桌面版**完整实现：以 C# / .NET 9 + WPF 从零移植 macOS 版全部核心能力，保持完全一致的交互与设计语言。

- **划词取词**：全局鼠标钩子监听拖选与双击 → **三级取词**：UI Automation 读取选中文本 → 模拟 `Ctrl+C` → 智能模式下降级 OCR（`Windows.Media.Ocr`），与 macOS 版 `AX → Cmd+C → Vision OCR` 一一对应。
- **非抢占式悬浮工具栏**：白色毛玻璃圆角胶囊，直观 / 极简两外观，技能可**固定到工具栏**（`IsToolbar`，不受「前 4 个」限制），其余启用技能常驻「更多」菜单，`···` 可一键对当前前台应用禁用或全局暂停。
- **26 个内置技能**：与豆包官方技能目录对齐（问问豆包 / 翻译 / 解释 / 总结 / AI 搜索 / 润色 / 朗读 / 复制 / 写正式点 / 优化搜索词 / 优化提示词 / 解释代码报错 / 代码生成或补全 / 专业中文翻译 / 逐行代码解释 / 代码纠错 / 生成 OKR / 错误总结 / 扩写 / 缩写 / 语法修正 / 头脑风暴 / 提取关键词 / 写朋友圈文案 / 写作改进 / 抽取任务项），老存档启动时自动补齐缺失技能。
- **原生深色结果小窗**：SSE 逐字流式输出（兼容 `content_type` 2001/2008/2011/2018/2071 等主回答与代码生成帧）、翻译语种切换、替换选中 / 插入下方、豆包神经网络语音朗读、重生成、赞 / 踩、底部多轮连续追问、置顶常驻。
- **豆包协议桥**：隐藏 WebView2 加载 `www.doubao.com` 维持官方同源登录态与签名（`X-Bogus` / `msToken` / `bd-ticket-guard` 全部交给站点自身），原生二维码弹窗扫码登录、真实额度查询（会员额度汇总 `quota/summary`）、每日签到（幂等请求识别为「已完成」）、启动静默签到、翻译速译；承诺不设任何第三方中转服务器。
- **托盘常驻**：通知区域图标 + 右键菜单（账号状态 / 刷新额度 / 扫码登录 / 每日签到 / 暂停划词 / 设置 / 退出）。
- **命令行自测**：`DouPard.exe --selftest` 绕过划词与 UI，直接驱动协议桥逐技能流式调用并输出 Markdown 报告（`selftest/selftest-*.md`）；`--selftest:<关键词>` 可只测名称匹配的技能。

## 环境要求

| 项 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 1809（build 17763）及以上，推荐 Windows 11 |
| 运行时 | [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)（Windows 11 与 Edge 已内置，Win10 通常随 Edge 自动安装） |
| 构建（可选） | [.NET SDK 9.0](https://dotnet.microsoft.com/download/dotnet/9.0) |
| 智能 OCR（可选） | 需系统已安装中文 OCR 语言包（设置页会实时显示「智能 OCR 可用/不可用」） |

## 构建与运行

```bash
# 开发模式（Debug）
cd windows-dotnet/src/DouPard
dotnet build
dotnet run

# 发布打包
powershell -ExecutionPolicy Bypass -File windows-dotnet/build.ps1          # framework-dependent 发布
powershell -ExecutionPolicy Bypass -File windows-dotnet/build.ps1 -SelfContained -Zip   # 免装 .NET 的单文件 zip
```

首次运行会弹出设置窗口；开启「选中文本时显示工具栏」后即可在任意应用中划词。

### 协议自测（可选）

不划词、不开结果窗，直接驱动豆包协议桥逐个技能流式调用，用于验证技能模板、账号登录态与流式解析是否正常：

```powershell
./release/publish/DouPard.exe --selftest                # 全部启用技能
./release/publish/DouPard.exe --selftest:翻译           # 只测名称含「翻译」的技能
```

每次调用间隔 4 秒、失败自动重试一次以规避服务端连发节流；结束时在 `selftest/selftest-<时间戳>.md` 写入每个技能的成败、字符数、耗时与失败原因。

## 数据与日志

- 设置与技能配置：`%APPDATA%\DouPard\settings.json`
- 运行日志：`%APPDATA%\DouPard\doupard.log`（设置页「通用 → 运行日志」可查看最近 60 行）
- WebView2 会话缓存：`%LOCALAPPDATA%\DouPard\WebView2`
- 自测报告（`--selftest` 生成）：安装目录下 `selftest\selftest-<时间戳>.md`

## 与 macOS 版的差异

| 能力 | macOS | Windows |
| --- | :-: | :-: |
| 全局拖选/双击取词 | ✅（AX + Cmd+C + Vision OCR） | ✅（UIA + Ctrl+C + Windows.Media.Ocr） |
| 悬浮工具栏（直观/极简） | ✅ | ✅ |
| 深色结果小窗（SSE 流式） | ✅ | ✅ |
| 替换选中 / 插入下方 | ✅ | ✅ |
| 豆包神经网络 TTS（逐句 AAC） | ✅ | ✅（WPF `MediaPlayer` 播放 ADTS 分片；语音兜底用 WinRT `SpeechSynthesizer`） |
| 扫码登录 / 额度 / 每日签到 | ✅ | ✅ |
| 多轮追问 / 重生成 / 赞踩 | ✅ | ✅ |
| 自定义技能与拖拽排序 | ✅ | ✅（设置页拖拽行排序） |
| 26 个内置技能（对齐豆包技能目录） | ✅ | ✅ |
| 技能固定到工具栏（不受「前 4 个」限制） | ❌ | ✅ |
| 命令行协议自测 `--selftest` | ❌ | ✅ |
| 应用黑名单 | ✅ | ✅（按进程名） |
| 通知区域图标 | 菜单栏 | 托盘 ✅ |
| 毛玻璃效果 | `NSVisualEffectView` 原生 | Win11 亚克力回退纯色半透明（分层窗口限制） |
| 屏幕录制权限占用 | 按需申请 | ⚠️ OCR 需手动授予（modern 屏录 API 仍在 Windows 上受限，OCR 依赖前台窗口截图） |

## 已知限制

- **智能 OCR 依赖前台窗口复制屏幕**：受 Windows 屏幕捕获 API 限制，个别以独占模式全屏运行的应用（如部分游戏）截不到图，划词会自然回退为「选中文本」模式。
- **取词模式建议**：优先使用「选中文本」（UIA + Ctrl+C）；仅当应用不暴露选中状态（如图片、阅读器）时再切「智能 OCR / 视觉」。
- 结果小窗为纯色深色卡片（非真毛玻璃），视觉沿用 macOS 版深色主题。

## 项目结构

```text
windows-dotnet/
├── src/DouPard/                 # 主程序（WPF 代码优先 + 少量 XAML）
│   ├── App.xaml(.cs)            # 单实例启动、全局异常兜底
│   ├── DouPard.csproj           # net9.0-windows10.0.19041.0，仅依赖 WebView2 NuGet 包
│   ├── Assets/
│   │   ├── app.ico              # 由 docs/assets/icon.png 生成的多尺寸图标
│   │   └── bridge.js            # 豆包协议桥注入脚本（macOS bridgeHelperScript 的直译）
│   ├── Interop/                 # P/Invoke（user32/dwmapi/gdi32）、全局鼠标键盘钩子、输入模拟、亚克力与布局
│   ├── Models/                  # 技能、设置、账号与二维码状态模型
│   ├── Services/                # 豆包协议桥（WebView2）、设置存储、日志、剪贴板、UIA 取词、OCR、TTS、取词引擎
│   └── Views/                   # 悬浮工具栏、结果小窗、设置中心、扫码登录、技能编辑器（全部原生 WPF）
├── tools/UiDriver/              # 开发期 UI 自动化冒烟驱动（dump/click/rect，不上生产）
└── build.ps1                    # 一键发布与打包
```

## 免责声明

与上游项目一致：仅供个人学习 Windows 桌面开发与跨进程交互技术研究，与字节跳动 / 豆包官方无任何隶属关系；账号会话仅保存在本机，不经过任何第三方中转服务器。基于 [MIT License](../LICENSE) 开源。