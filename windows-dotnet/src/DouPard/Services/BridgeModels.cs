using System.Text.Json;

namespace DouPard.Services;

/// <summary>一次桥接 fetch 的结果（对应 macOS 版 __DBFetchJSON 的返回结构）。</summary>
public sealed class BridgeResponse
{
    public int Status { get; init; }
    public JsonElement? Json { get; init; }
    public string Raw { get; init; } = "";
    public string? Error { get; init; }

    public bool HasJson => Json is { ValueKind: JsonValueKind.Object };

    public JsonElement? Path(params string[] keys)
    {
        if (Json is not { } root) return null;
        var current = root;
        foreach (var key in keys)
        {
            if (current.ValueKind != JsonValueKind.Object) return null;
            if (!current.TryGetProperty(key, out var next)) return null;
            current = next;
        }
        return current;
    }

    public string? StringAt(params string[] keys)
    {
        var node = Path(keys);
        if (node is null) return null;
        return node.Value.ValueKind switch
        {
            JsonValueKind.String => node.Value.GetString(),
            JsonValueKind.Number => node.Value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    public int? IntAt(params string[] keys)
    {
        var node = Path(keys);
        if (node is null) return null;
        if (node.Value.ValueKind == JsonValueKind.Number && node.Value.TryGetInt32(out var value)) return value;
        if (node.Value.ValueKind == JsonValueKind.String && int.TryParse(node.Value.GetString(), out var parsed)) return parsed;
        return null;
    }
}

public sealed class StreamCallbacks
{
    public Action<string> OnDelta { get; init; } = _ => { };
    public Action<string?, string?, string?> OnMeta { get; init; } = (_, _, _) => { };
    public Action<string> OnComplete { get; init; } = _ => { };
    public Action<int, string> OnError { get; init; } = (_, _) => { };
}

public sealed class TtsCallbacks
{
    public Action<byte[]> OnAudioChunk { get; init; } = _ => { };
    public Action OnFinish { get; init; } = () => { };
    public Action<string> OnError { get; init; } = _ => { };
}
