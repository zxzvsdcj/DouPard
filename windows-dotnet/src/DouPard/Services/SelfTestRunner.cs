using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DouPard.Models;

namespace DouPard.Services;

/// <summary>
/// 命令行 --selftest 批量技能自测：直接驱动桥层 StartStream，不经过划词/工具栏/结果窗口。
/// 逐技能串行执行，收集流式文本产出，最后生成 Markdown 报告。
/// </summary>
public sealed class SelfTestRunner
{
    private readonly AppController _controller;
    private const string TestText = "今天天气不错，我们一起去公园散步吧。";
    private static readonly TimeSpan PerSkillTimeout = TimeSpan.FromSeconds(75);
    /// <summary>技能间延迟：连发会触发服务端会话节流（[710022004]），放缓串行节奏规避。</summary>
    private static readonly TimeSpan InterSkillDelay = TimeSpan.FromSeconds(4);
    /// <summary>失败重试前等待。</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(8);

    public SelfTestRunner(AppController controller)
    {
        _controller = controller;
    }

    public async Task<string> RunAsync(string? nameFilter = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# DouPard 技能自测报告");
        sb.AppendLine();
        sb.AppendLine($"- 时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"- 测试样本：{TestText}");
        if (!string.IsNullOrEmpty(nameFilter))
        {
            sb.AppendLine($"- 过滤：仅测名称含「{nameFilter}」的技能");
        }
        sb.AppendLine();

        sb.AppendLine("## 桥就绪检查");
        var ready = await _controller.Bridge.WaitUntilReadyAsync(TimeSpan.FromSeconds(30));
        sb.AppendLine(ready
            ? "- ✅ 豆包协议桥已就绪"
            : "- ❌ 豆包协议桥 30 秒内未就绪，终止测试");
        sb.AppendLine();
        if (!ready)
        {
            return sb.ToString();
        }

        var aiSkills = _controller.Skills
            .Where(s => s.IsEnabled && (s.Behavior == SkillBehavior.AiPrompt || s.Behavior == SkillBehavior.Translate))
            .Where(s => string.IsNullOrEmpty(nameFilter) || s.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        sb.AppendLine($"## 待测 AI 技能（{aiSkills.Count} 个）");
        foreach (var skill in aiSkills)
        {
            sb.AppendLine($"- `{skill.Id}` — {skill.Name}");
        }
        sb.AppendLine();

        var results = new List<(SelectionSkill skill, bool ok, string status, int deltaLen, string preview, string error)>();
        for (var i = 0; i < aiSkills.Count; i++)
        {
            var skill = aiSkills[i];
            if (i > 0)
            {
                await Task.Delay(InterSkillDelay);
            }
            LogCenter.Shared.Info($"自测 [{i + 1}/{aiSkills.Count}] {skill.Name} 开始");
            var result = await RunSingleAsync(skill);

            // 失败重试一次（连发节流 / 瞬时错误的兜底）
            if (!result.ok && result.deltaLen == 0)
            {
                await Task.Delay(RetryDelay);
                LogCenter.Shared.Info($"自测 [{i + 1}/{aiSkills.Count}] {skill.Name} 重试（上次 {result.status}：{result.error}）");
                result = await RunSingleAsync(skill);
            }

            results.Add(result);
            LogCenter.Shared.Info(
                $"自测 [{i + 1}/{aiSkills.Count}] {skill.Name} → {result.status}（文本 {result.deltaLen} 字符）");
        }

        sb.AppendLine("## 结果明细");
        foreach (var (skill, ok, status, deltaLen, preview, error) in results)
        {
            var mark = ok ? "✅" : "❌";
            sb.AppendLine($"### {mark} {skill.Name}（`{skill.Id}`）— {status}");
            if (!string.IsNullOrEmpty(error))
            {
                sb.AppendLine($"- 错误：{error}");
            }
            if (deltaLen > 0)
            {
                sb.AppendLine($"- 流式文本长度：{deltaLen} 字符");
                sb.AppendLine($"- 预览：{preview}");
            }
            else
            {
                sb.AppendLine("- 无流式文本产出");
            }
            sb.AppendLine($"- 提示词：{Truncate(skill.BuildPrompt(TestText), 110)}");
            sb.AppendLine();
        }

        var okCount = results.Count(r => r.ok);
        var failList = results.Where(r => !r.ok).Select(r => r.skill.Name).ToList();
        sb.AppendLine($"## 汇总：{okCount}/{results.Count} 通过");
        if (failList.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("未通过：" + string.Join("、", failList));
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine("全部技能均正常产出流式文本。");
        }

        return sb.ToString();
    }

    private async Task<(SelectionSkill skill, bool ok, string status, int deltaLen, string preview, string error)> RunSingleAsync(SelectionSkill skill)
    {
        var prompt = skill.BuildPrompt(TestText);
        var buffer = new StringBuilder();
        var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? error = null;

        var requestId = _controller.Bridge.StartStream(prompt, null, null, new StreamCallbacks
        {
            OnDelta = text =>
            {
                lock (buffer)
                {
                    buffer.Append(text);
                }
            },
            OnComplete = _ => finished.TrySetResult(true),
            OnError = (code, msg) =>
            {
                error = $"[{code}] {msg}";
                finished.TrySetResult(true);
            }
        });

        if (string.IsNullOrEmpty(requestId))
        {
            return (skill, false, "未发起", 0, "", "StartStream 返回空 requestId");
        }

        var completed = await Task.WhenAny(finished.Task, Task.Delay(PerSkillTimeout));
        if (completed != finished.Task)
        {
            _controller.Bridge.AbortStream(requestId);
            var partial = Snapshot(buffer);
            return (skill, partial.Length > 0, "超时", partial.Length, Truncate(partial, 120),
                $"流式未在 {(int)PerSkillTimeout.TotalSeconds}s 内完成");
        }

        var text = Snapshot(buffer);
        if (!string.IsNullOrEmpty(error))
        {
            return (skill, false, "错误", text.Length, Truncate(text, 120), error);
        }

        return (skill, text.Length > 0, text.Length > 0 ? "完成" : "完成但无文本",
            text.Length, Truncate(text, 120), "");
    }

    private static string Snapshot(StringBuilder buffer)
    {
        lock (buffer)
        {
            return buffer.ToString();
        }
    }

    private static string Truncate(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= n ? s : s[..n] + "…";
    }
}