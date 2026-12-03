using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Threading;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace DouPard.Services;

/// <summary>
/// 顺序播放 AAC 分片的音频队列（独立 STA 线程 + MediaPlayer）。
/// </summary>
internal sealed class AudioQueuePlayer : IDisposable
{
    private readonly object _queueLock = new();
    private readonly Queue<byte[]> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();

    private Thread? _thread;
    private Dispatcher? _dispatcher;
    private MediaPlayer? _player;
    private MediaSource? _source;
    private InMemoryRandomAccessStream? _stream;
    private volatile bool _completed;
    private volatile bool _active;
    private bool _disposed;

    public event Action? Drained;
    public event Action<string>? Failed;
    public event Action<bool>? ActiveChanged;

    public bool IsActive => _active;

    public AudioQueuePlayer()
    {
        _thread = new Thread(ThreadProc)
        {
            IsBackground = true,
            Name = "DouPard.Audio"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private void ThreadProc()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _player = new MediaPlayer { AudioCategory = MediaPlayerAudioCategory.Media, Volume = 1.0 };
        _ = PumpAsync(_cts.Token);
        Dispatcher.Run();
    }

    public void Enqueue(byte[] data)
    {
        if (data.Length == 0 || _cts.IsCancellationRequested) return;
        lock (_queueLock) _queue.Enqueue(data);
        SetActive(true);
        _signal.Release();
    }

    public void Complete()
    {
        lock (_queueLock) _completed = true;
        _signal.Release();
    }

    public void StopAndFlush()
    {
        lock (_queueLock)
        {
            _queue.Clear();
            _completed = false;
        }

        _dispatcher?.Invoke(() =>
        {
            try { _player?.Pause(); } catch { }
            try { _player!.Source = null; } catch { }
        });

        SetActive(false);
    }

    public void SpeakFallback(string text)
    {
        _dispatcher?.Invoke(async () => await SpeakFallbackAsync(text));
    }

    private async Task SpeakFallbackAsync(string text)
    {
        try
        {
            using var synthesizer = new SpeechSynthesizer();
            var voice = SpeechSynthesizer.AllVoices
                .FirstOrDefault(v => v.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            if (voice is not null) synthesizer.Voice = voice;

            var speechStream = await synthesizer.SynthesizeTextToStreamAsync(text);
            SetActive(true);
            var source = MediaSource.CreateFromStream(speechStream, speechStream.ContentType);
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnEnded(MediaPlayer sender, object args) => done.TrySetResult(true);
            void OnFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) => done.TrySetResult(false);

            _player!.MediaEnded += OnEnded;
            _player.MediaFailed += OnFailed;
            try
            {
                _player.Source = source;
                _player.Play();
                var finished = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(90)));
                if (finished != done.Task) Failed?.Invoke("系统语音播放超时");
            }
            finally
            {
                _player.MediaEnded -= OnEnded;
                _player.MediaFailed -= OnFailed;
                SetActive(false);
            }
        }
        catch (Exception ex)
        {
            Failed?.Invoke($"系统语音不可用：{ex.Message}");
            SetActive(false);
        }
    }

    private async Task PumpAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            byte[]? chunk = null;
            var drained = false;
            lock (_queueLock)
            {
                if (_queue.Count > 0)
                {
                    chunk = _queue.Dequeue();
                }
                else if (_completed)
                {
                    drained = true;
                    _completed = false;
                }
            }

            if (drained)
            {
                SetActive(false);
                Drained?.Invoke();
                continue;
            }

            if (chunk is null) continue;

            var ok = await PlayChunkAsync(chunk, token);
            if (!ok)
            {
                Failed?.Invoke("音频分片播放失败");
                StopAndFlush();
            }
        }
    }

    private async Task<bool> PlayChunkAsync(byte[] bytes, CancellationToken token)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnEnded(MediaPlayer sender, object args) => completion.TrySetResult(true);
        void OnFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) => completion.TrySetResult(false);

        _player!.MediaEnded += OnEnded;
        _player.MediaFailed += OnFailed;
        try
        {
            _stream = new InMemoryRandomAccessStream();
            await _stream.WriteAsync(bytes.AsBuffer());
            _stream.Seek(0);

            _source = MediaSource.CreateFromStream(_stream, "audio/aac");
            _player.Source = _source;
            _player.Play();

            var finished = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(60), token));
            if (finished != completion.Task) return false;
            return await completion.Task;
        }
        catch (Exception ex)
        {
            Failed?.Invoke($"音频播放异常：{ex.Message}");
            return false;
        }
        finally
        {
            _player.MediaEnded -= OnEnded;
            _player.MediaFailed -= OnFailed;
        }
    }

    private void SetActive(bool value)
    {
        if (_active == value) return;
        _active = value;
        ActiveChanged?.Invoke(value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try
        {
            _dispatcher?.Invoke(() =>
            {
                try { _player?.Dispose(); } catch { }
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(1));
        }
        catch
        {
            // 退出阶段忽略
        }
    }
}

/// <summary>
/// 朗读服务：豆包神经网络 TTS 优先，失败时回退系统语音。
/// </summary>
public sealed class SpeechService : IDisposable
{
    private readonly DoubaoBridge _bridge;
    private readonly AudioQueuePlayer _player = new();
    private string? _requestId;
    private int _chunkCount;
    private bool _fallbackRequested;

    public SpeechService(DoubaoBridge bridge)
    {
        _bridge = bridge;
        _player.ActiveChanged += active => SpeakingChanged?.Invoke(active);
        _player.Failed += message =>
        {
            LogCenter.Shared.Warn($"朗读失败：{message}");
            SpeakingChanged?.Invoke(false);
        };
    }

    public event Action<bool>? SpeakingChanged;
    public bool IsSpeaking => _player.IsActive;

    public void Speak(string text)
    {
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return;

        Stop();
        _chunkCount = 0;
        _fallbackRequested = false;

        var requestId = "t" + Guid.NewGuid().ToString("N")[..10];
        _requestId = requestId;
        SpeakingChanged?.Invoke(true);

        _bridge.StartTts(requestId, trimmed, new TtsCallbacks
        {
            OnAudioChunk = bytes =>
            {
                _chunkCount++;
                _player.Enqueue(bytes);
            },
            OnFinish = () => _player.Complete(),
            OnError = message =>
            {
                LogCenter.Shared.Warn($"豆包语音合成失败：{message}");
                if (_chunkCount == 0 && !_fallbackRequested)
                {
                    _fallbackRequested = true;
                    _player.SpeakFallback(trimmed);
                }
                else
                {
                    _player.Complete();
                }
            }
        });
    }

    public void Stop()
    {
        if (!string.IsNullOrEmpty(_requestId))
        {
            _bridge.StopTts(_requestId!);
            _requestId = null;
        }

        _player.StopAndFlush();
        SpeakingChanged?.Invoke(false);
    }

    public void Dispose()
    {
        Stop();
        _player.Dispose();
    }
}
