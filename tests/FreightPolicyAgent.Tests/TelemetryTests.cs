using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using FreightPolicyAgent.Api.Telemetry;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Infrastructure.Agent;
using FreightPolicyAgent.Infrastructure.Telemetry;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace FreightPolicyAgent.Tests;

public class TelemetryTests
{
    private const string Secret = "SECRET-customer-text";

    // Semantic Kernel reads this switch once per process, so it has to be set before any test uses it
#pragma warning disable CA2255 // Meant for application code, which a test project is
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void EnableModelSpans() =>
        AppContext.SetSwitch("Microsoft.SemanticKernel.Experimental.GenAI.EnableOTelDiagnostics", true);

    [Fact]
    public async Task A_turn_is_one_trace_with_a_span_per_model_call_and_tool()
    {
        var azure = new ScriptedAzureOpenAI(
            ScriptedAzureOpenAI.ToolCalls(1000, 0, 100, 0, ("track_shipment", """{"proNumber":"CF-1004"}""")),
            ScriptedAzureOpenAI.Answer("Delivered.", 1200, 0, 50, 0));

        var spans = await CaptureAsync(() => azure.CreateAgent(new FakeRetriever([])).ChatAsync("Where is CF-1004?", []));

        var turn = Assert.Single(spans, s => s.OperationName == "freight.chat");
        Assert.Equal("answered", turn.GetTagItem("freight.outcome"));
        Assert.Equal(2, turn.GetTagItem("freight.usage.model_requests"));
        Assert.Equal(2200, turn.GetTagItem("freight.usage.input_tokens"));
        Assert.Equal(0.0037, (double)turn.GetTagItem("freight.cost_usd")!, precision: 10);

        var model = spans.Where(s => s.OperationName == "chat gpt-5-mini").ToList();
        Assert.Equal(2, model.Count);
        var tool = Assert.Single(spans, s => s.OperationName == "execute_tool track_shipment");
        Assert.All([.. model, tool], s => Assert.Equal(turn.SpanId, s.ParentSpanId));
    }

    [Fact]
    public async Task Spans_carry_no_question_answer_or_tool_arguments()
    {
        var azure = new ScriptedAzureOpenAI(
            ScriptedAzureOpenAI.ToolCalls(10, 0, 1, 0, ("search_policies", $$"""{"query":"{{Secret}}"}"""), ("track_shipment", $$"""{"proNumber":"{{Secret}}"}""")),
            ScriptedAzureOpenAI.Answer(Secret, 10, 0, 1, 0, Secret));
        var logs = new LogCapture();

        var spans = await CaptureAsync(() => azure.CreateAgent(new FakeRetriever([]), logs.Factory).ChatAsync(Secret, []));

        Assert.Contains(spans, s => s.OperationName == "execute_tool search_policies");
        Assert.NotEmpty(logs.Records);
        Assert.DoesNotContain(Secret, Describe(spans));
        Assert.DoesNotContain(Secret, string.Join('\n', logs.Records));
    }

    [Fact]
    public async Task A_failed_tool_leaks_nothing_and_its_turn_still_counts_tokens()
    {
        var azure = new ScriptedAzureOpenAI(
            ScriptedAzureOpenAI.ToolCalls(10, 0, 1, 0, ("search_policies", """{"query":"x"}""")),
            ScriptedAzureOpenAI.Answer("Sorry.", 10, 0, 1, 0));
        var logs = new LogCapture();

        var spans = await CaptureAsync(() => azure.CreateAgent(new FailingRetriever(), logs.Factory).ChatAsync("Hi", []));

        var tool = Assert.Single(spans, s => s.OperationName == "execute_tool search_policies");
        Assert.Equal(ActivityStatusCode.Error, tool.Status);
        Assert.DoesNotContain(Secret, Describe(spans));

        var text = string.Join('\n', logs.Records);
        Assert.DoesNotContain(Secret, text);
        Assert.Contains("Tool search_policies failed: InvalidOperationException", text);
        Assert.Equal(20, spans.Single(s => s.OperationName == "freight.chat").GetTagItem("freight.usage.input_tokens"));
    }

    [Fact]
    public async Task A_turn_that_fails_halfway_reports_the_tokens_it_spent()
    {
        var azure = new ScriptedAzureOpenAI(
            ScriptedAzureOpenAI.ToolCalls(1000, 0, 100, 0, ("track_shipment", """{"proNumber":"CF-1004"}""")),
            $$$"""{"error":{"code":"content_filter","message":"{{{Secret}}}"}}""");

        var spans = await CaptureAsync(() =>
            Assert.ThrowsAnyAsync<Exception>(() => azure.CreateAgent(new FakeRetriever([])).ChatAsync("Hi", [])));

        var turn = Assert.Single(spans, s => s.OperationName == "freight.chat");
        Assert.Equal("error", turn.GetTagItem("freight.outcome"));
        Assert.Equal(ActivityStatusCode.Error, turn.Status);
        Assert.Equal(1000, turn.GetTagItem("freight.usage.input_tokens"));
        Assert.DoesNotContain(Secret, Describe(spans));
    }

    [Fact]
    public void Logged_exceptions_keep_type_and_stack_but_not_the_message()
    {
        var logs = new LogCapture();
        try
        {
            throw new InvalidOperationException(Secret);
        }
        catch (InvalidOperationException ex)
        {
            logs.Factory.CreateLogger("Test").LogError(ex, "Request failed");
        }

        var record = Assert.Single(logs.Records);
        Assert.DoesNotContain(Secret, record);
        Assert.Contains("System.InvalidOperationException", record);
        Assert.Contains(nameof(Logged_exceptions_keep_type_and_stack_but_not_the_message), record);
    }

    /// <summary>Spans of the app and of Semantic Kernel created by the action, after the same redaction the API applies.</summary>
    private static async Task<List<Activity>> CaptureAsync(Func<Task> action)
    {
        var redact = new RedactSpanErrorProcessor();
        var spans = new ConcurrentQueue<Activity>();
        using var root = new Activity("test").Start();
        var traceId = root.TraceId; // other tests run in parallel

        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == FreightTelemetry.SourceName || source.Name.StartsWith("Microsoft.SemanticKernel", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == traceId)
                {
                    redact.OnEnd(activity);
                    spans.Enqueue(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        await action();
        return [.. spans];
    }

    private static string Describe(IEnumerable<Activity> spans) => string.Join('\n', spans.Select(s =>
        $"{s.OperationName} {s.DisplayName} {s.StatusDescription} {Describe(s.TagObjects)} {string.Join(' ', s.Events.Select(e => $"{e.Name} {Describe(e.Tags)}"))}"));

    private static string Describe(IEnumerable<KeyValuePair<string, object?>> tags) => string.Join(' ', tags.Select(t =>
        $"{t.Key}={(t.Value is System.Collections.IEnumerable items and not string ? string.Join(',', items.Cast<object?>()) : t.Value)}"));

    private sealed class FailingRetriever : IPolicyRetriever
    {
        public Task<PolicySearchResult> SearchAsync(string query, int top = 3, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Secret);
    }

    /// <summary>Real OpenTelemetry logging with the API's filter and redaction. Everything is enabled down to Trace.</summary>
    private sealed class LogCapture
    {
        public LogCapture()
        {
            Factory = LoggerFactory.Create(logging => logging
                .SetMinimumLevel(LogLevel.Trace)
                .AddFreightLogExportFilter()
                .AddOpenTelemetry(options =>
                {
                    options.IncludeFormattedMessage = true;
                    options.AddProcessor(new RedactLogExceptionProcessor());
                    options.AddProcessor(new Recorder(Records));
                }));
        }

        public ConcurrentQueue<string> Records { get; } = new();

        public ILoggerFactory Factory { get; }

        private sealed class Recorder(ConcurrentQueue<string> records) : BaseProcessor<LogRecord>
        {
            public override void OnEnd(LogRecord data) => records.Enqueue(
                $"{data.CategoryName} {data.FormattedMessage} {data.Exception} {Describe(data.Attributes ?? [])}");
        }
    }
}
