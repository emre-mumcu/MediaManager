using System.Globalization;
using MediaManager.Web.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace MediaManager.Web.Tests.Logging;

/// <summary>Risks.md S14: hassas veriler loglara düz metin olarak yazılmaz.</summary>
public sealed class SensitivePropertyMaskerTests
{
    [Theory]
    [InlineData("Password")]
    [InlineData("NewPassword")]
    [InlineData("AuthenticatorKey")]
    [InlineData("RecoveryCodes")]
    [InlineData("AccessToken")]
    [InlineData("ApiKey")]
    [InlineData("Cookie")]
    public void Scalar_properties_with_sensitive_names_are_masked(string propertyName)
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Değer {" + propertyName + "}", "gizli-değer-123");

        var rendered = sink.Single().RenderMessage(CultureInfo.InvariantCulture);
        Assert.DoesNotContain("gizli-değer-123", rendered, StringComparison.Ordinal);
        Assert.Contains(SensitivePropertyMasker.MaskText, rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Nested_properties_of_destructured_objects_are_masked()
    {
        var (logger, sink) = CreateLogger();
        var request = new { UserName = "emre", Password = "gizli-parola", TwoFactor = new { RecoveryCode = "ABCD-EFGH" } };

        logger.Information("Giriş isteği {@Request}", request);

        var rendered = sink.Single().RenderMessage(CultureInfo.InvariantCulture);
        Assert.Contains("emre", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("gizli-parola", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCD-EFGH", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Dictionary_entries_with_sensitive_keys_are_masked()
    {
        var (logger, sink) = CreateLogger();
        var headers = new Dictionary<string, string> { ["Accept"] = "text/html", ["Authorization"] = "Bearer xyz" };

        logger.Information("Başlıklar {@Headers}", headers);

        var rendered = sink.Single().RenderMessage(CultureInfo.InvariantCulture);
        Assert.Contains("text/html", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer xyz", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Ordinary_properties_are_left_untouched()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Kütüphane {LibraryName} tarandı: {FileCount} dosya", "Filmler", 42);

        var rendered = sink.Single().RenderMessage(CultureInfo.InvariantCulture);
        Assert.Equal("Kütüphane \"Filmler\" tarandı: 42 dosya", rendered);
    }

    private static (ILogger Logger, CollectingSink Sink) CreateLogger()
    {
        var sink = new CollectingSink();
        var logger = new LoggerConfiguration()
            .Enrich.With<SensitivePropertyMasker>()
            .WriteTo.Sink(sink)
            .CreateLogger();
        return (logger, sink);
    }

    private sealed class CollectingSink : List<LogEvent>, ILogEventSink
    {
        public void Emit(LogEvent logEvent) => Add(logEvent);
    }
}
