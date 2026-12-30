namespace HomeworkTutor.Application.Homework;

/// <summary>作业分析引擎：入队时定死，Worker 不得跨引擎回退。</summary>
public enum AnalysisEngine : byte
{
    Cursor = 1,
    Personal = 2,
}

public static class AnalysisEngineExtensions
{
    public static string Key(this AnalysisEngine engine) => engine switch
    {
        AnalysisEngine.Personal => "personal",
        _ => "cursor",
    };

    public static AnalysisEngine Parse(byte value) =>
        value == (byte)AnalysisEngine.Personal ? AnalysisEngine.Personal : AnalysisEngine.Cursor;
}
