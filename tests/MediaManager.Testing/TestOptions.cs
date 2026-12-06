using Microsoft.Extensions.Options;

namespace MediaManager.Testing;

/// <summary>Testlerde sabit değerli <see cref="IOptionsMonitor{TOptions}"/> (sunucu ayarları canlı okunduğu için; İB 10.2).</summary>
public static class TestOptions
{
    public static IOptionsMonitor<T> Monitor<T>(T value)
        where T : class => new FixedMonitor<T>(value);

    private sealed class FixedMonitor<T>(T value) : IOptionsMonitor<T>
        where T : class
    {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
