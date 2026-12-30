using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HomeworkTutor.Infrastructure.Queue;

public sealed class RedisAnalysisQueueConsumer : IAnalysisQueueConsumer
{
    private readonly IConnectionMultiplexer _redis;
    private readonly AnalysisQueueOptions _options;
    private readonly ILogger<RedisAnalysisQueueConsumer> _logger;
    private readonly ConcurrentGroupState _cursor = new();
    private readonly ConcurrentGroupState _personal = new();

    public RedisAnalysisQueueConsumer(
        IConnectionMultiplexer redis,
        IOptions<AnalysisQueueOptions> options,
        ILogger<RedisAnalysisQueueConsumer> logger)
    {
        _redis = redis;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AnalysisQueueMessage?> DequeueAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = _options.Lane(engine);
        var state = engine == AnalysisEngine.Personal ? _personal : _cursor;
        await EnsureGroupAsync(lane, state, ct);

        var db = _redis.GetDatabase();
        var consumerName = ResolveConsumerName(lane);

        var pending = await db.StreamReadGroupAsync(
            lane.StreamKey,
            lane.ConsumerGroup,
            consumerName,
            "0",
            count: 1);
        var msg = ParseFirst(pending, engine);
        if (msg is not null) return msg;

        var entries = await db.StreamReadGroupAsync(
            lane.StreamKey,
            lane.ConsumerGroup,
            consumerName,
            ">",
            count: 1,
            noAck: false);
        return ParseFirst(entries, engine);
    }

    public async Task AckAsync(AnalysisQueueMessage message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.StreamId)) return;
        var lane = _options.Lane(message.Engine);
        var db = _redis.GetDatabase();
        await db.StreamAcknowledgeAsync(lane.StreamKey, lane.ConsumerGroup, message.StreamId);
    }

    private async Task EnsureGroupAsync(EngineQueueLane lane, ConcurrentGroupState state, CancellationToken ct)
    {
        if (Interlocked.CompareExchange(ref state.Ready, 1, 0) == 1) return;
        var db = _redis.GetDatabase();
        try
        {
            await db.StreamCreateConsumerGroupAsync(
                lane.StreamKey,
                lane.ConsumerGroup,
                "0-0",
                createStream: true);
        }
        catch (RedisServerException ex) when (ex.Message.Contains("BUSYGROUP", StringComparison.OrdinalIgnoreCase))
        {
            // already exists
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref state.Ready, 0);
            _logger.LogWarning(ex, "创建 Redis Stream 消费者组失败 stream={Stream}", lane.StreamKey);
            throw;
        }
    }

    private static string ResolveConsumerName(EngineQueueLane lane) =>
        string.IsNullOrWhiteSpace(lane.ConsumerName)
            ? $"worker-{Environment.MachineName}-{Environment.ProcessId}"
            : lane.ConsumerName.Trim();

    private static AnalysisQueueMessage? ParseFirst(StreamEntry[]? entries, AnalysisEngine fallbackEngine)
    {
        if (entries is null || entries.Length == 0) return null;
        var e = entries[0];
        if (e.IsNull) return null;
        long taskId = 0, homeworkId = 0;
        var engine = fallbackEngine;
        foreach (var nv in e.Values)
        {
            var name = nv.Name.ToString();
            var val = nv.Value.ToString();
            if (name == "taskId") long.TryParse(val, out taskId);
            if (name == "homeworkId") long.TryParse(val, out homeworkId);
            if (name == "engine" && string.Equals(val, "personal", StringComparison.OrdinalIgnoreCase))
                engine = AnalysisEngine.Personal;
        }
        if (taskId <= 0) return null;
        return new AnalysisQueueMessage(taskId, homeworkId, engine, e.Id.ToString());
    }

    private sealed class ConcurrentGroupState
    {
        public int Ready;
    }
}
