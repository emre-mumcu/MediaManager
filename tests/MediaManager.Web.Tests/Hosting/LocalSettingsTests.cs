using MediaManager.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace MediaManager.Web.Tests.Hosting;

public sealed class LocalSettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("mm-localsettings-").FullName;

    [Fact]
    public void Local_file_overrides_appsettings_but_not_command_line()
    {
        var localFile = Path.Combine(_directory, MediaManager.Infrastructure.Configuration.LocalSettingsFile.FileName);
        File.WriteAllText(localFile, """{ "A": "local", "B": "local" }""");

        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["A"] = "base", ["B"] = "base" });
        configuration.AddCommandLine(["--B=cli"]);

        LocalSettings.Insert(configuration, localFile);

        Assert.Equal("local", configuration["A"]);
        Assert.Equal("cli", configuration["B"]);
    }

    [Fact]
    public void Missing_local_file_is_optional()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["A"] = "base" });

        LocalSettings.Insert(configuration, Path.Combine(_directory, "yok.json"));

        Assert.Equal("base", configuration["A"]);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
