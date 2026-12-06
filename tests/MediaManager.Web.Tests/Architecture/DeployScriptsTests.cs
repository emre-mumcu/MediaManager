using System.Diagnostics;
using System.Text.RegularExpressions;
using MediaManager.Testing;

namespace MediaManager.Web.Tests.Architecture;

/// <summary>
/// Kurulum betikleri (deploy/, İB 11.4): Windows PowerShell 5.1 ile hatasız ayrıştırılır, Türkçe metinler bozulmasın diye UTF-8 BOM
/// ile kaydedilir ve internete işaret eden adres içermez (ADR-0003). Betiklerin makineyi değiştiren adımları otomatik testte
/// çalıştırılmaz; docs/Installation.md'deki kurulum denetim listesiyle elle doğrulanır.
/// </summary>
public sealed partial class DeployScriptsTests
{
    private static readonly string DeployRoot = Path.Combine(RepositoryRoot.Path, "deploy");

    public static TheoryData<string> Scripts() => new(Directory.GetFiles(DeployRoot, "*.ps1").Select(Path.GetFileName)!);

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Script_is_utf8_with_bom_and_has_no_internet_address(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(DeployRoot, name));

        Assert.True(bytes is [0xEF, 0xBB, 0xBF, ..], $"{name}: UTF-8 BOM yok");
        Assert.DoesNotMatch(Url(), System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Scripts_parse_without_errors_in_windows_powershell()
    {
        var start = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "$n = 0; Get-ChildItem '" + DeployRoot + "' -Filter *.ps1 | ForEach-Object { $e = $null; " +
            "[void][System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$null, [ref]$e); " +
            "$e | ForEach-Object { Write-Output (\"{0}:{1} {2}\" -f $_.Extent.File, $_.Extent.StartLineNumber, $_.Message) }; $n++ }; Write-Output \"parsed=$n\"" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal($"parsed={Directory.GetFiles(DeployRoot, "*.ps1").Length}", output.Trim());
    }

    [GeneratedRegex(@"https?://(?!localhost|\$)", RegexOptions.IgnoreCase)]
    private static partial Regex Url();
}
