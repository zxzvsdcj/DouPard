# Changelog

All notable changes to **DouPard (斗豹划词)** will be documented in this file.

## [4.2.5] - 2026-12-06

### Added
- 技能库扩充：内置技能从 8 个扩展到 26 个，新增「写正式点」「优化搜索词」「优化提示词」「解释代码报错」「代码生成或补全」「专业中文翻译」「逐行代码解释」「代码纠错」「生成 OKR」「错误总结」「扩写」「缩写」「语法修正」「头脑风暴」「提取关键词」「写朋友圈文案」「写作改进」「抽取任务项」共 18 个豆包同款技能（macOS + Windows .NET 双端）。
- 老用户存档自动迁移：macOS `mergeBuiltInSkills` / Windows `Normalize` 会在启动时把缺失的内置技能按默认顺序插入，无需重置数据。
- 技能固定到工具栏（Windows .NET）：技能管理页每项新增固定/移出按钮（`IsToolbar`），常驻技能不受「前 4 个」限制；旧存档启动时自动把当前前 4 个启用技能固定为常驻。
- 命令行自测模式 `--selftest`（Windows .NET）：绕过划词/UI 直接驱动豆包协议桥逐技能流式调用，4 秒间隔 + 失败自动重试规避服务端连发节流，结果自动写 Markdown 报告（`selftest/selftest-*.md`）；支持 `--selftest:<关键词>` 只测名称匹配的技能。

### Fixed
- **额度显示恒为 0（Windows .NET）**：额度改读豆包会员额度汇总接口 `alice/commerce/sale/subscription/quota/summary/`（`quota_grant` 体系，签到赠送的额度计入这里），显示真实剩余额度（如「额度 3,150」）；积分接口 `credit/get_credit_num_optional_tasks` 仅保留用于签到状态判断与兜底——此前误把「积分」体系当额度，`credit_info.total_credit_num` 恒为 0。
- **重复签到误报奖励（Windows .NET）**：签到响应 `idempotent=true`（奖励已发过）时按「今日已完成签到」处理，不再每次启动都提示「签到成功，获得 +200 额度」。
- **流式回答解析（Windows .NET）**：主回答增量帧新增 `content_type=2018` 与 `content_type=2071`（代码生成/富文本）解析支持——此前这两类帧被白名单跳过，导致「写正式点」「代码生成或补全」等技能在真实使用中显示空白。
- **工具栏「更多」按钮消失（Windows .NET）**：更多按钮改为常驻——只要存在未显示在工具栏的启用技能就显示入口；此前仅在宽度超限折叠技能时才出现，技能全部放得下时「更多」菜单中的技能（AI 搜索、朗读等）失去入口。
- **结果窗口操作按钮失效（Windows .NET）**：按钮按下即标记 `MouseLeftButtonDown` 已处理，避免事件冒泡进标题栏 `DragMove()` 拖拽模态循环吞掉 `MouseLeftButtonUp`，复制/朗读等按钮点击恢复正常。
- 工具栏技能区最宽 540px、单个按钮文字最长 60px（超出省略号，ToolTip 保留全名），技能增多时自动折叠进「更多」菜单，保持工具栏紧凑。

## [4.2.4] - 2026-12-03

### Fixed
- **Deep screenshot & annotation compatibility fix (macOS & Windows)**:
  - **macOS**: Added `AXUIElementCopyElementAtPosition` click-target PID check (catches non-activating floating screenshot panels like **MSnip** `top.xy.msnip` and WeChat screenshot overlays even when `frontmostApplication` hasn't changed), active high-layer (`layer >= 18`) overlay detection via `CGWindowListCopyWindowInfo`, non-text system cursor suppression (`crosshair` / resize / hand), and lossless multi-type `NSPasteboardItem` backup/restore so screenshot images on the clipboard are never touched.
  - **Windows**: Upgraded overlay detection to multi-monitor + high-DPI `MonitorFromWindow` / `GetMonitorInfoW`, added window class name filtering (`snip`/`screenshot`/`overlay`/`mask`), and added `GetCursorInfo` suppression for crosshair, move (`IDC_SIZEALL`), resize (`IDC_SIZE*`), and hand cursors so resizing or annotating a screenshot selection is never interrupted by `Ctrl+C`.

> **社区 .NET 版注记**（`windows-dotnet/`）：同一防护已同步移植进 .NET 版——前台根窗口类名命中截图/遮罩关键词（snip / screenshot / screenclip / pixpin / capture / mask / overlay / qqscreenshot / fscapture / xnip / snap）时抑制划词触发；拖选模式下光标非文本（截图十字/箭头）同样抑制，避免截图浮层上弹出工具栏。

## [4.2.3] - 2026-12-03

### Fixed
- **Fixed screenshot tool conflict (Windows & macOS)**:
  - Removed destructive sentinel clipboard writes and `Clipboard.Clear()` on Windows; switched to lossless `GetClipboardSequenceNumber()` detection plus full multi-format `transfer.Data.Snapshot()` backup/restore so screenshot images on the clipboard are never wiped.
  - Added automatic detection and exclusion for screenshot tools (`ScreenClippingHost`, `SnippingTool`, `Snipaste`, `PixPin`, `ShareX`, `Flameshot`, `Xnip`, etc.), borderless fullscreen topmost overlays, modifier-held drags, and drags where another app already wrote to the clipboard during release.
- **Fast single-shot daily check-in**: Prioritized `aid=497858` + `{}` (verified live: `code=0, checked_in=true, continuous_days=N`) ahead of desktop fallback params so daily check-in completes on the first request without `710010702` noise.

## [4.2.2] - 2026-12-03

### Fixed
- Fixed "系统错误" during daily check-in (`每日签到`) on both macOS and Windows:
  - Switched check-in/campaign API calls from Web `aid=497858` to Doubao Desktop `aid=582478` (`pc_version=2.38.20`).
  - Added `/alice/user/launch` + `/alice/ug/campaign/landing/get` discovery to retrieve the user's real `campaign_group_code` and check `chosen_type == 2` (`CompleteCheckinPage`), sending official `DailyCheckIn({ scene: campaignGroupCode || undefined })` payloads and checking `data.checked_in` + `continuous_days`.

## [4.2.1] - 2026-12-03

### Changed
- Rebuilt the **Windows 10/11 (x64)** edition from scratch using **Go + MyGo (v0.11.1)** native Direct3D 11 GPU UI + hidden WebView2 bridge:
  - Reduced Windows distribution package from ~70 MB (C# self-contained .NET 8) down to **~6.6 MB** (single zero-cgo executable, verified live on Windows 11).
  - Seamless hidden titlebar (`TitleBarHidden`), borderless generous-whitespace settings window, drag-and-drop skill reordering, native system tray icon, streaming Markdown result popover (`ui/markdown`), and full Doubao protocol parity (QR login, daily auto check-in, quick translate, SSE chat, neural WebSocket TTS).
  - Eliminated the WPF startup initialization crash that prevented the window and tray from appearing in `v4.2.0`.
- Added real Windows 11 screenshot to README and updated CI to cross-compile Windows with `go tool mygo build`.

## [4.2.0] - 2026-12-03

### Added
- Added native **Windows 10/11 (x64)** desktop edition (`windows/`, C# .NET 8 + WPF + WebView2) with full feature parity:
  - Global `WH_MOUSE_LL` selection monitor (no OS permission prompts required) and UI Automation + clipboard-safe `Ctrl+C` extractor.
  - Non-activating floating toolbar (`WS_EX_NOACTIVATE`) with **直观 / 极简** appearance, top-4 skills + overflow menu, and per-app disable list.
  - Dark native result popover with SSE streaming, pin toggle, replace/insert-below into target window, neural WebSocket TTS (`温柔桃子`), copy, regenerate, and multi-turn follow-up.
  - Borderless Settings UI with drag-and-drop skill reordering, custom `{selection}` skill editor, native QR login, daily auto check-in, system tray icon, and Windows startup toggle.
- Upgraded GitHub Actions workflow to build and publish both `DouPard-macos-arm64.zip` and `DouPard-windows-x64.zip` (with `.sha256` checksums) on every tag release.

> **社区 .NET 版**（`windows-dotnet/`）：v4.2.0 的 Windows C# 线由社区继续维护，升级至 **C# / .NET 9 + WPF**（UI Automation → 模拟 Ctrl+C → `Windows.Media.Ocr` 三级取词引擎、`System.Speech` 本地语音兜底、截图工具冲突防护）。上游自 v4.2.1 起官方 Windows 版转向 Go + MyGo 原生 GPU，两版互不冲突、可并行安装。功能特性与构建方式详见 [windows-dotnet/README.md](windows-dotnet/README.md)。

## [4.1.0] - 2026-12-02

### Added
- Rebranded application to **斗豹划词 (DouPard)** (`local.doupard.select`).
- Integrated Doubao neural WebSocket TTS (`wss://ws-samantha.doubao.com/samantha/audio/tts`, default voice `zh_female_taozi_conversation_v4_wvae_bigtts`) with sentence-by-sentence AAC playback and high-quality local voice fallback.
- Added drag-and-drop reordering (`DragGripDots` + `SkillReorderDropDelegate`) in **技能管理** with seamless cross-section dragging between the primary 4 toolbar slots and the overflow menu.

### Fixed
- Fixed QR login post-confirmation race condition by navigating the hidden session context natively through `redirect_url` with awaited bridge mounting and multi-attempt profile polling.
- Fixed duplicate "额度" unit label in the account credit summary.

## [4.0.0] - 2026-12-02

### Added
- Redesigned multi-resolution macOS `AppIcon.icns` (`1024×1024`).
- Redesigned Settings UI following a borderless, generous-whitespace macOS aesthetic with a live interactive toolbar preview stage.
- Feature parity with official Doubao AI text selection: **直观 / 极简** toolbar styles, top-4 toolbar + overflow menu skill architecture, custom `{selection}` prompt skills, per-app blacklist, and inline **替换选中 / 插入下方** actions in the native result popover.

## [3.1.0] - 2026-12-02

### Changed
- Minimized permission footprint: removed redundant Input Monitoring permission and made Screen Recording strictly opt-in for image OCR.

## [3.0.0] - 2026-12-02

### Added
- Replaced web-wrapper popup with native dark frosted-glass `NativeResultPanel` (`NSPanel` + SwiftUI) streaming SSE completions with multi-turn follow-up.
- Added native QR login sheet, account profile sync, credit inquiry, and daily check-in (`每日签到`) via headless same-origin protocol bridge.
- Fixed permission status auto-refresh via `DistributedNotificationCenter` (`com.apple.accessibility.api`), App Nap inhibition, and live `SCShareableContent` probing.
