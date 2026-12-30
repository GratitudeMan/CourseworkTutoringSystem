namespace HomeworkTutor.Application.Homework;

public interface IAnalysisAdmissionService
{
    /// <summary>提交分析前占用对应引擎名额；失败抛 <see cref="Common.SystemBusyException"/>。</summary>
    Task AdmitAsync(AnalysisEngine engine, CancellationToken ct);

    /// <summary>任务结束（成功/失败）释放对应引擎在途计数。</summary>
    Task ReleaseInFlightAsync(AnalysisEngine engine, CancellationToken ct);
}
