using System.Net;
using System.Text.Json;
using MediaManager.Testing;
using MediaManager.Web.Logging;
using MediaManager.Web.Tests.Infrastructure;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Uygulamanın tamamını bellekte başlatan uçtan uca testler (Phase 2 kabul kriterleri).</summary>
public sealed class StartupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Startup_creates_isolated_data_directories_and_database()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        await client.GetAsync("/health", Ct);

        foreach (var directory in new[] { "Data", "Cache", "Uploads", "Transcoding", "Backups", "Logs" })
        {
            Assert.True(Directory.Exists(Path.Combine(factory.DataRoot, directory)), $"Dizin yok: {directory}");
        }

        Assert.True(File.Exists(Path.Combine(factory.DataRoot, "Data", "mediamanager.db")));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(factory.DataRoot, "Data", "keys")));
    }

    [Fact]
    public async Task Health_reports_every_check_and_healthy_database()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", Ct);

        // FFmpeg/NVENC makineye göre değişir: Healthy/Degraded → 200, Unhealthy → 503.
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable });
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var checks = json.RootElement.GetProperty("checks");
        Assert.Equal(["database", "disk", "ffmpeg", "nvenc"], checks.EnumerateObject().Select(check => check.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Healthy", checks.GetProperty("database").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Missing_ffmpeg_is_reported_but_application_keeps_serving()
    {
        using var emptyFfmpegDirectory = new TemporaryDirectory();
        using var factory = new MediaManagerWebFactory().WithSetting("MediaManager:FFmpeg:Directory", emptyFfmpegDirectory.Path);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("checks").GetProperty("ffmpeg").GetProperty("status").GetString());
        Assert.Equal("Healthy", json.RootElement.GetProperty("checks").GetProperty("database").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("203.0.113.9", HttpStatusCode.Forbidden)]
    [InlineData("2001:db8::1", HttpStatusCode.Forbidden)]
    [InlineData("192.168.1.30", HttpStatusCode.NotFound)]
    [InlineData("127.0.0.1", HttpStatusCode.NotFound)]
    public async Task Local_network_restriction_applies_end_to_end(string remoteAddress, HttpStatusCode expected)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/olmayan-sayfa");
        request.Headers.Add(MediaManagerWebFactory.RemoteAddressHeader, remoteAddress);

        var response = await client.SendAsync(request, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Every_response_carries_a_correlation_id()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/olmayan-sayfa", Ct);

        Assert.True(response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out var values));
        Assert.Equal(32, Assert.Single(values).Length);
    }
}
