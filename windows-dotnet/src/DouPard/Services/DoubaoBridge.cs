using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using DouPard.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using WinForms = System.Windows.Forms;

namespace DouPard.Services;

/// <summary>
/// 豆包同源协议桥（Windows 版）：隐藏 WebView2 常驻 www.doubao.com/chat/，
/// 复用站点自身的登录态与请求签名，通过 chrome.webview 双向通信。
/// </summary>
public sealed class DoubaoBridge : IDisposable
{
    private const string ChatUrl = "https://www.doubao.com/chat/";
    private const string HomeUrl = "https://www.doubao.com/";

    private readonly object _gate = new();
    private readonly Dictionary<string, StreamCallbacks> _streams = new();
    private readonly Dictionary<string, StringBuilder> _buffers = new();
    private readonly Dictionary<string, TtsCallbacks> _tts = new();

    private Thread? _thread;
    private Dispatcher? _dispatcher;
    private WinForms.Form? _host;
    private WebView2? _webView;
    private TaskCompletionSource<bool> _readyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource? _qrCts;
    private bool _disposed;

    public string UserDataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DouPard", "WebView2");

    public bool IsReady { get; private set; }
    public event Action<bool>? ReadyChanged;

    public static string BridgeScript { get; } = LoadBridgeScript();

    // ── 生命周期 ────────────────────────────────────────────────

    public void Start()
    {
        if (_thread is not null) return;
        _thread = new Thread(ThreadProc)
        {
            IsBackground = true,
            Name = "DouPard.DoubaoBridge"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopQrLogin();
        try
        {
            _dispatcher?.Invoke(() =>
            {
                try { _webView?.Dispose(); } catch { }
                try { _host?.Close(); } catch { }
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 退出阶段忽略
        }
    }

    private void ThreadProc()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        try
        {
            Directory.CreateDirectory(UserDataFolder);
        }
        catch
        {
            // 目录创建失败交给 WebView2 报错
        }

        _host = new WinForms.Form
        {
            Text = "DouPard Bridge",
            FormBorderStyle = WinForms.FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = WinForms.FormStartPosition.Manual,
            Location = new System.Drawing.Point(-12000, -12000),
            Size = new System.Drawing.Size(1180, 820),
            Opacity = 0.01
        };

        _webView = new WebView2 { Dock = WinForms.DockStyle.Fill };
        _host.Controls.Add(_webView);
        _host.Show();

        _ = InitializeWebViewAsync();
        Dispatcher.Run();
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments =
                    "--disable-background-timer-throttling " +
                    "--disable-renderer-backgrounding " +
                    "--disable-backgrounding-occluded-windows " +
                    "--autoplay-policy=no-user-gesture-required"
            };

            var environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, options);
            await _webView!.EnsureCoreWebView2Async(environment);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;

            await core.AddScriptToExecuteOnDocumentCreatedAsync(BridgeScript);
            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationCompleted += OnNavigationCompleted;
            core.ProcessFailed += (_, e) => LogCenter.Shared.Error($"豆包内核异常：{e.ProcessFailedKind}");

            LogCenter.Shared.Info("豆包协议桥启动，正在加载 doubao.com…");
            core.Navigate(ChatUrl);
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"豆包协议桥初始化失败：{ex.Message}");
        }
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            LogCenter.Shared.Warn($"豆包页面加载失败：{e.WebErrorStatus}");
            return;
        }

        try
        {
            // 页面级导航后补注入一次，确保 SPA 内部跳转也能拿到桥
            await _webView!.ExecuteScriptAsync(BridgeScript);

            if (!IsReady)
            {
                // 给站点签名模块（bd-ticket-guard 等）留出初始化时间
                await Task.Delay(1200);
                IsReady = true;
                _readyTcs.TrySetResult(true);
                ReadyChanged?.Invoke(true);
                LogCenter.Shared.Info("豆包协议桥已就绪");
            }
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"桥注入失败：{ex.Message}");
        }
    }

    public async Task<bool> WaitUntilReadyAsync(TimeSpan timeout)
    {
        if (IsReady) return true;
        var completed = await Task.WhenAny(_readyTcs.Task, Task.Delay(timeout));
        return completed == _readyTcs.Task && IsReady;
    }

    private Task<T> OnBridgeThreadAsync<T>(Func<Task<T>> action)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return Task.FromResult(default(T)!);
        return dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    private Task OnBridgeThreadAsync(Func<Task> action)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return Task.CompletedTask;
        return dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    // ── JS 求值 ─────────────────────────────────────────────────

    private async Task<string?> EvalStringAsync(string expression, TimeSpan timeout)
    {
        var core = _webView?.CoreWebView2;
        if (core is null) return null;

        var id = Guid.NewGuid().ToString("N");
        var start = $@"(function() {{
            window.__dbEval = window.__dbEval || {{}};
            window.__dbEval['{id}'] = undefined;
            try {{
                Promise.resolve(({expression})).then(
                    function(v) {{
                        window.__dbEval['{id}'] = (typeof v === 'string') ? v : JSON.stringify(v === undefined ? null : v);
                    }},
                    function(e) {{ window.__dbEval['{id}'] = JSON.stringify({{ __error: String((e && e.message) || e) }}); }}
                );
            }} catch (e) {{
                window.__dbEval['{id}'] = JSON.stringify({{ __error: String((e && e.message) || e) }});
            }}
            return true;
        }})()";

        try
        {
            await _webView!.ExecuteScriptAsync(start);
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"脚本执行失败：{ex.Message}");
            return null;
        }

        var poll =
            $@"(function() {{
                var v = window.__dbEval ? window.__dbEval['{id}'] : undefined;
                return (v === undefined || v === null) ? null : String(v);
            }})()";

        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            string raw;
            try
            {
                raw = await _webView.ExecuteScriptAsync(poll);
            }
            catch
            {
                return null;
            }

            if (!string.IsNullOrEmpty(raw) && raw != "null")
            {
                try
                {
                    await _webView.ExecuteScriptAsync($"delete window.__dbEval['{id}']");
                }
                catch
                {
                    // 清理失败无所谓
                }

                var value = JsonSerializer.Deserialize<string>(raw);
                return string.IsNullOrEmpty(value) || value == "null" ? null : value;
            }

            await Task.Delay(20);
        }

        LogCenter.Shared.Warn("JS 求值超时");
        return null;
    }

    // ── HTTP（同源 fetch） ───────────────────────────────────────

    public Task<BridgeResponse?> FetchJsonAsync(
        string url,
        string method = "GET",
        object? body = null,
        Dictionary<string, string>? extraHeaders = null,
        TimeSpan? timeout = null)
    {
        var bodyJson = body is null ? "" : JsonSerializer.Serialize(body);
        var headerJson = extraHeaders is null ? "{}" : JsonSerializer.Serialize(extraHeaders);

        return OnBridgeThreadAsync(async () =>
        {
            if (!await WaitUntilReadyAsync(TimeSpan.FromSeconds(12)))
            {
                LogCenter.Shared.Warn("豆包页面尚未就绪，接口调用被跳过");
                return null;
            }

            var expression =
                $"window.__DBFetchJSONStr({JsonSerializer.Serialize(url)}, {JsonSerializer.Serialize(method)}, " +
                $"{JsonSerializer.Serialize(bodyJson)}, {JsonSerializer.Serialize(headerJson)})";

            var raw = await EvalStringAsync(expression, timeout ?? TimeSpan.FromSeconds(20));
            if (string.IsNullOrEmpty(raw)) return null;

            try
            {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                var status = root.TryGetProperty("status", out var statusNode) && statusNode.ValueKind == JsonValueKind.Number
                    ? statusNode.GetInt32()
                    : 0;
                var rawText = root.TryGetProperty("raw", out var rawNode) && rawNode.ValueKind == JsonValueKind.String
                    ? rawNode.GetString() ?? ""
                    : "";
                var error = root.TryGetProperty("error", out var errNode) && errNode.ValueKind == JsonValueKind.String
                    ? errNode.GetString()
                    : null;

                JsonElement? json = null;
                if (root.TryGetProperty("json", out var jsonNode) && jsonNode.ValueKind != JsonValueKind.Null)
                {
                    json = jsonNode.Clone();
                }

                return new BridgeResponse { Status = status, Json = json, Raw = rawText, Error = error };
            }
            catch (Exception ex)
            {
                LogCenter.Shared.Warn($"接口返回解析失败：{ex.Message}");
                return null;
            }
        });
    }

    // ── 账号 ────────────────────────────────────────────────────

    public async Task<DoubaoUserProfile> FetchAccountInfoAsync()
    {
        const string url =
            "https://www.doubao.com/passport/account/info/v2/?aid=497858&account_sdk_source=web&device_platform=web&language=zh&sdk_version=2.2.11-doubao.0";
        var response = await FetchJsonAsync(url);
        if (response?.Path("data") is null) return DoubaoUserProfile.Empty;

        var uid = response.StringAt("data", "user_id_str") ?? response.StringAt("data", "user_id") ?? "";
        if (string.IsNullOrEmpty(uid) || uid == "0") return DoubaoUserProfile.Empty;

        return new DoubaoUserProfile
        {
            UserId = uid,
            Nickname = response.StringAt("data", "name") ?? response.StringAt("data", "screen_name") ?? "豆包用户",
            AvatarUrl = response.StringAt("data", "avatar_url") ?? ""
        };
    }

    public async Task<DoubaoCreditSummary> FetchCreditSummaryAsync()
    {
        var summary = new DoubaoCreditSummary();

        // ── 主源：会员额度汇总（quota_grant 体系，签到 +200 额度计入这里） ──
        const string quotaUrl =
            "https://www.doubao.com/alice/commerce/sale/subscription/quota/summary/?version_code=20800&language=zh&device_platform=web&doubao_device_platform=web&aid=497858&os=windows&real_aid=497858&pkg_type=release_version&region=CN&sys_region=CN&samantha_web=1&use-olympus-account=1";
        var quotaResponse = await FetchJsonAsync(quotaUrl, "POST", new { });
        if (quotaResponse?.HasJson == true)
        {
            var remaining = quotaResponse.StringAt("data", "quota_remaining_amount");
            if (!string.IsNullOrEmpty(remaining))
            {
                summary.CreditText = remaining;
            }

            // 额度构成：赠送/订阅等分类的 total/used（诊断 + 便于 UI 展开）
            var usageNote = "";
            if (quotaResponse.Path("data", "quota_blance_usage") is { ValueKind: JsonValueKind.Array } usage)
            {
                var parts = new List<string>();
                foreach (var item in usage.EnumerateArray())
                {
                    var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "";
                    var total = item.TryGetProperty("total_amount", out var ta) && ta.ValueKind == JsonValueKind.String ? ta.GetString() : "";
                    var used = item.TryGetProperty("used_amount", out var ua) && ua.ValueKind == JsonValueKind.String ? ua.GetString() : "";
                    if (!string.IsNullOrEmpty(title)) parts.Add($"{title} {used}/{total}");
                }
                if (parts.Count > 0) usageNote = " 构成=" + string.Join("; ", parts);
            }

            LogCenter.Shared.Info($"额度汇总: status={quotaResponse.Status} 剩余={remaining ?? "(空)"}{usageNote}");
        }
        else
        {
            LogCenter.Shared.Warn($"额度汇总无有效响应: status={quotaResponse?.Status} error={quotaResponse?.Error}");
        }

        // ── 次源：积分接口（仅用于签到状态 + 主源失效时兜底） ──
        const string url =
            "https://www.doubao.com/commerce/benefit_supply/credit/get_credit_num_optional_tasks?aid=497858&device_platform=web&language=zh";
        var response = await FetchJsonAsync(url, "POST", new { need_tasks = true });

        if (response?.Path("data") is null)
        {
            LogCenter.Shared.Warn($"积分接口无有效响应: status={response?.Status} error={response?.Error}");
            return summary;
        }

        // 主源没拿到剩余额度时，回退到积分字段（老账号/旧接口）
        if (summary.CreditText == "—")
        {
            var creditInfo = response.Path("data", "credit_info");
            if (creditInfo is { ValueKind: JsonValueKind.Object })
            {
                foreach (var key in new[] { "total_credit_num", "total_credit", "remain_credit", "credit_num", "available_credit" })
                {
                    var value = response.StringAt("data", "credit_info", key);
                    if (!string.IsNullOrEmpty(value) && value != "0")
                    {
                        summary.CreditText = value;
                        break;
                    }
                }
            }
        }

        if (response.Path("data", "optional_tasks") is { ValueKind: JsonValueKind.Array } tasks)
        {
            foreach (var task in tasks.EnumerateArray())
            {
                var code = (task.TryGetProperty("task_key", out var keyNode) ? keyNode.GetString() : "") +
                           (task.TryGetProperty("title", out var titleNode) ? titleNode.GetString() : "");
                if (code.Contains("checkin") || code.Contains("签到"))
                {
                    if (task.TryGetProperty("status", out var statusNode) && statusNode.ValueKind == JsonValueKind.Number)
                    {
                        var status = statusNode.GetInt32();
                        summary.CheckedIn = status is 2 or 3;
                    }
                }
            }
        }

        return summary;
    }

    public async Task<DoubaoCheckInResult> PerformDailyCheckInAsync()
    {
        const string commonQuery = "aid=497858&device_platform=web&language=zh&version_code=20800";
        var checkInUrl = $"https://www.doubao.com/alice/ug/campaign/landing/checkin?{commonQuery}";

        var lastMessage = "";
        foreach (var scene in new[] { "pc_landing", "pc_sidebar", "desktop", "" })
        {
            var response = await FetchJsonAsync(checkInUrl, "POST", new
            {
                scene,
                biz_params = new Dictionary<string, object>()
            });
            if (response?.HasJson != true) continue;

            var code = response.IntAt("code") ?? response.IntAt("status_code") ?? -1;
            var message = response.StringAt("msg") ?? response.StringAt("message") ?? "";
            lastMessage = message;

            if (code == 710012001 || message.Contains("登录"))
            {
                return new DoubaoCheckInResult { Success = false, Message = "请先登录豆包账号" };
            }

            if (code == 0)
            {
                // 幂等签到：服务端对重复请求返回 idempotent=true（奖励已发过），不能当成新获得
                var idempotent = response.Path("data", "idempotent") is { ValueKind: JsonValueKind.True };
                if (idempotent)
                {
                    return new DoubaoCheckInResult { Success = true, AlreadyCheckedIn = true, Message = "今日已完成签到 ✓" };
                }

                var amount = response.StringAt("data", "reward_amount")
                             ?? response.StringAt("data", "amount")
                             ?? response.StringAt("data", "credit");
                var reward = string.IsNullOrEmpty(amount) ? null : $"+{amount} 额度";
                return new DoubaoCheckInResult
                {
                    Success = true,
                    Message = reward is null ? "今日签到成功 ✓" : $"签到成功，获得 {reward}",
                    RewardText = reward
                };
            }

            if (message.Contains("已签到") || message.Contains("重复") || message.Contains("already"))
            {
                return new DoubaoCheckInResult { Success = true, AlreadyCheckedIn = true, Message = "今日已完成签到 ✓" };
            }
        }

        // 兜底：活动任务列表里找签到项并领取
        var listUrl = $"https://www.doubao.com/alice/ug/campaign/list/?{commonQuery}";
        var listResponse = await FetchJsonAsync(listUrl, "POST", new { scene = "pc_sidebar" });
        if (listResponse?.Path("data", "campaigns") is { ValueKind: JsonValueKind.Array } campaigns)
        {
            var groupCode = listResponse.StringAt("data", "campaign_group_code") ?? "";
            foreach (var item in campaigns.EnumerateArray())
            {
                var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
                var itemCode = item.TryGetProperty("campaign_item_code", out var ic) && ic.ValueKind == JsonValueKind.String
                    ? ic.GetString() ?? ""
                    : (item.TryGetProperty("campaign_code", out var cc) && cc.ValueKind == JsonValueKind.String ? cc.GetString() ?? "" : "");
                var taskId = item.TryGetProperty("task_id", out var ti) ? ti.ToString() : "";

                if (!(title.Contains("签到") || itemCode.Contains("checkin") || itemCode.Contains("signin"))) continue;

                var claimUrl = $"https://www.doubao.com/alice/ug/campaign/item/reward/claim/?{commonQuery}";
                var claim = await FetchJsonAsync(claimUrl, "POST", new
                {
                    task_id = taskId,
                    campaign_group_code = groupCode,
                    campaign_item_code = itemCode
                });
                if (claim?.HasJson != true) continue;

                var claimCode = claim.IntAt("code") ?? -1;
                var claimMessage = claim.StringAt("msg") ?? "";
                if (claimCode == 0)
                {
                    return new DoubaoCheckInResult { Success = true, Message = "每日签到奖励领取成功 ✓" };
                }
                if (claimMessage.Contains("已"))
                {
                    return new DoubaoCheckInResult { Success = true, AlreadyCheckedIn = true, Message = "今日已完成签到 ✓" };
                }
            }
        }

        return new DoubaoCheckInResult
        {
            Success = false,
            Message = string.IsNullOrEmpty(lastMessage) ? "当前账号暂无可签到的活动或接口需验证" : lastMessage
        };
    }

    public async Task<(string? Text, string? Error)> QuickTranslateAsync(string text, int targetLangCode = 1)
    {
        const string url = "https://www.doubao.com/samantha/plugin/translate?aid=582478&version_code=20800&device_platform=web&language=zh";
        var response = await FetchJsonAsync(url, "POST", new
        {
            raw_text = text,
            target_lang = targetLangCode,
            source_lang = 0
        });

        if (response?.HasJson != true) return (null, "网络请求失败");

        var code = response.IntAt("code") ?? -1;
        if (code == 0)
        {
            var translated = response.StringAt("data", "translated_text")
                             ?? response.StringAt("data", "target_text")
                             ?? response.StringAt("data", "result");
            if (!string.IsNullOrEmpty(translated)) return (translated, null);
        }

        var message = response.StringAt("msg") ?? response.StringAt("message") ?? $"翻译接口返回错误({code})";
        LogCenter.Shared.Warn($"翻译接口未返回译文：status={response.Status} code={code} msg={message}");
        return (null, message);
    }

    // ── 流式问答 ────────────────────────────────────────────────

    public string StartStream(string prompt, string? conversationId, string? sectionId, StreamCallbacks callbacks)
    {
        var requestId = "s" + Guid.NewGuid().ToString("N")[..12];
        lock (_gate)
        {
            _streams[requestId] = callbacks;
            _buffers[requestId] = new StringBuilder();
        }

        var script =
            $"window.__DBStartStream({JsonSerializer.Serialize(requestId)}, {JsonSerializer.Serialize(prompt)}, " +
            $"{JsonSerializer.Serialize(conversationId ?? "")}, {JsonSerializer.Serialize(sectionId ?? "")});";

        _ = OnBridgeThreadAsync(async () =>
        {
            if (!await WaitUntilReadyAsync(TimeSpan.FromSeconds(8)))
            {
                callbacks.OnError(-3, "豆包页面未就绪，请检查网络后重试");
                lock (_gate) { _streams.Remove(requestId); _buffers.Remove(requestId); }
                return;
            }

            try
            {
                await _webView!.ExecuteScriptAsync(script);
            }
            catch (Exception ex)
            {
                callbacks.OnError(-1, ex.Message);
                lock (_gate) { _streams.Remove(requestId); _buffers.Remove(requestId); }
            }
        });

        return requestId;
    }

    public void AbortStream(string? requestId)
    {
        if (string.IsNullOrEmpty(requestId)) return;
        lock (_gate)
        {
            _streams.Remove(requestId);
            _buffers.Remove(requestId);
        }

        var script = $"window.__DBAbortStream && window.__DBAbortStream({JsonSerializer.Serialize(requestId)});";
        _ = OnBridgeThreadAsync(async () =>
        {
            try { await _webView!.ExecuteScriptAsync(script); }
            catch { }
        });
    }

    // ── 语音合成 ────────────────────────────────────────────────

    public void StartTts(string requestId, string text, TtsCallbacks callbacks, string speaker = "zh_female_taozi_conversation_v4_wvae_bigtts")
    {
        lock (_gate) _tts[requestId] = callbacks;

        var script =
            $"window.__DBStartTTS({JsonSerializer.Serialize(requestId)}, {JsonSerializer.Serialize(text)}, {JsonSerializer.Serialize(speaker)});";
        _ = OnBridgeThreadAsync(async () =>
        {
            try { await _webView!.ExecuteScriptAsync(script); }
            catch (Exception ex) { callbacks.OnError(ex.Message); }
        });
    }

    public void StopTts(string requestId)
    {
        lock (_gate) _tts.Remove(requestId);
        var script = $"window.__DBStopTTS && window.__DBStopTTS({JsonSerializer.Serialize(requestId)});";
        _ = OnBridgeThreadAsync(async () =>
        {
            try { await _webView!.ExecuteScriptAsync(script); }
            catch { }
        });
    }

    // ── 消息分发 ────────────────────────────────────────────────

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string raw;
        try
        {
            raw = e.WebMessageAsJson;
        }
        catch
        {
            return;
        }

        if (string.IsNullOrEmpty(raw) || raw == "null") return;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("type", out var typeNode)) return;

            var type = typeNode.GetString() ?? "";
            var requestId = root.TryGetProperty("reqId", out var rid) && rid.ValueKind == JsonValueKind.String
                ? rid.GetString() ?? ""
                : "";

            switch (type)
            {
                case "delta":
                {
                    var text = root.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                    StreamCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_streams.TryGetValue(requestId, out callbacks)) return;
                        _buffers[requestId].Append(text);
                    }
                    if (!string.IsNullOrEmpty(text)) SafeInvoke(() => callbacks.OnDelta(text));
                    break;
                }
                case "meta":
                {
                    StreamCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_streams.TryGetValue(requestId, out callbacks)) return;
                    }
                    var conversationId = GetString(root, "conversationId");
                    var sectionId = GetString(root, "sectionId");
                    var messageId = GetString(root, "messageId");
                    SafeInvoke(() => callbacks.OnMeta(conversationId, sectionId, messageId));
                    break;
                }
                case "done":
                {
                    StreamCallbacks? callbacks;
                    string full;
                    lock (_gate)
                    {
                        if (!_streams.Remove(requestId, out callbacks)) return;
                        full = _buffers.TryGetValue(requestId, out var buffer) ? buffer.ToString() : "";
                        _buffers.Remove(requestId);
                    }
                    SafeInvoke(() => callbacks.OnComplete(full));
                    break;
                }
                case "error":
                {
                    StreamCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_streams.Remove(requestId, out callbacks)) return;
                        _buffers.Remove(requestId);
                    }
                    var code = root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : -1;
                    var message = GetString(root, "message");
                    SafeInvoke(() => callbacks.OnError(code, message));
                    break;
                }
                case "debug":
                {
                    // 桥诊断通道：未识别帧的 event_type + 预览，只写日志，不影响流
                    var eventType = root.TryGetProperty("eventType", out var et) ? et.ToString() : "";
                    var reason = GetString(root, "reason");
                    var preview = GetString(root, "preview");
                    LogCenter.Shared.Warn($"桥诊断(流 {requestId}): et={eventType} reason={reason} preview={preview}");
                    break;
                }
                case "stats":
                {
                    // 全帧统计：帧数 / delta 帧数 / event_type 分布 / 最近帧，只写日志
                    var frameCount = root.TryGetProperty("frameCount", out var fc) ? fc.ToString() : "";
                    var deltaFrames = root.TryGetProperty("deltaFrames", out var df) ? df.ToString() : "";
                    var etCounts = root.TryGetProperty("etCounts", out var ec) ? ec.ToString() : "";
                    var lastFrames = root.TryGetProperty("lastFrames", out var lf) ? lf.ToString() : "";
                    var reason = GetString(root, "reason");
                    LogCenter.Shared.Info($"流统计(流 {requestId}): frames={frameCount} delta={deltaFrames} reason={reason} et={etCounts} last3={lastFrames}");
                    break;
                }
                case "tts_chunk":
                {
                    TtsCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_tts.TryGetValue(requestId, out callbacks)) return;
                    }
                    var base64 = GetString(root, "base64");
                    if (string.IsNullOrEmpty(base64)) return;
                    try
                    {
                        var bytes = Convert.FromBase64String(base64);
                        SafeInvoke(() => callbacks.OnAudioChunk(bytes));
                    }
                    catch
                    {
                        // 分片损坏直接丢弃
                    }
                    break;
                }
                case "tts_done":
                {
                    TtsCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_tts.Remove(requestId, out callbacks)) return;
                    }
                    SafeInvoke(callbacks.OnFinish);
                    break;
                }
                case "tts_error":
                {
                    TtsCallbacks? callbacks;
                    lock (_gate)
                    {
                        if (!_tts.Remove(requestId, out callbacks)) return;
                    }
                    var message = GetString(root, "message");
                    SafeInvoke(() => callbacks.OnError(message));
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"桥消息解析失败：{ex.Message}");
        }
    }

    private static string GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var node) && node.ValueKind == JsonValueKind.String
            ? node.GetString() ?? ""
            : "";

    private static void SafeInvoke(Action action)
    {
        try { action(); }
        catch (Exception ex) { LogCenter.Shared.Warn($"回调异常：{ex.Message}"); }
    }

    // ── 登录 / 登出 ─────────────────────────────────────────────

    public void StartQrLogin(Action<QrLoginState> onState, Action<DoubaoUserProfile> onLoggedIn)
    {
        StopQrLogin();
        var cts = new CancellationTokenSource();
        _qrCts = cts;
        onState(QrLoginState.Loading);

        _ = Task.Run(async () =>
        {
            try
            {
                await RunQrLoginAsync(onState, onLoggedIn, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // 用户取消
            }
            catch (Exception ex)
            {
                onState(QrLoginState.Failed($"登录流程异常：{ex.Message}"));
            }
        });
    }

    private async Task RunQrLoginAsync(Action<QrLoginState> onState, Action<DoubaoUserProfile> onLoggedIn, CancellationToken token)
    {
        if (!await WaitUntilReadyAsync(TimeSpan.FromSeconds(15)))
        {
            onState(QrLoginState.Failed("豆包页面未就绪，请检查网络后重试"));
            return;
        }

        const string qrUrl =
            "https://www.doubao.com/passport/web/get_qrcode/?aid=497858&account_sdk_source=web&language=zh&next=https%3A%2F%2Fwww.doubao.com%2Fchat%2F";
        var qrResponse = await FetchJsonAsync(qrUrl);
        var errorCode = qrResponse?.IntAt("data", "error_code");
        var qrToken = qrResponse?.StringAt("data", "token");
        var qrImage = qrResponse?.StringAt("data", "qrcode");

        if (qrResponse?.Path("data") is null || errorCode != 0 || string.IsNullOrEmpty(qrToken) || string.IsNullOrEmpty(qrImage))
        {
            var description = qrResponse?.StringAt("data", "description") ?? "获取登录二维码失败";
            onState(QrLoginState.Failed(description));
            return;
        }

        LogCenter.Shared.Info("已获取豆包登录二维码，等待手机扫码…");
        onState(new QrLoginState { Phase = QrLoginPhase.Ready, Token = qrToken, ImageBase64 = qrImage });

        for (int attempt = 0; attempt < 80; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await Task.Delay(1500, token);
            token.ThrowIfCancellationRequested();

            var checkUrl =
                "https://www.doubao.com/passport/web/check_qrconnect/?aid=497858&account_sdk_source=web&language=zh&next=https%3A%2F%2Fwww.doubao.com%2Fchat%2F&token=" + qrToken;
            var poll = await FetchJsonAsync(checkUrl);
            if (poll?.Path("data") is null) continue;

            var pollError = poll.IntAt("data", "error_code") ?? 0;
            if (pollError != 0)
            {
                if (pollError is 2035 or 1105)
                {
                    var description = poll.StringAt("data", "description") ?? $"触发风控校验({pollError})";
                    onState(QrLoginState.Failed($"{description}，请点下方「验证登录」"));
                    return;
                }
                continue;
            }

            var status = (poll.StringAt("data", "status") ?? "").ToLowerInvariant();
            switch (status)
            {
                case "scanned":
                    onState(new QrLoginState { Phase = QrLoginPhase.Scanned, Token = qrToken, ImageBase64 = qrImage });
                    break;

                case "confirmed":
                case "login":
                {
                    onState(new QrLoginState { Phase = QrLoginPhase.Confirmed, Token = qrToken, ImageBase64 = qrImage });
                    LogCenter.Shared.Info("扫码已确认，正在建立豆包登录态…");

                    var redirect = poll.StringAt("data", "redirect_url");
                    if (!string.IsNullOrEmpty(redirect))
                    {
                        await NavigateAsync(redirect, TimeSpan.FromSeconds(8));
                    }

                    for (int retry = 1; retry <= 8; retry++)
                    {
                        token.ThrowIfCancellationRequested();
                        var profile = await FetchAccountInfoAsync();
                        if (profile.IsLoggedIn)
                        {
                            LogCenter.Shared.Info($"豆包登录成功：{profile.Nickname}");
                            onLoggedIn(profile);
                            return;
                        }

                        if (retry == 3)
                        {
                            await NavigateAsync(ChatUrl, TimeSpan.FromSeconds(8));
                        }
                        else
                        {
                            await Task.Delay(750, token);
                        }
                    }

                    onState(QrLoginState.Failed("登录态同步超时，请关闭弹窗或点刷新查看账号状态"));
                    return;
                }

                case "expired":
                    onState(QrLoginState.Expired("二维码已过期，请点击刷新"));
                    return;

                case "refused":
                    onState(QrLoginState.Expired("手机端已取消登录，请重新扫码"));
                    return;
            }
        }

        onState(QrLoginState.Expired("二维码已超时，请点击刷新"));
    }

    public void StopQrLogin()
    {
        try { _qrCts?.Cancel(); } catch { }
        _qrCts?.Dispose();
        _qrCts = null;
    }

    public async Task LogoutAsync()
    {
        await FetchJsonAsync("https://www.doubao.com/passport/web/logout/?aid=497858&account_sdk_source=web");

        await OnBridgeThreadAsync(async () =>
        {
            try
            {
                _webView!.CoreWebView2.CookieManager.DeleteAllCookies();
                _webView.CoreWebView2.Navigate(HomeUrl);
                await Task.Delay(600);
                _webView.CoreWebView2.Navigate(ChatUrl);
            }
            catch (Exception ex)
            {
                LogCenter.Shared.Warn($"清理登录态失败：{ex.Message}");
            }
        });

        LogCenter.Shared.Info("已退出豆包账号并清理本地会话");
    }

    /// <summary>在隐藏 WebView 中导航并等待完成（用于扫码后的 SSO 跳转）。</summary>
    public async Task NavigateAsync(string url, TimeSpan timeout)
    {
        await OnBridgeThreadAsync(async () =>
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Handler(object? s, CoreWebView2NavigationCompletedEventArgs e)
            {
                completion.TrySetResult(e.IsSuccess);
            }

            var core = _webView!.CoreWebView2;
            core.NavigationCompleted += Handler;
            try
            {
                core.Navigate(url);
                await Task.WhenAny(completion.Task, Task.Delay(timeout));
            }
            finally
            {
                core.NavigationCompleted -= Handler;
            }
        });
    }

    /// <summary>打开人工验证窗口时把隐藏 WebView 切到前台显示（供滑块验证）。</summary>
    public void ShowBridgeWindow(bool visible)
    {
        _dispatcher?.Invoke(() =>
        {
            if (_host is null) return;
            if (visible)
            {
                _host.Opacity = 1;
                _host.Location = new System.Drawing.Point(120, 120);
                _host.Size = new System.Drawing.Size(520, 700);
                _host.ShowInTaskbar = true;
                _host.Activate();
            }
            else
            {
                _host.Opacity = 0.01;
                _host.Location = new System.Drawing.Point(-12000, -12000);
                _host.Size = new System.Drawing.Size(1180, 820);
                _host.ShowInTaskbar = false;
            }
        });
    }

    private static string LoadBridgeScript()
    {
        var assembly = typeof(DoubaoBridge).Assembly;
        using var stream = assembly.GetManifestResourceStream("DouPard.Assets.bridge.js");
        if (stream is null)
        {
            LogCenter.Shared.Error("内置协议桥脚本缺失");
            return "window.__DBNativeBridgeInstalled = true;";
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
