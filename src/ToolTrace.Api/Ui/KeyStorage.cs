using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace ToolTrace.Api.Ui;

/// <summary>Section <c>DataProtection</c>: where the keys are kept that protect the sign-in cookies and the forms.</summary>
public sealed class KeyStorageOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>
    /// The full path of a folder that outlives the application. Without it ASP.NET Core keeps the keys in the profile of
    /// the account that runs the application. A container has no such place: with each new one everybody is signed out.
    /// </summary>
    public string? KeysFolder { get; set; }
}

/// <summary>
/// Tries the folder out before the application starts. ASP.NET Core only logs an error when it cannot save a key; every
/// page with a form would then answer 500.
/// </summary>
public sealed class KeyStorageOptionsValidator : IValidateOptions<KeyStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, KeyStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.KeysFolder))
        {
            return ValidateOptionsResult.Success;
        }

        // A relative path would lead into the folder of the application, which an update replaces, or somewhere unknown.
        if (!Path.IsPathFullyQualified(options.KeysFolder))
        {
            return ValidateOptionsResult.Fail(
                $"DataProtection:KeysFolder is '{options.KeysFolder}', but it has to be a full path outside the application's " +
                @"own folder, for example C:\ProgramData\ToolTrace\keys or /var/lib/tooltrace/keys.");
        }

        try
        {
            Directory.CreateDirectory(options.KeysFolder);
            using FileStream probe = new(Path.Combine(options.KeysFolder, $"{Guid.NewGuid():N}.tmp"), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
            return ValidateOptionsResult.Success;
        }
        catch (Exception exception)
        {
            return ValidateOptionsResult.Fail(
                $"DataProtection:KeysFolder is '{options.KeysFolder}', but the application cannot write there: {exception.Message} " +
                "The account that runs the application needs to be allowed to change that folder.");
        }
    }
}

public static class KeyStorage
{
    /// <summary>
    /// The name the keys are used under. Without one, ASP.NET Core takes the folder the application runs in, so that a
    /// new version in a new folder could not read the cookies of the version before it.
    /// </summary>
    public const string ApplicationName = "ToolTrace";

    /// <summary>Keeps people signed in when the application restarts, is updated or moves.</summary>
    public static IServiceCollection AddKeyStorage(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(KeyStorageOptions.SectionName);
        services.AddOptions<KeyStorageOptions>().Bind(section);
        services.AddSingleton<IValidateOptions<KeyStorageOptions>, KeyStorageOptionsValidator>();

        IDataProtectionBuilder keys = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (section[nameof(KeyStorageOptions.KeysFolder)] is { } folder && !string.IsNullOrWhiteSpace(folder))
        {
            keys.PersistKeysToFileSystem(new DirectoryInfo(folder));

            // In a folder of our own choice the keys are plain text, unless they are encrypted explicitly. Windows does it
            // for the account that runs the application. Linux has nothing like it: there the folder has to be private.
            if (OperatingSystem.IsWindows())
            {
                keys.ProtectKeysWithDpapi();
            }
        }

        return services;
    }
}
