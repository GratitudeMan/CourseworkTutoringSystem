using HomeworkTutor.Infrastructure;
using HomeworkTutor.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Worker 使用 DOTNET_ENVIRONMENT（不是 ASPNETCORE_ENVIRONMENT）
var env = builder.Environment.EnvironmentName;
var dbName = TryDbName(builder.Configuration.GetConnectionString("DefaultConnection"));
Console.WriteLine($"[Worker] Environment={env}; Database={dbName}; ContentRoot={builder.Environment.ContentRootPath}");
if (!builder.Environment.IsDevelopment() &&
    string.Equals(dbName, "HomeworkTutor", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine(
        "[Worker] 警告：当前非 Development 且连接正式库 HomeworkTutor。本地调试请设置 DOTNET_ENVIRONMENT=Development（连 HomeworkTutor_test）。");
}

static string TryDbName(string? cs)
{
    if (string.IsNullOrWhiteSpace(cs)) return "(none)";
    foreach (var part in cs.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (part.StartsWith("Database=", StringComparison.OrdinalIgnoreCase))
            return part["Database=".Length..];
        if (part.StartsWith("Initial Catalog=", StringComparison.OrdinalIgnoreCase))
            return part["Initial Catalog=".Length..];
    }
    return "(unknown)";
}
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<PersonalLlmKeyProbe>();
builder.Services.AddHostedService<CursorAnalysisWorker>();
builder.Services.AddHostedService<PersonalAnalysisWorker>();
builder.Services.AddHostedService<VariantPrepWorker>();
builder.Services.AddHostedService<PublicQuestionIndexJob>();

var host = builder.Build();
host.Run();
