namespace DouPard.Models;

public sealed class DoubaoUserProfile
{
    public string UserId { get; set; } = "";
    public string Nickname { get; set; } = "";
    public string AvatarUrl { get; set; } = "";

    public bool IsLoggedIn => !string.IsNullOrEmpty(UserId) && UserId != "0";

    public static DoubaoUserProfile Empty => new();
}

public sealed class DoubaoCreditSummary
{
    public string CreditText { get; set; } = "—";
    public bool? CheckedIn { get; set; }
}

public sealed class DoubaoCheckInResult
{
    public bool Success { get; set; }
    public bool AlreadyCheckedIn { get; set; }
    public string Message { get; set; } = "";
    public string? RewardText { get; set; }
}

public enum QrLoginPhase
{
    Idle,
    Loading,
    Ready,
    Scanned,
    Confirmed,
    Expired,
    Failed
}

public sealed class QrLoginState
{
    public QrLoginPhase Phase { get; set; } = QrLoginPhase.Idle;
    public string Token { get; set; } = "";
    public string ImageBase64 { get; set; } = "";
    public string Message { get; set; } = "";

    public static QrLoginState Idle => new() { Phase = QrLoginPhase.Idle };
    public static QrLoginState Loading => new() { Phase = QrLoginPhase.Loading };
    public static QrLoginState Expired(string msg) => new() { Phase = QrLoginPhase.Expired, Message = msg };
    public static QrLoginState Failed(string msg) => new() { Phase = QrLoginPhase.Failed, Message = msg };
}

/// <summary>触发划词时记录的来源应用。</summary>
public sealed class TargetApp
{
    public int ProcessId { get; set; }
    public string ProcessName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ExecutablePath { get; set; } = "";

    public static TargetApp Unknown => new() { ProcessName = "", DisplayName = "应用" };
}
