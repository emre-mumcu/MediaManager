using MediaManager.Application.Audit;
using MediaManager.Application.Backup;
using MediaManager.Application.Storage;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Storage;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Veri klasörü seçimi (ADR-0037): kurulum sihirbazının ilk adımı ve depolama sayfası. Test fabrikası kökü yapılandırmadan verdiği
/// için kilitlidir; seçimi sınayan testler kilitsiz bir <see cref="DataRootLocation"/> ve sahte yeniden başlatıcı kullanır.
/// </summary>
public sealed class DataRootPageTests
{
    private const string LanAddress = "192.168.1.20";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Configured_root_is_shown_but_cannot_be_changed()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/setup", Ct);

        Assert.Contains(factory.DataRoot, html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("yapılandırmada (MediaManager:Storage:DataRoot) belirlendiği", html, StringComparison.Ordinal);
        Assert.DoesNotContain("value=\"setup-data-root\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Setup_browses_server_folders_and_switches_to_the_chosen_folder()
    {
        using var other = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(other.Path, "Arşiv"));
        var restarter = new RecordingRestarter();
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        var location = Unlocked(factory);
        factory.WithServices(services => services.AddSingleton(location).AddSingleton<IApplicationRestarter>(restarter));
        using var client = factory.CreateClient();

        var browse = await client.GetStringAsync($"/setup?folder={Uri.EscapeDataString(other.Path)}", Ct);
        Assert.Contains("value=\"setup-data-root\"", browse, StringComparison.Ordinal);
        Assert.Contains("Arşiv", browse, StringComparison.Ordinal);
        Assert.Contains("Sürücüler", browse, StringComparison.Ordinal);

        // Başka bilgisayardan gönderilen seçim uygulanmaz.
        using (var lan = factory.CreateClient())
        {
            lan.DefaultRequestHeaders.Add(MediaManagerWebFactory.RemoteAddressHeader, LanAddress);
            using var forbidden = await lan.PostAsync("/setup", new FormUrlEncodedContent(RootFields(Path.Combine(other.Path, "Veri"))), Ct);
            Assert.False(File.Exists(location.LocationFile));
        }

        var foreign = Path.Combine(other.Path, "Dolu");
        Directory.CreateDirectory(foreign);
        await File.WriteAllTextAsync(Path.Combine(foreign, "not.txt"), "x", Ct);
        using (var rejected = await HtmlForms.SubmitAsync(client, "/setup", "setup-data-root", RootFields(foreign), Ct))
        {
            Assert.Contains("Klasörde başka dosyalar var", await rejected.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        var target = Path.Combine(other.Path, "Veri");
        using var response = await HtmlForms.SubmitAsync(client, "/setup", "setup-data-root", RootFields(target), Ct);

        Assert.Contains("Uygulama yeniden başlatılıyor", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(target, DataRootLocationFile.Read(location.LocationFile).Selected);
        Assert.True(Directory.Exists(target));
        await restarter.Restarted.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(factory.Services.GetRequiredService<IMaintenanceMode>().IsActive);
    }

    [Fact]
    public async Task Only_super_admin_changes_the_root_after_confirming_and_the_change_is_audited()
    {
        using var other = new TemporaryDirectory();
        var restarter = new RecordingRestarter();
        using var factory = new MediaManagerWebFactory();
        var location = Unlocked(factory);
        factory.WithServices(services => services.AddSingleton(location).AddSingleton<IApplicationRestarter>(restarter));
        using var client = factory.CreateClient();
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);

        using (var request = new HttpRequestMessage(HttpMethod.Get, "/admin/storage"))
        {
            request.Headers.Add(MediaManagerWebFactory.UserHeader, admin.ToString());
            using var adminPage = await client.SendAsync(request, Ct);
            var html = await adminPage.Content.ReadAsStringAsync(Ct);
            Assert.Contains("yalnızca SuperAdmin değiştirebilir", html, StringComparison.Ordinal);
            Assert.DoesNotContain("value=\"data-root\"", html, StringComparison.Ordinal);
        }

        var target = Path.Combine(other.Path, "Veri");
        using (var unconfirmed = await HtmlForms.SubmitAsync(client, "/admin/storage", "data-root", AdminFields(target, confirmed: false), Ct))
        {
            Assert.Contains("Verilerin taşınmayacağını onaylayın", await unconfirmed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
            Assert.False(File.Exists(location.LocationFile));
        }

        using var response = await HtmlForms.SubmitAsync(client, "/admin/storage", "data-root", AdminFields(target, confirmed: true), Ct);

        Assert.Contains("Uygulama yeniden başlatılıyor", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(target, DataRootLocationFile.Read(location.LocationFile).Selected);
        await restarter.Restarted.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var audit = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog.SingleAsync(a => a.Action == AuditActions.DataRootChanged, Ct);
        Assert.Equal(factory.TestUserId, audit.UserId);
    }

    /// <summary>Kilitsiz konum: kullanılan kök fabrikanın kökü, varsayılan kök ve seçim dosyası ayrı bir geçici klasörde.</summary>
    private static DataRootLocation Unlocked(MediaManagerWebFactory factory)
    {
        var defaultRoot = Path.Combine(factory.DataRoot, "varsayilan-kok");
        return new DataRootLocation(factory.DataRoot, defaultRoot, Path.Combine(defaultRoot, DataRootLocationFile.FileName), DataRootSource.Default);
    }

    private static Dictionary<string, string> RootFields(string path) => new() { ["RootForm.Path"] = path, ["_handler"] = "setup-data-root" };

    private static Dictionary<string, string> AdminFields(string path, bool confirmed) => confirmed
        ? new() { ["RootForm.Path"] = path, ["RootForm.Confirmed"] = "true" }
        : new() { ["RootForm.Path"] = path };

    private sealed class RecordingRestarter : IApplicationRestarter
    {
        public TaskCompletionSource Restarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Restart() => Restarted.TrySetResult();
    }
}
