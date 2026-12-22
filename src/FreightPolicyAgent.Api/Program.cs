using FreightPolicyAgent.Infrastructure;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddFreightPolicyAgent(builder.Configuration);
builder.Services.AddTmsData(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));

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
