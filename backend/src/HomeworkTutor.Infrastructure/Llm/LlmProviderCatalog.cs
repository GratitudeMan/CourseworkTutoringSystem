using HomeworkTutor.Application.Llm;

namespace HomeworkTutor.Infrastructure.Llm;

public static class LlmProviderCatalog
{
    public const string OpenAi = "openai";
    public const string DeepSeek = "deepseek";
    public const string Qwen = "qwen";
    public const string Doubao = "doubao";
    public const string Yuanbao = "yuanbao";
    public const string Custom = "custom";
    public const string Cursor = "cursor";
    public const string Heuristic = "heuristic";

    private static readonly IReadOnlyList<LlmProviderInfoDto> Providers =
    [
        new(
            OpenAi,
            "OpenAI",
            "https://api.openai.com/v1",
            "gpt-4o-mini",
            "在 platform.openai.com 创建 API Key；默认使用 Chat Completions。",
            true,
            ["gpt-4o-mini", "gpt-4o", "gpt-4.1-mini", "gpt-4.1", "o4-mini", "o3-mini"],
            ["https://api.openai.com/v1"],
            [
                "问 AI（文字讲解、追问）",
                "作业拍图分析（识图、判题、错因）",
                "看图题切图配图（模型出框后本地裁剪）",
                "启用后上传分析不限次数（走个人通道，不占平台每日次数）",
                "变式题 / 训练相关文本生成"
            ],
            [
                "需自备 OpenAI Key 与额度（部分地区可能无法直连）",
                "纯推理型号若本身不识图，拍图分析可能失败——请优先选 gpt-4o / gpt-4o-mini 等支持视觉的型号"
            ]),
        new(
            DeepSeek,
            "DeepSeek",
            "https://api.deepseek.com",
            "deepseek-chat",
            "在 platform.deepseek.com 创建 API Key。主打纯文本；系统调用时会关闭 thinking。",
            false,
            ["deepseek-chat", "deepseek-reasoner", "deepseek-v4-flash", "deepseek-v4-pro"],
            ["https://api.deepseek.com", "https://api.deepseek.com/v1"],
            [
                "问 AI 纯文字对话与讲解",
                "变式题等纯文本生成",
                "启用后上传次数按「个人模型」规则不限次（但见下方限制）"
            ],
            [
                "不支持作业拍图分析（接口不识图，不会传图片）",
                "不支持看图题切图配图（无法从卷面估坐标）",
                "带图问 AI 时不会把图片发给 DeepSeek",
                "已启用个人模型时作业分析不会回退平台——请改用通义等识图模型做拍作业"
            ]),
        new(
            Qwen,
            "通义千问",
            "https://dashscope.aliyuncs.com/compatible-mode/v1",
            "qwen3.7-plus",
            "阿里云百炼 / DashScope 的 OpenAI 兼容模式 Key。国内选北京节点，国际选 intl 节点。",
            true,
            [
                "qwen3.7-plus",
                "qwen3.7-max",
                "qwen3.6-plus",
                "qwen-plus",
                "qwen-turbo",
                "qwen-max",
                "qwen-plus-latest",
                "qwen-turbo-latest",
                "qwen-max-latest",
                "qwen-vl-plus",
                "qwen-vl-max",
                "qwen3-vl-plus",
                "qwen3-vl-flash",
                "qwen3-235b-a22b",
                "qwen3-32b"
            ],
            [
                "https://dashscope.aliyuncs.com/compatible-mode/v1",
                "https://dashscope-intl.aliyuncs.com/compatible-mode/v1"
            ],
            [
                "问 AI（文字 + 带图讲解）",
                "作业拍图分析（识图、判题、错因）",
                "看图题切图配图",
                "启用后上传分析不限次数（走个人通道，不占平台每日次数）",
                "变式题 / 训练相关文本生成"
            ],
            [
                "需阿里云百炼 / DashScope API Key 与额度",
                "国内/国际节点与 Key 区域需匹配，选错地址会调用失败"
            ]),
        new(
            Doubao,
            "豆包",
            "https://ark.cn-beijing.volces.com/api/v3",
            "ep-xxxxxxxx",
            "火山方舟：请在控制台创建接入点，把 ep-xxxx 填到模型名（或手动输入）。",
            true,
            ["ep-xxxxxxxx", "doubao-seed-1-6-250615", "doubao-1-5-pro-32k-250115", "doubao-1-5-lite-32k-250115"],
            ["https://ark.cn-beijing.volces.com/api/v3"],
            [
                "问 AI 文字对话",
                "选用支持视觉的接入点时可做作业拍图分析与切图",
                "启用后上传分析不限次数（走个人通道，不占平台每日次数）",
                "变式题等文本生成"
            ],
            [
                "必须配置正确的方舟接入点 ID（ep-xxxx），占位符无法调用",
                "是否识图取决于你开通的接入点型号——纯文本点无法拍图",
                "需火山引擎账号与额度"
            ]),
        new(
            Yuanbao,
            "腾讯元宝（混元）",
            "https://api.hunyuan.cloud.tencent.com/v1",
            "hunyuan-turbo",
            "腾讯混元 OpenAI 兼容接口；需混元 API Key。",
            true,
            ["hunyuan-turbo", "hunyuan-large", "hunyuan-standard", "hunyuan-lite", "hunyuan-vision"],
            ["https://api.hunyuan.cloud.tencent.com/v1"],
            [
                "问 AI 文字对话",
                "选用 hunyuan-vision 等视觉型号时可拍图分析与切图",
                "启用后上传分析不限次数（走个人通道，不占平台每日次数）",
                "变式题等文本生成"
            ],
            [
                "拍作业请选支持视觉的型号（如 hunyuan-vision），纯文本型号无法识图",
                "需腾讯混元 API Key 与额度"
            ]),
        new(
            Custom,
            "自定义（OpenAI 兼容）",
            "",
            "gpt-4o-mini",
            "任意提供 /chat/completions 的兼容网关，需自行填写 BaseUrl 与 Model。",
            true,
            ["gpt-4o-mini", "gpt-4o", "deepseek-chat", "qwen-plus", "自定义…"],
            ["https://api.openai.com/v1", "https://api.deepseek.com", "https://dashscope.aliyuncs.com/compatible-mode/v1", "自定义…"],
            [
                "兼容 OpenAI Chat Completions 的网关均可接入",
                "若网关支持 image_url，可用于拍图分析与切图",
                "启用后按个人模型规则：上传不限次且作业分析不回退平台"
            ],
            [
                "能力完全取决于你对接的网关/模型，本系统无法保证识图",
                "BaseUrl、Model、Key 填错会导致连通或分析失败",
                "若实际是纯文本模型，请勿指望拍作业成功"
            ]),
    ];

    public static IReadOnlyList<LlmProviderInfoDto> All => Providers;

    public static LlmProviderInfoDto? Find(string? providerId) =>
        Providers.FirstOrDefault(p => string.Equals(p.Id, providerId, StringComparison.OrdinalIgnoreCase));

    public static string DisplayName(string? providerId) =>
        Find(providerId)?.Name
        ?? (string.Equals(providerId, Cursor, StringComparison.OrdinalIgnoreCase) ? "平台"
            : string.Equals(providerId, Heuristic, StringComparison.OrdinalIgnoreCase) ? "本地启发式"
            : providerId ?? "unknown");

    public static string ResolveBaseUrl(string provider, string? overrideUrl)
    {
        if (!string.IsNullOrWhiteSpace(overrideUrl))
            return overrideUrl.Trim().TrimEnd('/');
        var p = Find(provider) ?? throw new ArgumentException($"Unknown provider: {provider}");
        if (string.IsNullOrWhiteSpace(p.DefaultBaseUrl))
            throw new ArgumentException("自定义供应商必须填写 BaseUrl");
        return p.DefaultBaseUrl.TrimEnd('/');
    }

    public static string ResolveModel(string provider, string? model)
    {
        if (!string.IsNullOrWhiteSpace(model))
            return model.Trim();
        var p = Find(provider);
        return p?.DefaultModel ?? "gpt-4o-mini";
    }

    public static bool SupportsVision(string provider) =>
        Find(provider)?.SupportsVision == true;
}
