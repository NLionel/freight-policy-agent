using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace FreightPolicyAgent.Api.Telemetry;

/// <summary>
/// Semantic Kernel copies the exception message to the span status, and that message can quote a tool argument.
/// Keeps the error status and the error.type tag, and drops the text.
/// </summary>
public sealed class RedactSpanErrorProcessor : BaseProcessor<Activity>
{
    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Status == ActivityStatusCode.Error && data.StatusDescription is not null)
        {
            data.SetStatus(ActivityStatusCode.Error);
        }
    }
}

/// <summary>Exports the type and stack trace of a logged exception, without its message.</summary>
public sealed class RedactLogExceptionProcessor : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Exception is not { } exception)
        {
            return;
        }

        data.Attributes =
        [
            .. data.Attributes ?? [],
            new("exception.type", exception.GetType().FullName),
            new("exception.stacktrace", exception.StackTrace),
        ];
        data.Exception = null;
    }
}
