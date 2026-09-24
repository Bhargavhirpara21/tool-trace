using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Ensures the three roles and the three demo personas exist and can sign in. Idempotent, and it runs before the
/// domain seed on every seeding pass: the domain rows reference these users through foreign keys.
/// A persona row may already exist as a password-less placeholder (inserted by the UserForeignKeys migration on a
/// database seeded before WP1.3); it is completed here. A persona that already has a password is left alone.
/// </summary>
public sealed class IdentitySeeder(
    RoleManager<IdentityRole> roleManager,
    UserManager<ApplicationUser> userManager,
    ILogger<IdentitySeeder> logger)
{
    public async Task SeedAsync()
    {
        foreach (string role in RoleNames.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roleManager.CreateAsync(new IdentityRole(role)), $"create role {role}");
                logger.LogInformation("Created role {Role}", role);
            }
        }

        foreach (DemoUser demo in DemoUsers.All)
        {
            await EnsureDemoUserAsync(demo);
        }
    }

    private async Task EnsureDemoUserAsync(DemoUser demo)
    {
        ApplicationUser? user = await userManager.FindByIdAsync(demo.Id);
        if (user is null)
        {
            user = new ApplicationUser(demo.Email) { Id = demo.Id, Email = demo.Email, EmailConfirmed = true };
            EnsureSucceeded(await userManager.CreateAsync(user, DemoUsers.Password), $"create {demo.Email}");
            logger.LogInformation("Created demo user {Email}", demo.Email);
        }
        else if (!await userManager.HasPasswordAsync(user))
        {
            EnsureSucceeded(await userManager.AddPasswordAsync(user, DemoUsers.Password), $"set password of {demo.Email}");
            logger.LogInformation("Completed placeholder demo user {Email}", demo.Email);
        }

        if (!await userManager.IsInRoleAsync(user, demo.Role))
        {
            EnsureSucceeded(await userManager.AddToRoleAsync(user, demo.Role), $"add {demo.Email} to {demo.Role}");
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            string errors = string.Join("; ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
            throw new InvalidOperationException($"Identity seeding failed to {operation}: {errors}");
        }
    }
}
