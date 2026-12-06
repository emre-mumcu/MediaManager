using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MediaManager.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Settings;

/// <summary>
/// Yönetim ekranında kaydedilen ayarları (<c>ServerSetting</c> satırları, anahtar = yapılandırma bölümü, ör.
/// <c>MediaManager:Playback</c>) yapılandırmaya ekleyen kaynak (İB 10.2). Diğer kaynakların ardından eklenir; böylece
/// arayüzden yapılan değişiklik appsettings değerini ezer. Veritabanı veya tablo henüz yoksa (ilk açılış) boş döner.
/// </summary>
public sealed class DatabaseSettingsSource(string databasePath) : IConfigurationSource
{
    /// <summary>Saklanan bölüm anahtarlarının öneki.</summary>
    public const string KeyPrefix = "MediaManager:";

    internal DatabaseSettingsProvider? Provider { get; private set; }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider ??= new DatabaseSettingsProvider(databasePath);
}

/// <inheritdoc cref="DatabaseSettingsSource"/>
internal sealed class DatabaseSettingsProvider(string databasePath) : ConfigurationProvider
{
    public override void Load()
    {
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(databasePath))
        {
            try
            {
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = databasePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false,
                }.ToString());
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT \"Key\", \"ValueJson\" FROM \"ServerSetting\" WHERE \"Key\" LIKE $prefix";
                command.Parameters.AddWithValue("$prefix", DatabaseSettingsSource.KeyPrefix + "%");
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    Flatten(reader.GetString(0), reader.GetString(1), data);
                }
            }
            catch (SqliteException)
            {
                // Tablo henüz yok (migration öncesi): kaydedilmiş ayar yok sayılır.
            }
        }

        Data = data;
    }

    /// <summary>Kayıttan sonra yeniden okur; <c>IOptionsMonitor</c> tüketicileri yeni değeri görür.</summary>
    public void Refresh()
    {
        Load();
        OnReload();
    }

    private static void Flatten(string section, string json, Dictionary<string, string?> data)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in document.RootElement.EnumerateObject())
        {
            data[$"{section}:{property.Name}"] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.True => bool.TrueString,
                JsonValueKind.False => bool.FalseString,
                JsonValueKind.Number => property.Value.GetDouble().ToString(CultureInfo.InvariantCulture),
                _ => null,
            };
        }
    }
}

/// <summary>Veritabanı ayar kaynağının kaydı.</summary>
public static class DatabaseSettingsSetup
{
    /// <summary>
    /// Kaynağı yapılandırmanın sonuna ekler ve servislere kaydeder (kayıttan sonra yeniden yükleme için). Veri dizini bilindikten
    /// sonra, uygulama oluşturulmadan önce çağrılır.
    /// </summary>
    public static void AddMediaManagerDatabaseSettings(this IConfigurationBuilder configuration, IServiceCollection services, AppPaths paths)
    {
        var source = new DatabaseSettingsSource(Path.Combine(paths.Data, Persistence.SqliteDatabase.FileName));
        configuration.Add(source);
        services.AddSingleton(source);
    }
}
