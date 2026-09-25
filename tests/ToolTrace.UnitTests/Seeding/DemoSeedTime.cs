namespace ToolTrace.UnitTests.Seeding;

/// <summary>The moment the seed tests pretend to run at; the datasets are anchored on its UTC date.</summary>
internal static class DemoSeedTime
{
    public static readonly DateTime Utc = new(2026, 9, 25, 10, 30, 0, DateTimeKind.Utc);
}
