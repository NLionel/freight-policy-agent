// Auto function invocation filters may be flagged as experimental depending on the Semantic Kernel version
#pragma warning disable SKEXP0001

using System.Diagnostics;
using FreightPolicyAgent.Core.Agent;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace FreightPolicyAgent.Infrastructure.Agent;

/// <summary>
/// Runs around every tool call that Semantic Kernel makes on the model's behalf:
/// records name, arguments and duration, and stops the loop when the agent uses too many model round trips.
/// </summary>
public sealed class ToolCallFilter(AgentTurnTrace trace, int maxModelRequests, ILogger logger) : IAutoFunctionInvocationFilter
{
    public async Task OnAutoFunctionInvocationAsync(
        AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        // The index starts at 0, so this is the last allowed request. The model still wants a tool, and reading
        // its result would take one more request.
        if (context.RequestSequenceIndex >= maxModelRequests - 1)
        {
            // Guardrail against loops and runaway cost: do not run the tool and end the turn
            trace.MarkStepLimitReached();
            context.Terminate = true;
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            // Type only: the message can quote the arguments, which come from the customer.
            // Semantic Kernel reports the failure to the model, which can correct itself.
            logger.LogWarning("Tool {Tool} failed: {ErrorType}", context.Function.Name, ex.GetType().Name);
            throw;
        }

        stopwatch.Stop();

        var arguments = context.Arguments is null
            ? string.Empty
            : string.Join(", ", context.Arguments.Select(a => $"{a.Key}={Format(a.Value)}"));

        trace.AddToolCall(new ToolCallRecord(context.Function.Name, arguments, stopwatch.ElapsedMilliseconds));
    }

    private static string Format(object? value) => value switch
    {
        null => "null",
        string text => text,
        System.Collections.IEnumerable items => $"[{string.Join(", ", items.Cast<object?>())}]",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
    };
}
