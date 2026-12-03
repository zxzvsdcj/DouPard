using System.Text.Json.Serialization;

namespace DouPard.Models;

/// <summary>技能点击后的行为，对应 macOS 版 SelectionSkill.Behavior。</summary>
public enum SkillBehavior
{
    AiPrompt,
    Translate,
    Speak,
    Copy
}

/// <summary>工具栏技能（内置 8 个 + 用户自定义）。</summary>
public sealed class SelectionSkill
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>图标键：sparkles / translate / lightbulb / list / globe / wand / speaker / copy 或自定义。</summary>
    public string Icon { get; set; } = "sparkles";
    public string PromptTemplate { get; set; } = "";
    public SkillBehavior Behavior { get; set; } = SkillBehavior.AiPrompt;
    public bool IsEnabled { get; set; } = true;
    public bool IsBuiltIn { get; set; }

    [JsonIgnore]
    public string PopoverTitle => Id switch
    {
        "ask_doubao" => "这里是我的回答",
        "translate" => "这里是我的翻译",
        "explain" => "这里是我的解释",
        "summarize" => "这里是我的总结",
        "search" => "AI 搜索结果",
        "polish" => "这里是我的润色",
        _ => "这里是我的回答"
    };

    public SelectionSkill Clone() => (SelectionSkill)MemberwiseClone();

    /// <summary>与 macOS 版一致的提示词装配规则。</summary>
    public string BuildPrompt(string text, string targetLang = "自动")
    {
        if (Id == "translate" || Behavior == SkillBehavior.Translate)
        {
            string prompt;
            if (targetLang == "中文")
            {
                prompt = "请将以下内容准确翻译为中文，只输出译文本身：";
            }
            else if (targetLang == "英文")
            {
                prompt = "请将以下内容准确翻译为英文，只输出译文本身：";
            }
            else
            {
                bool isChinese = text.Any(c => c >= 0x4E00 && c <= 0x9FFF);
                prompt = isChinese
                    ? "请将以下内容准确翻译为英文，只输出译文本身："
                    : "请将以下内容准确翻译为中文，只输出译文本身：";
            }
            return $"{prompt}\n\n{text}";
        }

        if (PromptTemplate.Contains("{selection}"))
        {
            return PromptTemplate.Replace("{selection}", text);
        }

        if (string.IsNullOrWhiteSpace(PromptTemplate))
        {
            return text;
        }

        return $"{PromptTemplate}\n\n{text}";
    }

    public static List<SelectionSkill> CreateDefaults() => new()
    {
        new SelectionSkill { Id = "ask_doubao", Name = "问问豆包", Icon = "sparkles", PromptTemplate = "{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "translate", Name = "翻译", Icon = "translate", PromptTemplate = "请将以下内容准确翻译为中文（若原文已是中文则翻译为英文）：\n\n{selection}", Behavior = SkillBehavior.Translate, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "explain", Name = "解释", Icon = "lightbulb", PromptTemplate = "请用清晰简洁的中文解释以下内容的含义、要点与语境：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "summarize", Name = "总结", Icon = "list", PromptTemplate = "请简明扼要地总结以下内容的核心要点：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "search", Name = "AI 搜索", Icon = "globe", PromptTemplate = "请结合最新背景信息，全面检索并梳理以下主题的核心事实、来源与关键结论：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "polish", Name = "润色", Icon = "wand", PromptTemplate = "请帮我润色优化以下文字，使其表达更流畅自然，直接给出润色结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "read", Name = "朗读", Icon = "speaker", PromptTemplate = "", Behavior = SkillBehavior.Speak, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "copy", Name = "复制", Icon = "copy", PromptTemplate = "", Behavior = SkillBehavior.Copy, IsEnabled = true, IsBuiltIn = true }
    };

    /// <summary>设置页图标网格可选图标。</summary>
    public static readonly string[] IconOptions =
    {
        "sparkles", "translate", "lightbulb", "list", "globe", "wand",
        "speaker", "copy", "book", "bubble", "seal", "code"
    };
}
