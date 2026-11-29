using Serilog.Core;
using Serilog.Events;

namespace MediaManager.Web.Logging;

/// <summary>
/// Adı hassas veri çağrıştıran log özelliklerini (parola, token, 2FA anahtarı, recovery code…)
/// maskeler (CLAUDE.md §5, Risks.md S14). Yapılandırılmış (destructure edilmiş) nesnelerin
/// iç özellikleri de taranır. Zincirin son enricher'ı olarak eklenmelidir.
/// </summary>
internal sealed class SensitivePropertyMasker : ILogEventEnricher
{
    internal const string MaskText = "***";

    private static readonly string[] SensitiveNameFragments =
    [
        "password",
        "passwd",
        "parola",
        "secret",
        "token",
        "authenticatorkey",
        "recoverycode",
        "twofactorcode",
        "otpcode",
        "apikey",
        "cookie",
        "authorization",
        "pfx",
    ];

    private static readonly ScalarValue Masked = new(MaskText);

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var (name, value) in logEvent.Properties.ToList())
        {
            var masked = MaskProperty(name, value);
            if (!ReferenceEquals(masked, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, masked));
            }
        }
    }

    internal static bool IsSensitive(string name) =>
        SensitiveNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static LogEventPropertyValue MaskProperty(string name, LogEventPropertyValue value) =>
        IsSensitive(name) ? Masked : MaskNested(value);

    private static LogEventPropertyValue MaskNested(LogEventPropertyValue value)
    {
        switch (value)
        {
            case StructureValue structure:
            {
                var changed = false;
                var properties = new List<LogEventProperty>(structure.Properties.Count);
                foreach (var property in structure.Properties)
                {
                    var masked = MaskProperty(property.Name, property.Value);
                    changed |= !ReferenceEquals(masked, property.Value);
                    properties.Add(ReferenceEquals(masked, property.Value) ? property : new LogEventProperty(property.Name, masked));
                }

                return changed ? new StructureValue(properties, structure.TypeTag) : value;
            }

            case SequenceValue sequence:
            {
                var elements = sequence.Elements.Select(MaskNested).ToList();
                return elements.Where((element, i) => !ReferenceEquals(element, sequence.Elements[i])).Any()
                    ? new SequenceValue(elements)
                    : value;
            }

            case DictionaryValue dictionary:
            {
                var changed = false;
                var entries = new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>(dictionary.Elements.Count);
                foreach (var (key, entryValue) in dictionary.Elements)
                {
                    var keyName = key.Value?.ToString() ?? string.Empty;
                    var masked = MaskProperty(keyName, entryValue);
                    changed |= !ReferenceEquals(masked, entryValue);
                    entries.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(key, masked));
                }

                return changed ? new DictionaryValue(entries) : value;
            }

            default:
                return value;
        }
    }
}
