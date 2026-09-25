using Microsoft.Extensions.Hosting;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// ADR-006: the environments in which the application may create, migrate and seed its own database. The demo dataset
/// contains accounts with a published password (admin included), so it must never reach any other environment, neither
/// through startup seeding nor through the explicit <c>seed</c> command. An allow-list: an unknown or misspelt
/// environment name is refused.
/// </summary>
public static class SeedEnvironments
{
    /// <summary>The public demo environment (ADR-006), next to <see cref="Environments.Development"/>.</summary>
    public const string Demo = "Demo";

    /// <summary>Whether <paramref name="environment"/> may migrate and seed its own database (names compare case-insensitively).</summary>
    public static bool AllowsSeeding(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return environment.IsDevelopment() || environment.IsEnvironment(Demo);
    }

    /// <summary>The error the <c>seed</c> command prints when it refuses to run in <paramref name="environmentName"/>.</summary>
    public static string RefusalMessage(string environmentName) =>
        $"The seed command only runs in the {Environments.Development} or {Demo} environment, not in " +
        $"'{environmentName}': the demo dataset contains accounts with a published password. Nothing was written. " +
        $"Pass --environment {Demo} (or {Environments.Development}) to seed a demo database.";
}
