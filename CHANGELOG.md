# Changelog

All notable changes to **DouPard (斗豹划词)** will be documented in this file.

## [4.2.1] - 2026-12-03

### Fixed
- **Windows 版截图工具冲突防护**（移植上游 v4.2.4）：前台根窗口类名命中截图/遮罩工具关键词（snip / screenshot / screenclip / pixpin / capture / mask / overlay / qqscreenshot / fscapture / xnip / snap）时抑制划词触发；拖选模式下光标非文本（截图十字/箭头）同样抑制，避免截图浮层上弹出工具栏。

## [4.2.0] - 2026-12-03

### Added
- **Windows 桌面版（全新）**：以 C# / .NET 9 + WPF 从零实现，与 macOS 版功能对齐。详见 [windows-dotnet/README.md](windows-dotnet/README.md)。
  - 全局拖选/双击取词三级引擎（UI Automation → 模拟 Ctrl+C → `Windows.Media.Ocr` 智能 OCR）。
  - 白色毛玻璃悬浮工具栏（直观/极简两外观，前 4 技能 + 「更多」菜单，应用黑名单）。
  - 原生深色结果小窗：SSE 逐字流式、翻译语种切换、替换选中/插入下方、豆包神经网络 TTS（逐句 AAC）、重生成、赞/踩、多轮追问。
  - 豆包协议桥：隐藏 WebView2 维持官方同源登录态与签名，二维码原生扫码登录、额度查询、每日签到、启动静默签到、翻译速译。
  - 托盘常驻菜单、单实例、崩溃日志兜底、设置中心（AI 划词/技能管理/豆包账号/通用）、自定义技能与拖拽排序。
- Windows 打包脚本 `windows-dotnet/build.ps1`（framework-dependent / self-contained 单文件 + zip）。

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
