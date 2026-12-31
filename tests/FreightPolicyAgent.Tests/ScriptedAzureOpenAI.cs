using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Infrastructure.Agent;
using FreightPolicyAgent.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;

namespace FreightPolicyAgent.Tests;

/// <summary>
/// Fake at the HTTP level: the real Semantic Kernel connector runs its function-calling loop against scripted
/// Azure OpenAI responses. The last response repeats, to simulate a model that never stops asking for tools.
/// </summary>
internal sealed class ScriptedAzureOpenAI(params string[] responses) : HttpMessageHandler
{
    private int _requests;

    public int Requests => _requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var index = Math.Min(Interlocked.Increment(ref _requests) - 1, responses.Length - 1);
        var body = responses[index];

        return Task.FromResult(new HttpResponseMessage(body.StartsWith("{\"error\"", StringComparison.Ordinal) ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
    }

    public static string Answer(string text, int input, int cached, int output, int reasoning, params string[] citations) =>
        Completion(
            new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = new JsonObject
                {
                    ["answer"] = text,
                    ["answered"] = true,
                    ["citations"] = new JsonArray([.. citations.Select(c => JsonValue.Create(c))]),
                }.ToJsonString(),
            },
            "stop", input, cached, output, reasoning);

    public static string ToolCalls(int input, int cached, int output, int reasoning, params (string Name, string Arguments)[] calls) =>
        Completion(
            new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = null,
                ["tool_calls"] = new JsonArray([.. calls.Select((c, i) => new JsonObject
                {
                    ["id"] = $"call_{i}",
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = $"freight-{c.Name}", ["arguments"] = c.Arguments },
                })]),
            },
            "tool_calls", input, cached, output, reasoning);

    private static string Completion(JsonObject message, string finishReason, int input, int cached, int output, int reasoning) =>
        new JsonObject
        {
            ["id"] = "chatcmpl-test",
            ["object"] = "chat.completion",
            ["created"] = 1_798_000_000,
            ["model"] = "gpt-5-mini-2025-08-07",
            ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["message"] = message, ["finish_reason"] = finishReason }),
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = input,
                ["completion_tokens"] = output,
                ["total_tokens"] = input + output,
                ["prompt_tokens_details"] = new JsonObject { ["cached_tokens"] = cached },
                ["completion_tokens_details"] = new JsonObject { ["reasoning_tokens"] = reasoning },
            },
        }.ToJsonString();

    /// <summary>The real agent, tools and rating data; only the model and the retriever are fake.</summary>
    public FreightAgent CreateAgent(IPolicyRetriever retriever, ILoggerFactory? loggerFactory = null)
    {
        loggerFactory ??= NullLoggerFactory.Instance;
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton(loggerFactory);
        builder.AddAzureOpenAIChatCompletion(
            TestPricing.ChatDeployment, "https://fake.openai.azure.com/", "not-a-key", httpClient: new HttpClient(this));

        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero));
        return new FreightAgent(
            builder.Build(),
            new RateCalculator(TmsDataLoader.LoadRateTable(TestData.RootPath), time),
            new JsonShipmentRepository(TmsDataLoader.LoadShipments(TestData.RootPath)),
            retriever,
            time,
            TestPricing.Estimator,
            loggerFactory.CreateLogger<FreightAgent>());
    }
}
