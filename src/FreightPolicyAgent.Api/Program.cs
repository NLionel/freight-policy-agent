using FreightPolicyAgent.Api;
using FreightPolicyAgent.Api.Telemetry;
using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Usage;
using FreightPolicyAgent.Infrastructure;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

var builder = WebApplication.CreateBuilder(args);

builder.AddFreightTelemetry();
builder.Services.AddProblemDetails();
builder.Services.AddFreightPolicyAgent(builder.Configuration);
builder.Services.AddTmsData(builder.Configuration);
builder.Services.AddFreightAgent();

var app = builder.Build();

app.UseExceptionHandler();

if (!app.Services.GetRequiredService<CostEstimator>().HasPrices)
{
    app.Logger.LogWarning("Model prices are not configured: responses and telemetry will report tokens without a cost");
}

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));

// RAG: answers policy questions with citations to the retrieved sections
app.MapPost("/ask", async (AskRequest request, IPolicyQuestionAnswerer answerer, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > AskRequest.MaxQuestionLength)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["question"] = [$"Required, up to {AskRequest.MaxQuestionLength} characters."],
        });
    }

    var answer = await answerer.AskAsync(request.Question, cancellationToken);
    return Results.Ok(AskResponse.From(answer));
});

// Agent: the model chooses among get_quote, track_shipment and search_policies. Stateless: the client sends the history.
app.MapPost("/chat", async (ChatRequest request, IFreightAgent agent, CancellationToken cancellationToken) =>
{
    var errors = request.Validate();
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var reply = await agent.ChatAsync(request.Message, request.ToTurns(), cancellationToken);
    return Results.Ok(ChatResponse.From(reply));
});

if (app.Environment.IsDevelopment())
{
    // End-to-end check: Semantic Kernel -> Azure OpenAI with an Entra ID token (no keys)
    app.MapGet("/diagnostics/model", async (IChatCompletionService chat, CancellationToken cancellationToken) =>
    {
        ChatMessageContent reply = await chat.GetChatMessageContentAsync(
            "Reply with exactly: SK OK",
            cancellationToken: cancellationToken);

        return TypedResults.Ok(new { reply = reply.Content, model = reply.ModelId });
    });
}

app.Run();
