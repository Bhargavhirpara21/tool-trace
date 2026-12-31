using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Components;
using ToolTrace.Infrastructure.Auditing;

namespace ToolTrace.Api.Ui;

/// <summary>The Blazor pages of the application (ADR-005): services, cookie sign-in and the page routes.</summary>
public static class UiSetup
{
    /// <summary>Picks the bearer token for <c>/api</c> and the cookie for everything else.</summary>
    public const string SchemeSelector = "ApiOrBrowser";

    /// <summary>
    /// How often an open page and a sign-in cookie are checked against the account. Short, so someone whose account was
    /// deactivated is led to the sign-in page within a minute; it costs one small query per open page.
    /// </summary>
    public static readonly TimeSpan SessionCheckInterval = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddToolTraceUi(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        // A circuit gets the data its page was prerendered with ([PersistentState]) back from the browser in one message.
        // The orders board alone passes SignalR's 32 KB default on a real data set: the connection then closes and the
        // page never responds. 1 MB leaves room for the largest page, 90 cards with two 1000-character texts each.
        services.AddRazorComponents()
            .AddInteractiveServerComponents()
            .AddHubOptions(options => options.MaximumReceiveMessageSize = 1024 * 1024);
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, RevalidatingIdentityStateProvider>();

        // The sign-in cookie is https only, except on a developer's machine: a browser that reaches the app over plain
        // http drops it (localhost excepted). Behind a proxy that ends TLS, set
        // ASPNETCORE_FORWARDEDHEADERS_ENABLED=true so that the app sees https and the caller's address.
        CookieSecurePolicy secure = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        services.AddAuthentication()
            .AddPolicyScheme(SchemeSelector, "Bearer for /api, cookie for pages", options =>
                options.ForwardDefaultSelector = context => context.Request.Path.StartsWithSegments("/api")
                    ? JwtBearerDefaults.AuthenticationScheme
                    : IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.Name = "ToolTrace.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = secure;
                options.LoginPath = "/login";
                options.AccessDeniedPath = "/access-denied";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;

                // Re-checks the security stamp, so a new password, another role or a deactivation ends the session.
                options.Events.OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync;
            });
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = SessionCheckInterval);
        services.AddKeyStorage(configuration);

        // AddApiAuthentication made the bearer scheme the default; with a UI the path decides instead.
        services.Configure<AuthenticationOptions>(options => options.DefaultScheme = SchemeSelector);

        // The cookie's principal uses the token's claim names, so GetUserId, GetRoles and the audit actor work for both.
        services.Configure<IdentityOptions>(options =>
        {
            options.ClaimsIdentity.UserIdClaimType = HttpContextCurrentUser.SubjectClaimType;
            options.ClaimsIdentity.RoleClaimType = AuthenticationSetup.RoleClaimType;
        });

        // SameAsRequest, not Always: with Always the antiforgery service throws on a plain http request, so every page
        // with a form answered 500 wherever https ended before the application.
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "ToolTrace.Antiforgery";
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

        services.AddScoped<UiDispatcher>();
        services.AddScoped<ToastService>();

        return services;
    }

    /// <summary>The page routes, their assets, downloads and the sign-in form posts. Call after the authorization middleware.</summary>
    public static WebApplication MapToolTraceUi(this WebApplication app)
    {
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapAccountEndpoints();
        app.MapDownloadEndpoints();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

        return app;
    }
}
