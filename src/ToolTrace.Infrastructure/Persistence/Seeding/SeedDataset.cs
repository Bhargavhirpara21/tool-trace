namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>Which dataset to seed. The seed command maps no argument to Demo and <c>--perf</c> to Perf.</summary>
public enum SeedDataset
{
    Demo,
    Perf,
}
