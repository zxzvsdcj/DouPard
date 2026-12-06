using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using DouPard.Interop;
using DouPard.Models;
using DouPard.Views;
using WinForms = System.Windows.Forms;

namespace DouPard.Services;

/// <summary>应用中枢：串联全局监听、取词、悬浮工具栏、结果小窗、托盘与豆包账号。</summary>
public sealed class AppController : INotifyPropertyChanged, IDisposable
{
    private readonly SettingsStore _store = new();
    private readonly Dispatcher _dispatcher;
    private readonly SelectionCapture _capture = new();
    private GlobalHooks? _hooks;
    private WinForms.NotifyIcon? _tray;
    private FloatingToolbarWindow? _toolbar;
    private ResultWindow? _result;
    private SettingsWindow? _settingsWindow;

    private Point _dragStart;
    private Point _downPoint;
    private bool _isDoubleClick;
    private string _pendingSelection = "";
    private TargetApp? _pendingTarget;
    private DateTime _lastCaptureUtc = DateTime.MinValue;
    private bool _accountBusy;
    private bool _shuttingDown;
    private string _autoCheckInDay = "";

    public AppController()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        Settings = _store.Load();
        Skills = new System.Collections.ObjectModel.ObservableCollection<SelectionSkill>(Settings.Skills);
        DisabledApps = new System.Collections.ObjectModel.ObservableCollection<DisabledAppEntry>(Settings.DisabledApps);
        Bridge = new DoubaoBridge();
        Speech = new SpeechService(Bridge);
        LogCenter.Shared.Changed += () => { };
    }

    public AppSettings Settings { get; }
    public System.Collections.ObjectModel.ObservableCollection<SelectionSkill> Skills { get; }
    public System.Collections.ObjectModel.ObservableCollection<DisabledAppEntry> DisabledApps { get; }
    public DoubaoBridge Bridge { get; }
    public SpeechService Speech { get; }
    public TargetApp? LastTargetApp { get; private set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? SettingsChanged;
    public event Action? AccountChanged;
    public event Action? SkillsChanged;
    public event Action? CheckInChanged;

    // ── 绑定属性 ────────────────────────────────────────────────

    private bool _isEnabled;
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!Set(ref _isEnabled, value)) return;
            Settings.Enabled = value;
            SaveSettings();
            RebuildTrayMenu();
            if (!value) _toolbar?.HideToolbar();
        }
    }

    private ToolbarAppearance _appearance;
    public ToolbarAppearance ToolbarAppearance
    {
        get => _appearance;
        set
        {
            if (!Set(ref _appearance, value)) return;
            Settings.ToolbarAppearance = value;
            SaveSettings();
        }
    }

    private bool _autoCopy;
    public bool AutoCopy
    {
        get => _autoCopy;
        set
        {
            if (!Set(ref _autoCopy, value)) return;
            Settings.AutoCopy = value;
            SaveSettings();
        }
    }

    private bool _autoCheckIn;
    public bool AutoCheckIn
    {
        get => _autoCheckIn;
        set
        {
            if (!Set(ref _autoCheckIn, value)) return;
            Settings.AutoCheckInOnLaunch = value;
            SaveSettings();
        }
    }

    private ExtractionMode _extractionMode;
    public ExtractionMode ExtractionMode
    {
        get => _extractionMode;
        set
        {
            if (!Set(ref _extractionMode, value)) return;
            Settings.ExtractionMode = value;
            SaveSettings();
        }
    }

    private bool _showTrayIcon;
    public bool ShowTrayIcon
    {
        get => _showTrayIcon;
        set
        {
            if (!Set(ref _showTrayIcon, value)) return;
            Settings.ShowTrayIcon = value;
            SaveSettings();
            if (_tray is not null) _tray.Visible = value;
        }
    }

    private double _autoHideSeconds;
    public double AutoHideSeconds
    {
        get => _autoHideSeconds;
        set
        {
            var clamped = Math.Clamp(Math.Round(value), 3, 30);
            if (!Set(ref _autoHideSeconds, clamped)) return;
            Settings.ToolbarAutoHideSeconds = clamped;
            SaveSettings();
        }
    }

    private DoubaoUserProfile _profile = DoubaoUserProfile.Empty;
    public DoubaoUserProfile UserProfile
    {
        get => _profile;
        private set
        {
            if (!Set(ref _profile, value)) return;
            OnPropertyChanged(nameof(AccountTitle));
            OnPropertyChanged(nameof(AccountSubtitle));
            OnPropertyChanged(nameof(IsLoggedIn));
            AccountChanged?.Invoke();
            RebuildTrayMenu();
        }
    }

    private string _creditText = "";
    public string CreditText
    {
        get => _creditText;
        private set
        {
            if (!Set(ref _creditText, value)) return;
            OnPropertyChanged(nameof(AccountSubtitle));
            AccountChanged?.Invoke();
        }
    }

    private bool _checkedInToday;
    public bool CheckedInToday
    {
        get => _checkedInToday;
        private set
        {
            if (!Set(ref _checkedInToday, value)) return;
            OnPropertyChanged(nameof(CheckInButtonText));
            CheckInChanged?.Invoke();
        }
    }

    private string _checkInStatusText = "尚未签到";
    public string CheckInStatusText
    {
        get => _checkInStatusText;
        private set => Set(ref _checkInStatusText, value);
    }

    private bool _isCheckingIn;
    public bool IsCheckingIn
    {
        get => _isCheckingIn;
        private set
        {
            if (!Set(ref _isCheckingIn, value)) return;
            OnPropertyChanged(nameof(CheckInButtonText));
            OnPropertyChanged(nameof(CheckInButtonEnabled));
        }
    }

    private QrLoginState _qrState = QrLoginState.Idle;
    public QrLoginState QrState
    {
        get => _qrState;
        private set => Set(ref _qrState, value);
    }

    private string _statusText = "正在启动…";
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    private string _lastSelectedPreview = "";
    public string LastSelectedPreview
    {
        get => _lastSelectedPreview;
        private set => Set(ref _lastSelectedPreview, value);
    }

    public bool IsLoggedIn => UserProfile.IsLoggedIn;
    public string AccountTitle => UserProfile.IsLoggedIn ? UserProfile.Nickname : "未登录豆包";
    public string AccountSubtitle =>
        UserProfile.IsLoggedIn
            ? (string.IsNullOrEmpty(CreditText) ? "豆包账号已连接" : $"额度 {CreditText}")
            : "扫码登录后可对话、翻译与朗读";
    public string CheckInButtonText => IsCheckingIn ? "签到中…" : (CheckedInToday ? "已签到" : "立即签到");
    public bool CheckInButtonEnabled => !IsCheckingIn;

    public IReadOnlyList<SelectionSkill> PrimarySkills
    {
        get
        {
            var enabled = Skills.Where(s => s.IsEnabled).ToList();
            var pinned = enabled.Where(s => s.IsToolbar).ToList();
            if (pinned.Count >= 4) return pinned;
            return enabled.Take(4).ToList();
        }
    }

    public IReadOnlyList<SelectionSkill> OverflowSkills
    {
        get
        {
            var primary = PrimarySkills;
            if (primary.Count == 0) return new List<SelectionSkill>();
            return Skills.Where(s => s.IsEnabled && !primary.Contains(s)).ToList();
        }
    }

    // ── 启动 / 退出 ─────────────────────────────────────────────

    public void Start()
    {
        _isEnabled = Settings.Enabled;
        _appearance = Settings.ToolbarAppearance;
        _autoCopy = Settings.AutoCopy;
        _autoCheckIn = Settings.AutoCheckInOnLaunch;
        _extractionMode = Settings.ExtractionMode;
        _showTrayIcon = Settings.ShowTrayIcon;
        _autoHideSeconds = Settings.ToolbarAutoHideSeconds;

        _toolbar = new FloatingToolbarWindow(this);
        _result = new ResultWindow(this);

        CreateTray();

        Bridge.ReadyChanged += ready =>
        {
            _dispatcher.Invoke(() => StatusText = ready ? "豆包协议桥已就绪" : "豆包页面未就绪");
            if (ready) _ = RefreshAccountAsync(silent: true);
        };
        Bridge.Start();

        StartHooks();
        StatusText = "划词助手已启动";

        _ = RefreshAccountAsync(silent: true);
    }

    private void StartHooks()
    {
        _hooks = new GlobalHooks();
        _hooks.IsOwnSurface = IsOwnSurfaceAt;
        _hooks.WatchEscape = true;
        _hooks.LeftButtonDown += OnHookLeftDown;
        _hooks.LeftButtonUp += OnHookLeftUp;
        _hooks.EscapePressed += OnEscapePressed;
        _hooks.Start();
    }

    public void ShowSettingsWindow()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Show();
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void Shutdown()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;

        try { _tray?.Dispose(); } catch { }
        _hooks?.Dispose();
        _toolbar?.Close();
        _result?.Close();
        Speech.Dispose();
        Bridge.Dispose();
        Application.Current.Shutdown();
    }

    public void Dispose() => Shutdown();

    // ── 托盘 ────────────────────────────────────────────────────

    private void CreateTray()
    {
        if (!ShowTrayIcon) return;

        _tray = new WinForms.NotifyIcon
        {
            Icon = AppIcons.TrayIcon ?? System.Drawing.SystemIcons.Application,
            Visible = true,
            Text = "斗豹划词 DouPard"
        };
        _tray.DoubleClick += (_, _) => _dispatcher.Invoke(ShowSettingsWindow);
        RebuildTrayMenu();
    }

    private void RebuildTrayMenu()
    {
        if (_tray is null) return;

        var menu = new WinForms.ContextMenuStrip { ShowImageMargin = false };

        var account = new WinForms.ToolStripMenuItem(
            IsLoggedIn ? $"豆包：{UserProfile.Nickname}" : "豆包：未登录")
        {
            Enabled = false
        };
        menu.Items.Add(account);

        menu.Items.Add(new WinForms.ToolStripMenuItem(
            IsLoggedIn ? "刷新额度" : "扫码登录豆包",
            null,
            (_, _) =>
            {
                _dispatcher.Invoke(() =>
                {
                    if (IsLoggedIn) _ = RefreshAccountAsync();
                    else ShowSettingsWindow();
                });
            }));

        menu.Items.Add(new WinForms.ToolStripMenuItem(
            CheckedInToday ? "今日已签到" : "每日签到",
            null,
            (_, _) => _dispatcher.Invoke(() => _ = PerformCheckInAsync()))
        {
            Enabled = IsLoggedIn && !CheckedInToday
        });

        menu.Items.Add(new WinForms.ToolStripSeparator());

        var pause = new WinForms.ToolStripMenuItem("暂停划词", null, (_, _) => _dispatcher.Invoke(() => IsEnabled = !IsEnabled))
        {
            Checked = !IsEnabled
        };
        menu.Items.Add(pause);

        menu.Items.Add(new WinForms.ToolStripMenuItem("设置…", null, (_, _) => _dispatcher.Invoke(ShowSettingsWindow)));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(new WinForms.ToolStripMenuItem("退出", null, (_, _) => _dispatcher.Invoke(Shutdown)));

        var previous = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        previous?.Dispose();
    }

    // ── 全局钩子 / 取词 ─────────────────────────────────────────

    private bool IsOwnSurfaceAt(Point physicalPoint)
    {
        try
        {
            var hwnd = NativeMethods.WindowFromPoint(new NativeMethods.POINT
            {
                X = (int)physicalPoint.X,
                Y = (int)physicalPoint.Y
            });
            if (hwnd == IntPtr.Zero) return false;
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            return pid == Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    private void OnHookLeftDown(MouseHookEvent e)
    {
        if (!IsEnabled) return;

        // 点击落在自己的浮层（工具栏/结果窗）上：不收起、不参与取词
        if (IsOwnSurfaceAt(e.ScreenPoint)) return;

        // 点击落在自己的浮层之外：先收起工具栏
        if (_toolbar?.IsVisible == true) _toolbar.HideToolbar();

        _downPoint = e.ScreenPoint;
        _isDoubleClick = e.IsDoubleClick;
        if (e.ClickCount <= 1) _dragStart = e.ScreenPoint;
        LogCenter.Shared.Trace($"鼠标按下 {e.ScreenPoint} count={e.ClickCount} 双击={e.IsDoubleClick}");
    }

    private void OnHookLeftUp(MouseHookEvent e)
    {
        if (!IsEnabled) return;

        var point = e.ScreenPoint;
        var dx = point.X - _dragStart.X;
        var dy = point.Y - _dragStart.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        var shouldCapture = _isDoubleClick || distance > 10;
        LogCenter.Shared.Trace($"鼠标抬起 {point} 距离={distance:F0} 触发={shouldCapture}");
        if (!shouldCapture) return;

        // 截图工具冲突防护（上游 v4.2.4 移植）：
        // 前台窗口是截图/遮罩工具（类名命中）→ 一律抑制；
        // 拖选模式下光标非文本（截图十字/箭头）→ 抑制，避免截图浮层上弹出工具栏。
        if (NativeMethods.IsScreenshotOverlayWindow())
        {
            LogCenter.Shared.Trace("前台根窗口类名命中截图工具关键词，抑制取词");
            return;
        }
        if (!_isDoubleClick && !NativeMethods.IsTextCursor())
        {
            LogCenter.Shared.Trace("光标非文本（疑似截图拖选），抑制取词");
            return;
        }

        // 250ms 防抖，避免拖拽结束的连击反复触发
        if ((DateTime.UtcNow - _lastCaptureUtc).TotalMilliseconds < 250) return;
        _lastCaptureUtc = DateTime.UtcNow;

        var anchor = point;
        var dragStart = _dragStart;
        var doubleClick = _isDoubleClick;
        _ = CaptureSelectionAsync(anchor, dragStart, doubleClick);
    }

    private void OnEscapePressed()
    {
        _dispatcher.Invoke(() =>
        {
            if (_toolbar?.IsVisible == true)
            {
                _toolbar.HideToolbar();
                return;
            }

            if (_result?.IsVisible == true && !_result.IsPinned) _result.Dismiss();
        });
    }

    private async Task CaptureSelectionAsync(Point anchor, Point dragStart, bool doubleClick)
    {
        try
        {
            var app = AppInfo.GetForeground();
            if (app is null || app.ProcessId == Environment.ProcessId) return;
            if (Settings.IsAppDisabled(app.ProcessName)) return;

            LastTargetApp = app;
            LogCenter.Shared.Trace($"开始取词：{app.ProcessName} 模式={Settings.ExtractionMode} 双击={doubleClick}");
            await Task.Delay(80);

            var result = await _capture.CaptureAsync(
                app, anchor, dragStart, doubleClick, Settings.ExtractionMode, Settings.AutoCopy);
            LogCenter.Shared.Trace($"取词结果：{result.Method} 长度={result.Text?.Length ?? 0}");

            if (result.Method == CaptureMethod.None || string.IsNullOrWhiteSpace(result.Text))
            {
                OnUi(() => _toolbar?.HideToolbar());
                return;
            }

            var text = result.Text.Trim();
            _pendingSelection = text;
            _pendingTarget = app;
            LogCenter.Shared.Info($"取词成功（{result.Method}）：{Shorten(text)}");

            OnUi(() =>
            {
                LastSelectedPreview = text;
                _toolbar?.ShowNear(
                    anchor,
                    PrimarySkills,
                    OverflowSkills,
                    Settings.ToolbarAppearance,
                    Settings.ToolbarAutoHideSeconds,
                    app,
                    text);
            });
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"取词失败：{ex.Message}");
        }
    }

    private static string Shorten(string text)
    {
        var flat = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return flat.Length <= 28 ? flat : flat[..28] + "…";
    }

    // ── 技能执行 ────────────────────────────────────────────────

    public void ExecuteSkill(SelectionSkill skill, string selection, Point anchor, TargetApp? target)
    {
        switch (skill.Behavior)
        {
            case SkillBehavior.Copy:
                ClipboardService.SetText(selection);
                LogCenter.Shared.Info("已复制选中文本");
                _toolbar?.HideToolbar();
                break;

            case SkillBehavior.Speak:
                _toolbar?.HideToolbar();
                Speech.Speak(selection);
                _result?.Present(skill, selection, anchor, target);
                break;

            default:
                _toolbar?.HideToolbar();
                _result?.Present(skill, selection, anchor, target);
                break;
        }
    }

    public void PreviewSkill(SelectionSkill skill)
    {
        var anchor = ScreenPlacement.CursorPhysical();
        ExecuteSkill(skill, "你好", anchor, LastTargetApp);
    }

    public void DisableCurrentApp()
    {
        var app = _pendingTarget ?? LastTargetApp;
        if (app is null) return;

        var entry = new DisabledAppEntry
        {
            ProcessName = app.ProcessName,
            DisplayName = app.DisplayName
        };
        DisableApp(entry);
        _toolbar?.HideToolbar();
    }

    // ── 技能编辑 ────────────────────────────────────────────────

    public void AddOrUpdateSkill(SelectionSkill skill, SelectionSkill? existing)
    {
        if (existing is null)
        {
            var insertIndex = Math.Min(4, Skills.Count);
            Skills.Insert(insertIndex, skill);
        }
        else
        {
            var index = Skills.IndexOf(existing);
            if (index >= 0) Skills[index] = skill;
        }

        PersistSkills();
    }

    public void DeleteSkill(SelectionSkill skill)
    {
        if (skill.IsBuiltIn) return;
        Skills.Remove(skill);
        PersistSkills();
    }

    public void ToggleSkill(SelectionSkill skill, bool enabled)
    {
        if (!enabled && Skills.Count(s => s.IsEnabled) <= 1) return;
        skill.IsEnabled = enabled;
        PersistSkills();
    }

    public void MoveSkill(SelectionSkill source, SelectionSkill? target)
    {
        var from = Skills.IndexOf(source);
        if (from < 0) return;

        var to = target is null ? Skills.Count - 1 : Skills.IndexOf(target);
        if (to < 0) return;
        if (from == to) return;

        Skills.Move(from, to);
        PersistSkills();
    }

    /// <summary>切换技能是否固定在工具栏常驻（pin / 移出）。</summary>
    public void ToggleToolbarPin(SelectionSkill skill, bool pinned)
    {
        skill.IsToolbar = pinned;
        PersistSkills();
    }

    private void PersistSkills()
    {
        Settings.Skills = Skills.Select(s => s.Clone()).ToList();
        SaveSettings();
        OnPropertyChanged(nameof(PrimarySkills));
        OnPropertyChanged(nameof(OverflowSkills));
        SkillsChanged?.Invoke();
    }

    // ── 黑名单 ──────────────────────────────────────────────────

    public void DisableApp(DisabledAppEntry entry)
    {
        if (DisabledApps.Any(e => string.Equals(e.ProcessName, entry.ProcessName, StringComparison.OrdinalIgnoreCase)))
            return;

        DisabledApps.Add(entry);
        PersistDisabledApps();
        LogCenter.Shared.Info($"已禁用应用：{entry.DisplayName}");
    }

    public void EnableApp(DisabledAppEntry entry)
    {
        var existing = DisabledApps.FirstOrDefault(e =>
            string.Equals(e.ProcessName, entry.ProcessName, StringComparison.OrdinalIgnoreCase));
        if (existing is null) return;

        DisabledApps.Remove(existing);
        PersistDisabledApps();
        LogCenter.Shared.Info($"已恢复应用：{existing.DisplayName}");
    }

    public void EnableAllApps()
    {
        if (DisabledApps.Count == 0) return;
        DisabledApps.Clear();
        PersistDisabledApps();
    }

    private void PersistDisabledApps()
    {
        Settings.DisabledApps = DisabledApps.ToList();
        SaveSettings();
        SettingsChanged?.Invoke();
    }

    // ── 账号 ────────────────────────────────────────────────────

    /// <summary>把状态更新切回 UI 线程：桥回调、后台任务都会走到这里。</summary>
    private void OnUi(Action action)
    {
        if (_dispatcher.CheckAccess()) action();
        else _dispatcher.Invoke(action);
    }

    public async Task RefreshAccountAsync(bool silent = false)
    {
        if (_accountBusy) return;
        _accountBusy = true;
        try
        {
            if (!silent) OnUi(() => StatusText = "正在同步豆包账号…");

            var profile = await Bridge.FetchAccountInfoAsync().ConfigureAwait(false);

            DoubaoCreditSummary? credit = null;
            if (profile.IsLoggedIn)
            {
                credit = await Bridge.FetchCreditSummaryAsync().ConfigureAwait(false);
            }

            var autoCheckIn = false;
            OnUi(() =>
            {
                UserProfile = profile;

                if (profile.IsLoggedIn)
                {
                    CreditText = credit?.CreditText ?? "";
                    CheckedInToday = credit?.CheckedIn ?? false;
                    CheckInStatusText = credit?.CheckedIn == true ? "今日已完成签到" : "今日尚未签到";
                    StatusText = "豆包账号已连接";

                    if (Settings.AutoCheckInOnLaunch && credit?.CheckedIn != true && _autoCheckInDay != TodayKey())
                    {
                        _autoCheckInDay = TodayKey();
                        autoCheckIn = true;
                    }
                }
                else
                {
                    CreditText = "";
                    CheckedInToday = false;
                    CheckInStatusText = "登录后可签到领额度";
                    StatusText = "豆包账号未登录";
                }
            });

            if (autoCheckIn)
            {
                await PerformCheckInAsync(silent: true).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"账号同步失败：{ex.Message}");
            OnUi(() => StatusText = "账号同步失败");
        }
        finally
        {
            _accountBusy = false;
            OnUi(() => OnPropertyChanged(nameof(IsLoggedIn)));
        }
    }

    public async Task PerformCheckInAsync(bool silent = false)
    {
        if (IsCheckingIn) return;
        if (!IsLoggedIn)
        {
            OnUi(() => CheckInStatusText = "请先扫码登录豆包账号");
            return;
        }

        OnUi(() =>
        {
            IsCheckingIn = true;
            CheckInStatusText = "正在签到…";
        });

        try
        {
            var result = await Bridge.PerformDailyCheckInAsync().ConfigureAwait(false);

            OnUi(() =>
            {
                CheckedInToday = result.Success;
                CheckInStatusText = result.Message;
            });

            if (result.Success)
            {
                OnUi(() =>
                {
                    Settings.LastCheckInDay = TodayKey();
                    SaveSettings();
                });
                LogCenter.Shared.Info(result.Message);
                await RefreshAccountAsync(silent: true).ConfigureAwait(false);
            }
            else if (!silent)
            {
                LogCenter.Shared.Warn($"签到未完成：{result.Message}");
            }
        }
        catch (Exception ex)
        {
            OnUi(() => CheckInStatusText = $"签到失败：{ex.Message}");
        }
        finally
        {
            OnUi(() =>
            {
                IsCheckingIn = false;
                CheckInChanged?.Invoke();
            });
        }
    }

    public void StartQrLogin()
    {
        QrState = QrLoginState.Loading;
        Bridge.StartQrLogin(
            state => _dispatcher.Invoke(() => QrState = state),
            profile => _dispatcher.Invoke(() =>
            {
                UserProfile = profile;
                StatusText = $"已登录：{profile.Nickname}";
                _ = RefreshAccountAsync(silent: true);
            }));
    }

    public void CancelQrLogin()
    {
        Bridge.StopQrLogin();
        QrState = QrLoginState.Idle;
    }

    public async Task LogoutAsync()
    {
        await Bridge.LogoutAsync().ConfigureAwait(false);
        OnUi(() =>
        {
            UserProfile = DoubaoUserProfile.Empty;
            CreditText = "";
            CheckedInToday = false;
            CheckInStatusText = "尚未签到";
            StatusText = "已退出豆包账号";
        });
    }

    public void OpenVerifyWindow()
    {
        Bridge.ShowBridgeWindow(true);
        LogCenter.Shared.Info("已打开人工验证窗口，完成验证后关闭即可");
    }

    // ── 设置持久化 ──────────────────────────────────────────────

    private void SaveSettings()
    {
        try
        {
            Settings.Skills = Skills.Select(s => s.Clone()).ToList();
            Settings.DisabledApps = DisabledApps.ToList();
            _store.Save(Settings);
            SettingsChanged?.Invoke();
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"保存设置失败：{ex.Message}");
        }
    }

    private static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
