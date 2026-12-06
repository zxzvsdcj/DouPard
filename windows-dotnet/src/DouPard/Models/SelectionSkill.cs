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
    /// <summary>是否固定在工具栏常驻（不受前 4 名限制；false 时按顺序补位/收纳到「更多」）。</summary>
    public bool IsToolbar { get; set; }

    [JsonIgnore]
    public string PopoverTitle => Id switch
    {
        "ask_doubao" => "这里是我的回答",
        "translate" => "这里是我的翻译",
        "explain" => "这里是我的解释",
        "summarize" => "这里是我的总结",
        "search" => "AI 搜索结果",
        "polish" => "这里是我的润色",
        "write_formal" => "正式版表达",
        "search_refine" => "优化后的搜索词",
        "prompt_refine" => "优化后的提示词",
        "error_explain" => "报错解释与修复方案",
        "code_gen" => "生成的代码",
        "pro_translate" => "这里是我的翻译",
        "line_explain" => "逐行代码解释",
        "code_fix" => "修正后的代码",
        "gen_okr" => "生成的 OKR",
        "error_summary" => "错误总结",
        "expand" => "扩写结果",
        "shorten" => "缩写结果",
        "grammar_fix" => "语法修正结果",
        "brainstorm" => "头脑风暴点子",
        "extract_keywords" => "提取的关键词",
        "write_moments" => "朋友圈文案",
        "writing_improve" => "改进后的写作",
        "extract_tasks" => "抽取的任务项",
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
        new SelectionSkill { Id = "ask_doubao", Name = "问问豆包", Icon = "sparkles", PromptTemplate = "{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true, IsToolbar = true },
        new SelectionSkill { Id = "translate", Name = "翻译", Icon = "translate", PromptTemplate = "请将以下内容准确翻译为中文（若原文已是中文则翻译为英文）：\n\n{selection}", Behavior = SkillBehavior.Translate, IsEnabled = true, IsBuiltIn = true, IsToolbar = true },
        new SelectionSkill { Id = "explain", Name = "解释", Icon = "lightbulb", PromptTemplate = "请用清晰简洁的中文解释以下内容的含义、要点与语境：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true, IsToolbar = true },
        new SelectionSkill { Id = "summarize", Name = "总结", Icon = "list", PromptTemplate = "请简明扼要地总结以下内容的核心要点：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true, IsToolbar = true },
        new SelectionSkill { Id = "search", Name = "AI 搜索", Icon = "globe", PromptTemplate = "请结合最新背景信息，全面检索并梳理以下主题的核心事实、来源与关键结论：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "polish", Name = "润色", Icon = "wand", PromptTemplate = "请帮我润色优化以下文字，使其表达更流畅自然，直接给出润色结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "read", Name = "朗读", Icon = "speaker", PromptTemplate = "", Behavior = SkillBehavior.Speak, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "copy", Name = "复制", Icon = "copy", PromptTemplate = "", Behavior = SkillBehavior.Copy, IsEnabled = true, IsBuiltIn = true },

        // —— 以下为从豆包移植的扩展技能（全部为 AiPrompt 提示词技能）——
        new SelectionSkill { Id = "write_formal", Name = "写正式点", Icon = "wand", PromptTemplate = "请将以下内容改写为更正式、专业的书面表达，保持原意，直接输出改写结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "search_refine", Name = "优化搜索词", Icon = "search_zoom", PromptTemplate = "请将以下内容提炼为 3-5 个精准的搜索关键词组合，用逗号分隔，直接输出：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "prompt_refine", Name = "优化提示词", Icon = "seal", PromptTemplate = "请将以下提示词优化改写，使其更清晰、具体、可执行，直接输出优化后的提示词：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "error_explain", Name = "解释代码报错", Icon = "code", PromptTemplate = "请解释以下代码报错信息的含义、可能的原因以及解决办法：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "code_gen", Name = "代码生成或补全", Icon = "code", PromptTemplate = "请根据以下需求生成完整可运行的代码；若是代码片段，请补全缺失部分并简要说明：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "pro_translate", Name = "专业中文翻译", Icon = "translate", PromptTemplate = "请将以下内容翻译为专业、地道的中文（若原文已是中文则润色为专业表达），保留术语准确性，直接输出译文：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "line_explain", Name = "逐行代码解释", Icon = "list", PromptTemplate = "请逐行解释以下代码的作用，并说明整体逻辑：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "code_fix", Name = "代码纠错", Icon = "code", PromptTemplate = "请检查以下代码中的错误并给出修正后的完整代码，同时说明修改了哪些点：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "gen_okr", Name = "生成 OKR", Icon = "seal", PromptTemplate = "请将以下目标拆解为 OKR（1 个目标 + 2-4 个可衡量的关键结果），直接输出：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "error_summary", Name = "错误总结", Icon = "bubble", PromptTemplate = "请总结以下内容中的错误、风险与教训，并给出改进建议：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "expand", Name = "扩写", Icon = "zoom_in", PromptTemplate = "请将以下内容扩写为更详细、丰富的版本，保持主题一致，直接输出扩写结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "shorten", Name = "缩写", Icon = "list", PromptTemplate = "请将以下内容缩写为简洁版本，保留核心信息，直接输出缩写结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "grammar_fix", Name = "语法修正", Icon = "wand", PromptTemplate = "请修正以下内容的语法错误和用词不当，使其表达正确自然，直接输出修正结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "brainstorm", Name = "头脑风暴", Icon = "lightbulb", PromptTemplate = "针对以下主题进行头脑风暴，给出尽可能多、多样的创意点子（不少于 10 个，分条列出）：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "extract_keywords", Name = "提取关键词", Icon = "tag", PromptTemplate = "请从以下内容中提取最重要的关键词和主题标签，用逗号分隔，直接输出：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "write_moments", Name = "写朋友圈文案", Icon = "bubble", PromptTemplate = "请根据以下内容写 2-3 条适合发朋友圈的文案，风格轻松自然，直接输出：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "writing_improve", Name = "写作改进", Icon = "wand", PromptTemplate = "请改进以下写作，使表达更清晰、更有条理、更生动，保留原意，直接输出改进结果：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true },
        new SelectionSkill { Id = "extract_tasks", Name = "抽取任务项", Icon = "check", PromptTemplate = "请从以下内容中抽取所有可执行的任务项，格式为「任务名｜负责人（如有）｜优先级（高/中/低）」，逐条列出：\n\n{selection}", Behavior = SkillBehavior.AiPrompt, IsEnabled = true, IsBuiltIn = true }
    };

    /// <summary>设置页图标网格可选图标。</summary>
    public static readonly string[] IconOptions =
    {
        "sparkles", "translate", "lightbulb", "list", "globe", "wand",
        "speaker", "copy", "book", "bubble", "seal", "code",
        "search_zoom", "zoom_in", "tag", "check"
    };
}
