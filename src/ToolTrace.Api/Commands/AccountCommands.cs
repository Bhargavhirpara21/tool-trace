using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Users;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Commands;

/// <summary>What the process answers to whoever started it.</summary>
public static class ExitCodes
{
    public const int Done = 0;

    /// <summary>The web application cannot start: its configuration or its database is not ready.</summary>
    public const int CannotStart = 1;

    public const int InvalidArguments = 2;

    /// <summary>The demo data is refused outside Development and Demo.</summary>
    public const int SeedRefused = 3;

    /// <summary>A command could not do its work, and said why; nothing was changed for the account.</summary>
    public const int NotDone = 4;
}

/// <summary>
/// The two things nobody can do in the application itself: create the first administrator of a new installation, and let
/// somebody in again when no administrator can. Whoever may run a command on the server may do this; the change log
/// names the system as the one who did it.
/// </summary>
/// <remarks>
/// Both make a start password and print it once, on the standard output and not through the logger. It opens nothing but
/// the form that replaces it, so a copy in the output of a container is worthless after the first sign-in.
/// </remarks>
public static class AccountCommands
{
    /// <summary>The first administrator's address, for installations that run the command unattended.</summary>
    public const string AdminEmailKey = "Setup:AdminEmail";

    /// <summary>
    /// Brings the database up to date and makes sure that an active administrator exists. Safe to run at every
    /// deployment: where there is one already, no account is touched.
    /// </summary>
    public static async Task<int> SetUpAsync(
        this IServiceProvider services, SetupCommand command, TextWriter output, TextWriter errors, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        await services.MigrateDatabaseAsync(logger, cancellationToken);

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
        if (await db.HasActiveAdminAsync(besides: null, cancellationToken))
        {
            await output.WriteLineAsync("The database is up to date and has an administrator. Nothing else to do.");
            return ExitCodes.Done;
        }

        string? email = command.AdminEmail ?? scope.ServiceProvider.GetRequiredService<IConfiguration>()[AdminEmailKey];
        if (string.IsNullOrWhiteSpace(email))
        {
            await errors.WriteLineAsync("The database is up to date, but it has no administrator yet. Run the command " +
                $"again with '{CommandLine.AdminEmailOption} <address>', or set {AdminEmailKey}.");
            return ExitCodes.NotDone;
        }

        CreateUserRequest request = new(email.Trim(), RoleNames.Admin);
        ValidationResult valid = await scope.ServiceProvider.GetRequiredService<IValidator<CreateUserRequest>>()
            .ValidateAsync(request, cancellationToken);
        if (!valid.IsValid)
        {
            await errors.WriteLineAsync($"'{email}': {string.Join(" ", valid.Errors.Select(error => error.ErrorMessage))}");
            return ExitCodes.InvalidArguments;
        }

        return await RunAsSystemAsync(errors, async () =>
        {
            StartPasswordResponse created = await scope.ServiceProvider
                .GetRequiredService<IHandler<CreateUserRequest, StartPasswordResponse>>()
                .HandleAsync(request, cancellationToken);
            await PrintAsync(output, "The database is up to date and the first administrator is created.", created);
        });
    }

    /// <summary>Gives any account a new start password, for example the only administrator's after they forgot theirs.</summary>
    public static async Task<int> ResetPasswordAsync(
        this IServiceProvider services, ResetPasswordCommand command, TextWriter output, TextWriter errors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        ApplicationUser? user = await scope.ServiceProvider.GetRequiredService<ToolTraceUserManager>()
            .FindByEmailAsync(command.Email.Trim());
        if (user is null || user.Id == WellKnownUserIds.System)
        {
            await errors.WriteLineAsync($"There is no account with the e-mail address '{command.Email}'.");
            return ExitCodes.NotDone;
        }

        return await RunAsSystemAsync(errors, async () =>
        {
            StartPasswordResponse reset = await scope.ServiceProvider
                .GetRequiredService<IHandler<ResetUserPasswordCommand, StartPasswordResponse?>>()
                .HandleAsync(new ResetUserPasswordCommand(Guid.Parse(user.Id)), cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The account is gone.");
            await PrintAsync(output, "The account has a new start password.", reset);
            if (reset.User.Status == AccountStatus.Deactivated)
            {
                await output.WriteLineAsync("Note: the account is deactivated. An administrator has to activate it again.");
            }
        });
    }

    private static async Task<int> RunAsSystemAsync(TextWriter errors, Func<Task> action)
    {
        using IDisposable actor = ActorOverride.ActAs(WellKnownUserIds.System);
        try
        {
            await action();
            return ExitCodes.Done;
        }
        catch (DomainRuleViolationException violation)
        {
            await errors.WriteLineAsync(violation.Message);
            return ExitCodes.NotDone;
        }
    }

    private static Task PrintAsync(TextWriter output, string what, StartPasswordResponse account) =>
        output.WriteLineAsync(
            $"""
            {what}

              E-mail:         {account.User.Email}
              Start password: {account.StartPassword}

            Sign in with it; the first page asks for a password of your own. It is not shown again.
            """);
}
