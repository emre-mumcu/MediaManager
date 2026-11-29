using System.Text.Json.Nodes;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Testing;

namespace MediaManager.Infrastructure.Tests.Configuration;

/// <summary><c>appsettings.Local.json</c> yazımı (İB 5.2): diğer ayarlar korunur, yazım atomiktir.</summary>
public sealed class LocalSettingsFileTests
{
    private const string Key = "MediaManager:FFmpeg:Directory";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creates_nested_value_in_a_new_file()
    {
        using var directory = new TemporaryDirectory("mm-local-");
        var file = directory.Combine(LocalSettingsFile.FileName);

        await LocalSettingsFile.SetAsync(file, Key, @"C:\FFmpeg\bin", Ct);

        var json = JsonNode.Parse(await File.ReadAllTextAsync(file, Ct))!;
        Assert.Equal(@"C:\FFmpeg\bin", (string?)json["MediaManager"]!["FFmpeg"]!["Directory"]);
        Assert.False(File.Exists(file + ".tmp"));
    }

    [Fact]
    public async Task Keeps_other_settings_and_removes_the_key_for_null()
    {
        using var directory = new TemporaryDirectory("mm-local-");
        var file = directory.Combine(LocalSettingsFile.FileName);
        await File.WriteAllTextAsync(file, """
            {
              // yorumlar korunmaz ama okunabilir
              "MediaManager": { "Network": { "Port": 12977 }, "FFmpeg": { "Directory": "D:\\Eski" } }
            }
            """, Ct);

        await LocalSettingsFile.SetAsync(file, Key, null, Ct);

        var json = JsonNode.Parse(await File.ReadAllTextAsync(file, Ct))!;
        Assert.Equal(12977, (int?)json["MediaManager"]!["Network"]!["Port"]);
        Assert.Null(json["MediaManager"]!["FFmpeg"]!["Directory"]);
    }
}
