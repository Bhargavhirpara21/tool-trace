using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Ui;

namespace ToolTrace.UnitTests.Ui;

/// <summary>
/// The keys behind the sign-in cookies. Whoever cannot read the old ones signs everybody out, so they have to survive a
/// restart, an update into a new folder and a new container.
/// </summary>
public sealed class KeyStorageTests : IDisposable
{
    private readonly DirectoryInfo _server = Directory.CreateTempSubdirectory("tooltrace-keys-");

    private string Keys => Path.Combine(_server.FullName, "data", "keys");

    public void Dispose() => _server.Delete(recursive: true);

    [Fact]
    public void A_new_version_in_another_folder_reads_what_the_old_one_protected()
    {
        string cookie = Installed("version-1", Keys).Protect("max");

        Assert.Equal("max", Installed("version-2", Keys).Unprotect(cookie));
    }

    [Fact]
    public void Without_the_same_keys_nothing_is_readable()
    {
        string cookie = Installed("version-1", Keys).Protect("max");

        Assert.Throws<CryptographicException>(() => Installed("version-1", Keys + "-of-another-installation").Unprotect(cookie));
    }

    [Fact]
    public void Windows_encrypts_the_keys_for_the_account_that_runs_the_application()
    {
        Installed("version-1", Keys).Protect("max");

        string key = File.ReadAllText(Assert.Single(Directory.GetFiles(Keys)));
        Assert.Equal(OperatingSystem.IsWindows(), key.Contains("DpapiXmlDecryptor", StringComparison.Ordinal));
        Assert.Equal(!OperatingSystem.IsWindows(), key.Contains("<masterKey", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_a_setting_the_place_is_the_usual_one_and_the_name_is_still_ours(string? folder)
    {
        using ServiceProvider services = new ServiceCollection()
            .AddKeyStorage(Settings(folder)).AddLogging().BuildServiceProvider();

        Assert.Equal(ValidateOptionsResult.Success, new KeyStorageOptionsValidator().Validate(null, new() { KeysFolder = folder }));
        Assert.Equal("ToolTrace", services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }

    [Fact]
    public void The_folder_is_created_and_tried_out_and_nothing_stays_behind()
    {
        Assert.True(Check(Keys).Succeeded);

        Assert.Empty(new DirectoryInfo(Keys).GetFileSystemInfos());
    }

    [Theory]
    [InlineData("keys")]
    [InlineData("./keys")]
    [InlineData("../keys")]
    public void A_relative_path_is_refused(string folder)
    {
        ValidateOptionsResult result = Check(folder);

        Assert.Contains($"DataProtection:KeysFolder is '{folder}', but it has to be a full path", result.FailureMessage,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_refused_with_the_reason()
    {
        // The same answer as for missing rights, on every system: a file is in the way.
        string file = Path.Combine(_server.FullName, "file");
        File.WriteAllText(file, "");

        ValidateOptionsResult result = Check(Path.Combine(file, "keys"));

        Assert.Contains("the application cannot write there: ", result.FailureMessage, StringComparison.Ordinal);
    }

    private static ValidateOptionsResult Check(string folder) =>
        new KeyStorageOptionsValidator().Validate(null, new KeyStorageOptions { KeysFolder = folder });

    /// <summary>What protects the cookies of an application that is installed in a folder of its own.</summary>
    private IDataProtector Installed(string folder, string keys)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _server.CreateSubdirectory(folder).FullName,
        });
        builder.Logging.ClearProviders();
        builder.Services.AddKeyStorage(Settings(keys));
        return builder.Build().Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("cookie");
    }

    private static IConfiguration Settings(string? keysFolder) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeysFolder"] = keysFolder })
        .Build();
}
