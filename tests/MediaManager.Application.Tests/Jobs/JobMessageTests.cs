using MediaManager.Application.Jobs;

namespace MediaManager.Application.Tests.Jobs;

/// <summary>Dile bağımsız iş mesajının saklama biçimi (ADR-0031).</summary>
public sealed class JobMessageTests
{
    [Fact]
    public void Format_and_parse_round_trip()
    {
        var message = JobMessage.Of(JobMessageKind.ScanProgress, 1200, 4);

        Assert.Equal("ScanProgress;1200;4", message.Format());
        Assert.Equal(message, JobMessage.Parse(message.Format()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("120 dosya tarandı, 4 yeni")]
    [InlineData("Unknown;1")]
    [InlineData("ScanProgress;bir")]
    [InlineData("99;1")]
    public void Legacy_or_malformed_values_are_ignored(string? stored) =>
        Assert.Null(JobMessage.Parse(stored));

    [Fact]
    public void Arguments_are_culture_invariant()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");

            Assert.Equal("ArtworkCompleted;12000", JobMessage.Of(JobMessageKind.ArtworkCompleted, 12000).Format());
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
