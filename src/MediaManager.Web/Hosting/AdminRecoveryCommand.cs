using System.Security.Principal;
using MediaManager.Application.Accounts;
using MediaManager.Infrastructure;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Hosting;

/// <summary>
/// <c>MediaManager.exe reset-admin --user &lt;ad&gt; | --list</c> (P0 §5, Architecture §5.7). Web host'u başlatmaz: yalnızca
/// yapılandırma, veritabanı, Data Protection ve Identity içeren minimal bir host kurar, işi yapar ve çıkış koduyla döner.
/// <list type="bullet">
/// <item>Windows yönetici yetkisi yoksa çıkış kodu <see cref="NotElevatedExitCode"/>.</item>
/// <item>Veritabanı yoksa veya şeması eskiyse hiçbir şey değiştirmez (migration'ı sunucu uygular).</item>
/// <item>Sunucu çalışırken de kullanılabilir (WAL + <c>busy_timeout</c>).</item>
/// </list>
/// Komutun ağ üzerinden bir karşılığı yoktur (CLAUDE.md §5).
/// </summary>
internal static class AdminRecoveryCommand
{
    public const string Name = "reset-admin";
    public const int SucceededExitCode = 0;
    public const int FailedExitCode = 1;
    public const int NotElevatedExitCode = 2;

    private const string ListOption = "--list";
    private const string UserOption = "--user";

    /// <param name="args">Komut adından sonraki argümanlar. <c>--Anahtar=Değer</c> biçimindekiler yapılandırmaya gider.</param>
    /// <param name="isElevated">Windows yönetici yetkisi denetimi (testlerde değiştirilir).</param>
    /// <param name="output">Konsol çıktısı.</param>
    public static async Task<int> RunAsync(string[] args, Func<bool> isElevated, TextWriter output)
    {
        var options = Parse(args);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = options.ConfigurationArgs,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Logging.ClearProviders();
        var paths = builder.AddMediaManagerPaths();
        builder.Services.AddMediaManagerAccountStore(paths);
        builder.Services.AddScoped<DatabaseMigrator>();
        builder.Services.AddScoped<AdminRecoveryService>();
        builder.Services.AddLocalization();

        using var host = builder.Build();
        var text = host.Services.GetRequiredService<IStringLocalizer<CliText>>();

        if (!options.IsValid)
        {
            await output.WriteLineAsync(text["Usage", Path.GetFileName(Environment.ProcessPath) ?? Name]);
            return FailedExitCode;
        }

        if (!isElevated())
        {
            await output.WriteLineAsync(text["NotElevated"]);
            return NotElevatedExitCode;
        }

        await output.WriteLineAsync(text["DataRoot", paths.Root]);
        await using var scope = host.Services.CreateAsyncScope();
        if (!await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().IsCurrentAsync(CancellationToken.None))
        {
            await output.WriteLineAsync(text["DatabaseNotReady"]);
            return FailedExitCode;
        }

        var recovery = scope.ServiceProvider.GetRequiredService<AdminRecoveryService>();
        if (options.List)
        {
            var names = await recovery.ListSuperAdminsAsync(CancellationToken.None);
            await output.WriteLineAsync(names.Count == 0 ? text["ListEmpty"] : text["ListHeader"]);
            foreach (var name in names)
            {
                await output.WriteLineAsync("  " + name);
            }

            return SucceededExitCode;
        }

        var result = await recovery.ResetAsync(options.UserName!, CancellationToken.None);
        switch (result.Status)
        {
            case AdminRecoveryStatus.Succeeded:
                await output.WriteLineAsync(text["Succeeded", options.UserName!]);
                await output.WriteLineAsync(text["TemporaryPassword", result.TemporaryPassword!]);
                return SucceededExitCode;
            case AdminRecoveryStatus.NotSuperAdmin:
                await output.WriteLineAsync(text["NotSuperAdmin", options.UserName!]);
                return FailedExitCode;
            default:
                await output.WriteLineAsync(text["UserNotFound", options.UserName!]);
                return FailedExitCode;
        }
    }

    /// <summary>Komutu çalıştıran Windows hesabı yönetici olarak (UAC yükseltilmiş) mı çalışıyor.</summary>
    public static bool IsWindowsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static CommandOptions Parse(string[] args)
    {
        var list = false;
        string? userName = null;
        var configuration = new List<string>();
        var valid = true;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, ListOption, StringComparison.Ordinal))
            {
                list = true;
            }
            else if (string.Equals(arg, UserOption, StringComparison.Ordinal) && i + 1 < args.Length)
            {
                userName = args[++i];
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Contains('=', StringComparison.Ordinal))
            {
                configuration.Add(arg);
            }
            else
            {
                valid = false;
            }
        }

        valid &= list ^ !string.IsNullOrWhiteSpace(userName);
        return new CommandOptions(valid, list, userName, [.. configuration]);
    }

    internal sealed record CommandOptions(bool IsValid, bool List, string? UserName, string[] ConfigurationArgs);
}
