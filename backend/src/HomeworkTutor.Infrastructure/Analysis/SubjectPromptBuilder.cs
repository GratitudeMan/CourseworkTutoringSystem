using System.Text;
using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Analysis;

internal static class SubjectPromptBuilder
{
    internal static string AppendFormatRules(StringBuilder sb, string subject)
    {
        var normalized = Subjects.Normalize(subject);
        var format = Subjects.GetContentFormat(normalized);

        sb.AppendLine($"学科：{normalized}");
        sb.AppendLine($"solutionContentFormat：{format}");
        sb.AppendLine();

        switch (normalized)
        {
            case Subjects.Math:
                AppendMathRules(sb);
                break;
            case Subjects.Chinese:
                AppendChineseRules(sb);
                break;
            case Subjects.English:
                AppendEnglishRules(sb);
                break;
            case Subjects.Physics:
                AppendPhysicsRules(sb);
                break;
            case Subjects.Chemistry:
                AppendChemistryRules(sb);
                break;
            default:
                AppendDefaultRules(sb);
                break;
        }

        return format;
    }

    private static void AppendMathRules(StringBuilder sb)
    {
        sb.AppendLine("【数学学科格式 — LaTeX】");
        sb.AppendLine("- setup、formula、finalFormula 必须使用 LaTeX（行内 $...$ 或独立公式）");
        sb.AppendLine("- 分数：\\frac{1}{4}x，乘号：\\times，推导：\\Rightarrow；角度：$45^{\\circ}$；根号：$\\sqrt{2}$");
        sb.AppendLine("- 禁止：45^o、sqrt2、裸写 frac（无反斜杠）等半成品字符串");
        sb.AppendLine("- standardAnswer 只填最终结果（如 \"$79^{\\circ}$ 或 $11^{\\circ}$\"、\"$\\sqrt{2}$\"），过程放 solutionSteps");
        sb.AppendLine("- 示例 formula：\"$\\frac{3}{4}x \\times \\frac{1}{3} = \\frac{1}{4}x$\"");
        sb.AppendLine("- 示例 finalFormula：\"$\\frac{1}{2}x = 60 \\Rightarrow x = 120$\"");
        sb.AppendLine("- 应用题必须：solutionSetup + solutionSteps(含 formula) + solutionFinalFormula");
        sb.AppendLine("- content 字段写中文步骤说明，formula 字段写 LaTeX 算式");
        sb.AppendLine();
        sb.AppendLine("【图形与几何 — 圆 / 扇形 / 阴影】");
        sb.AppendLine("- 圆周长：$C = 2\\pi r$ 或 $C = \\pi d$；圆面积：$S = \\pi r^{2}$");
        sb.AppendLine("- 环形（圆环）面积：$S = \\pi(R^{2}-r^{2})$");
        sb.AppendLine("- 扇形面积：$S = \\frac{n}{360}\\pi r^{2}$；扇形弧长：$l = \\frac{n}{360}\\times 2\\pi r$");
        sb.AppendLine("- $\\pi$ 取值以卷面为准（常见 $3.14$）；保留小数位按题目要求");
        sb.AppendLine("- 「如图」题：判题必须同时依据印刷文字与 diagramDescription；图上标注的半径、圆心角、阴影范围不得臆造");
        sb.AppendLine("- 阴影组合：先写清阴影由哪些基本图形加减构成，再列式");
        sb.AppendLine("- 图条件读不清时降低 judgeConfidence，勿编造缺失条件");
        sb.AppendLine("- 学生手写看不清时：studentAnswer 填「作答未识别成功」，studentAnswerConfidence≤0.4，禁止猜测作答");
        sb.AppendLine("- imageRegion 必须框完整图形（含全部顶点与底边），禁止半截图");
    }

    private static void AppendChineseRules(StringBuilder sb)
    {
        sb.AppendLine("【语文学科格式 — Markdown + 中文讲解】");
        sb.AppendLine("- formula 字段改用 Markdown：**关键词**、*批注*、> 原文引用");
        sb.AppendLine("- 阅读理解：steps 按「审题 → 定位原文 → 概括/赏析 → 组织答案」");
        sb.AppendLine("- 作文/病句：标注错误类型与修改建议，引用原句用 > 块引用");
        sb.AppendLine("- 不使用 LaTeX；solutionFinalFormula 可改为结论句（Markdown）");
        sb.AppendLine("- content / solutionExplanation / diagnosisSummary 必须全部用中文撰写");
        sb.AppendLine("- 日积月累/按要求填空/判断题：每个小题或每个空都要单独成题或在 stem 中完整列出，禁止只识别标题");
        sb.AppendLine("- 成语填空：每个序号（A/B/C…）与后面选择填空段都要识别；判断题每一句都要出题");
        sb.AppendLine("- 卷面字迹密、题量大时优先保证「不漏题」，讲解可从简");
    }

    private static void AppendEnglishRules(StringBuilder sb)
    {
        sb.AppendLine("【英语学科格式 — 中文讲解】");
        sb.AppendLine("- 题干/选项/原文可保留英文；standardAnswer 写正确答案（英文单词/句子/选项均可）");
        sb.AppendLine("- 【强制】solutionExplanation、solutionSteps.content、diagnosisSummary、solutionSetup 必须全部用中文");
        sb.AppendLine("- 讲解中引用英文原句时，先给英文，再用中文解释语法点与错因");
        sb.AppendLine("- 语法题：steps 用中文写「规则 → 错在哪 → 正确说法」；可附正确英文例句");
        sb.AppendLine("- 阅读理解：用中文说明定位依据与答案理由");
        sb.AppendLine("- 不使用 LaTeX；solutionFinalFormula 可写最终英文答案，其余讲解字段仍用中文");
        sb.AppendLine("- 禁止整段英文讲解；家长与学生需要看懂中文解析");
    }

    private static void AppendPhysicsRules(StringBuilder sb)
    {
        sb.AppendLine("【物理学科格式 — LaTeX + 中文讲解】");
        sb.AppendLine("- setup、formula、finalFormula 使用 LaTeX；单位用中文或国际单位符号（如 $\\mathrm{m/s}$、$\\mathrm{N}$）");
        sb.AppendLine("- 公式示例：$F=ma$、$W=Fs$、$v=s/t$、$P=UI$");
        sb.AppendLine("- content / solutionExplanation / diagnosisSummary 必须全部用中文");
        sb.AppendLine("- 步骤：已知 → 选用公式 → 代入 → 得结果（含单位）");
        sb.AppendLine("- 「如图」电路/受力图：结合 diagramDescription，勿臆造未标注的量");
        sb.AppendLine("- 学生作答看不清时：studentAnswer 填「作答未识别成功」，禁止猜测");
    }

    private static void AppendChemistryRules(StringBuilder sb)
    {
        sb.AppendLine("【化学学科格式 — LaTeX/化学式 + 中文讲解】");
        sb.AppendLine("- 化学式与方程式：用 LaTeX 或规范写法，如 $\\mathrm{H_2O}$、$\\mathrm{2H_2 + O_2 \\rightarrow 2H_2O}$");
        sb.AppendLine("- 配平、条件（加热/催化剂）写在步骤中；standardAnswer 给最终式或数值结果");
        sb.AppendLine("- content / solutionExplanation / diagnosisSummary 必须全部用中文");
        sb.AppendLine("- 实验题：按「现象 → 结论 → 方程式」组织 steps");
        sb.AppendLine("- 摩尔、质量分数等计算题：列式用 LaTeX，保留题目要求的有效数字");
        sb.AppendLine("- 学生作答看不清时：studentAnswer 填「作答未识别成功」，禁止猜测");
    }

    private static void AppendDefaultRules(StringBuilder sb)
    {
        sb.AppendLine("【通用格式 — Plain】");
        sb.AppendLine("- formula 用 plain 文本，分步骤说明");
        sb.AppendLine("- solutionExplanation / content / diagnosisSummary 一律用中文");
        sb.AppendLine("- 根据题型提供 steps 与 explanation");
    }
}
