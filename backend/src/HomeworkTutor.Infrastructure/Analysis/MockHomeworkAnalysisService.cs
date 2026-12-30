using HomeworkTutor.Application.Homework;



namespace HomeworkTutor.Infrastructure.Analysis;



public class MockHomeworkAnalysisService(ILocalHomeworkImageStore imageStore) : IHomeworkAnalysisService

{

    public async Task<HomeworkAnalysisResult> AnalyzeAsync(HomeworkAnalysisContext context, CancellationToken ct)

    {

        var contentFormat = Subjects.GetContentFormat(context.Subject);

        var material = await imageStore.LoadMaterialAsync(context.Images.Select(x => x.OssKey), ct);



        if (context.Images.Count > 0 && material.TotalFileCount == 0)

            throw new InvalidOperationException("上传文件在本地不存在或无法读取，无法分析");



        var questions = BuildQuestionsFromMaterial(context, material, contentFormat);

        return new HomeworkAnalysisResult(questions, "mock", contentFormat);

    }



    private static IReadOnlyList<AnalyzedQuestionDto> BuildQuestionsFromMaterial(

        HomeworkAnalysisContext context,

        HomeworkMaterialSet material,

        string contentFormat)

    {

        var questions = new List<AnalyzedQuestionDto>();

        var questionNo = 1;



        foreach (var doc in material.Documents)

        {

            var chunks = SplitIntoQuestionChunks(doc.Text);

            if (chunks.Count == 0)

            {

                questions.Add(CreateDocumentQuestion(

                    questionNo++,

                    $"【{doc.FileName}】\n{TrimStem(doc.Text)}",

                    contentFormat));

                continue;

            }



            foreach (var chunk in chunks)

                questions.Add(CreateDocumentQuestion(questionNo++, $"【{doc.FileName}】\n{TrimStem(chunk)}", contentFormat));

        }



        if (questions.Count == 0 && material.Images.Count > 0)

        {

            foreach (var image in material.Images)

                questions.Add(CreateImagePlaceholder(questionNo++, image.FileName, context.Subject, contentFormat));

        }



        if (questions.Count == 0)

        {

            questions.Add(new AnalyzedQuestionDto(

                1, 5,

                "未识别到可分析材料（请上传图片或 pdf/doc/xls 等文件）",

                "", "", false, 5, "未找到上传文件内容",

                SolutionContentFormat: contentFormat));

        }



        return questions;

    }



    private static IReadOnlyList<string> SplitIntoQuestionChunks(string text)

    {

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length == 0) return [];



        var chunks = new List<string>();

        var current = new List<string>();



        foreach (var line in lines)

        {

            var startsNew = StartsWithQuestionNumber(line);

            if (startsNew && current.Count > 0)

            {

                chunks.Add(string.Join('\n', current));

                current.Clear();

            }

            current.Add(line);

        }



        if (current.Count > 0)

            chunks.Add(string.Join('\n', current));



        if (chunks.Count <= 1 && !lines.Any(StartsWithQuestionNumber))

            return [text];



        return chunks;

    }



    private static bool StartsWithQuestionNumber(string line)

    {

        line = line.TrimStart();

        if (line.Length >= 2 && char.IsDigit(line[0]))

        {

            var i = 0;

            while (i < line.Length && char.IsDigit(line[i])) i++;

            if (i < line.Length && (line[i] is '.' or '、' or ')' or '）'))

                return true;

        }



        return line.StartsWith('（') && line.Length > 2 && char.IsDigit(line[1])

               || line.StartsWith('(') && line.Length > 2 && char.IsDigit(line[1])

               || line.StartsWith("第") && line.Contains('题');

    }



    private static AnalyzedQuestionDto CreateDocumentQuestion(int no, string stem, string contentFormat)

    {

        var isMath = contentFormat == SolutionContentFormats.Latex;

        return new AnalyzedQuestionDto(

            no,

            isMath ? (byte)4 : (byte)5,

            stem,

            "",

            "（mock：请配置 Cursor 以生成标准答案与详解）",

            false,

            5,

            "当前为 mock 模式，已按上传文档切题；配置 Cursor API Key 后可获得真实判题与讲解",

            SolutionSteps:

            [

                new SolutionStepDto(1, "审题", "根据上传文档原文审题", isMath ? "$x$" : "定位原文/题目要点"),

                new SolutionStepDto(2, "求解", "列出关键步骤", isMath ? "请启用 Cursor 获取 LaTeX 步骤" : "请启用 Cursor 获取完整步骤")

            ],

            SolutionExplanation: "mock 已按实际上传内容出题，不会返回其它样例题。",

            SolutionSetup: isMath ? "设未知数为 $x$" : "梳理题干要求",

            SolutionFinalFormula: isMath ? "$x = ?$" : "按文档要求作答",

            SolutionContentFormat: contentFormat,

            JudgeConfidence: 0.3m,

            DiagnosisConfidence: 0.3m);

    }



    private static AnalyzedQuestionDto CreateImagePlaceholder(

        int no, string fileName, string subject, string contentFormat)

    {

        return new AnalyzedQuestionDto(

            no, 4,

            $"【图片】{fileName}（mock 无法 OCR，本条对应上传的第 {no} 张图）",

            "",

            "（请配置 Cursor API Key 以识别图片中的真实题目）",

            false, 5,

            $"mock 模式：按上传图片数量返回占位题，不伪造多道{subject}样例",

            SolutionSteps:

            [

                new SolutionStepDto(1, "提示", "配置 Cursor 后即可对图片 OCR 切题",

                    contentFormat == SolutionContentFormats.Latex ? "$\\text{OCR}$" : "OCR")

            ],

            SolutionExplanation: "未启用 Cursor 时不会臆造额外题目。",

            SolutionContentFormat: contentFormat,

            JudgeConfidence: 0.2m,

            DiagnosisConfidence: 0.2m);

    }



    private static string TrimStem(string text)

        => text.Length <= 800 ? text : text[..800] + "…";

}

