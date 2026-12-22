namespace FreightPolicyAgent.Tests;

internal static class TestData
{
    public static string RootPath => Path.Combine(AppContext.BaseDirectory, "data");

    public static string PoliciesPath => Path.Combine(RootPath, "policies");
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
