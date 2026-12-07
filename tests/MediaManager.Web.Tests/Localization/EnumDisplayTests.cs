using System.Globalization;
using MediaManager.Application.Jobs;
using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Web.Localization;
using MediaManager.Web.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Tests.Localization;

/// <summary>Arayüzde gösterilen her enum değerinin her dilde metni olduğunu ve biçimlerin doğru olduğunu doğrular.</summary>
public sealed class EnumDisplayTests
{
    private static readonly Type[] DisplayedEnums =
    [
        typeof(LibraryKind), typeof(MediaItemKind), typeof(SourceStatus), typeof(JobKind), typeof(JobStatus),
        typeof(MediaStreamType), typeof(HdrFormat), typeof(LibraryError), typeof(JobMessageKind),
        typeof(MediaManager.Application.Setup.SetupError), typeof(MediaManager.Application.Abstractions.AccountError),
        typeof(MediaManager.Application.Storage.DataRootError), typeof(MediaManager.Application.Storage.DataRootContent),
        typeof(MediaManager.Application.Storage.DataRootSource),
    ];

    public static TheoryData<string> Cultures() => ["tr-TR", "en-US", "de-DE"];

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_displayed_enum_value_has_a_text(string culture)
    {
        var localizer = Localizer<EnumText>();
        var missing = new List<string>();

        WithCulture(culture, () =>
        {
            foreach (var type in DisplayedEnums)
            {
                foreach (var name in Enum.GetNames(type))
                {
                    if (localizer[$"{type.Name}.{name}"].ResourceNotFound)
                    {
                        missing.Add($"{type.Name}.{name}");
                    }
                }
            }
        });

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("tr-TR", "12 dosya tarandı, 3 yeni", "Kütüphane adı 1–100 karakter olmalıdır.")]
    [InlineData("en-US", "12 files scanned, 3 new", "The library name must be 1–100 characters long.")]
    [InlineData("de-DE", "12 Dateien durchsucht, 3 neu", "Der Bibliotheksname muss 1–100 Zeichen lang sein.")]
    public void Messages_and_errors_are_formatted_with_their_arguments(string culture, string scan, string nameError)
    {
        var localizer = Localizer<EnumText>();

        WithCulture(culture, () =>
        {
            Assert.Equal(scan, localizer.Display(JobMessage.Of(JobMessageKind.ScanProgress, 12, 3)));
            Assert.Equal(nameError, localizer.Display(LibraryError.NameInvalid));
        });
    }

    [Theory]
    [InlineData("tr-TR", 42, "42 dk")]
    [InlineData("tr-TR", 108, "1 sa 48 dk")]
    [InlineData("en-US", 108, "1 h 48 min")]
    [InlineData("de-DE", 60, "1 Std. 0 Min.")]
    [InlineData("tr-TR", 0.2, "1 dk")]
    public void Human_duration_uses_localized_units(string culture, double minutes, string expected)
    {
        var localizer = Localizer<UiText>();

        WithCulture(culture, () => Assert.Equal(expected, DurationText.Human(localizer, TimeSpan.FromMinutes(minutes))));
    }

    private static IStringLocalizer<T> Localizer<T>() =>
        new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider().GetRequiredService<IStringLocalizer<T>>();

    private static void WithCulture(string culture, Action action)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            action();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }
}
