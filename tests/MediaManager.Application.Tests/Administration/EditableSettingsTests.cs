using MediaManager.Application.Settings;

namespace MediaManager.Application.Tests.Administration;

/// <summary>Sunucu ayarları doğrulaması (İB 10.2).</summary>
public sealed class EditableSettingsTests
{
    private static readonly EditableSettings Valid = new(5, 90, 2, 6, 2, EncoderChoice.Auto, 5, 60, 30, true);

    [Fact]
    public void Defaults_are_valid() => Assert.Empty(Valid.Validate());

    [Theory]
    [InlineData("Settings.Error.Thresholds", 0, 90, 2, 6, 2, 5, 60, 30)]
    [InlineData("Settings.Error.Thresholds", 90, 90, 2, 6, 2, 5, 60, 30)]
    [InlineData("Settings.Error.Thresholds", 5, 101, 2, 6, 2, 5, 60, 30)]
    [InlineData("Settings.Error.MaxTranscodes", 5, 90, 0, 6, 2, 5, 60, 30)]
    [InlineData("Settings.Error.MaxSessions", 5, 90, 4, 3, 2, 5, 60, 30)]
    [InlineData("Settings.Error.MaxSessionsPerUser", 5, 90, 2, 6, 7, 5, 60, 30)]
    [InlineData("Settings.Error.FreeDisk", 5, 90, 2, 6, 2, -1, 60, 30)]
    [InlineData("Settings.Error.FrameSeconds", 5, 90, 2, 6, 2, 5, 4000, 30)]
    [InlineData("Settings.Error.Retention", 5, 90, 2, 6, 2, 5, 60, 0)]
    public void Invalid_values_are_reported(
        string error, double resume, double completed, int transcodes, int sessions, int perUser, double disk, int frame, int retention)
    {
        var settings = new EditableSettings(resume, completed, transcodes, sessions, perUser, EncoderChoice.Auto, disk, frame, retention, true);

        Assert.Equal([error], settings.Validate());
    }
}
