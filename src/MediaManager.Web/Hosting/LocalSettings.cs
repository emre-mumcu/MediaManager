using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

namespace MediaManager.Web.Hosting;

/// <summary>
/// Veri dizinindeki <c>appsettings.Local.json</c> dosyasını yapılandırmaya ekler.
/// Bu dosya kurulumdan sonra makineye özgü ayarları tutar ve yedeğe dahildir (P0 §14).
/// </summary>
internal static class LocalSettings
{
    internal const string FileName = "appsettings.Local.json";

    /// <summary>
    /// Dosyayı ortam değişkenleri ve komut satırı kaynaklarından <b>önce</b> ekler; böylece
    /// öncelik sırası appsettings.json → appsettings.{Env}.json → Local → ortam değişkenleri → komut satırı olur.
    /// </summary>
    public static void Insert(IConfigurationBuilder configuration, string filePath)
    {
        var source = new JsonConfigurationSource
        {
            Path = filePath,
            Optional = true,
            ReloadOnChange = false,
        };
        source.ResolveFileProvider();

        var index = IndexOfFirstOverridingSource(configuration.Sources);
        configuration.Sources.Insert(index, source);
    }

    private static int IndexOfFirstOverridingSource(IList<IConfigurationSource> sources)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i] is EnvironmentVariablesConfigurationSource or CommandLineConfigurationSource)
            {
                return i;
            }
        }

        return sources.Count;
    }
}
