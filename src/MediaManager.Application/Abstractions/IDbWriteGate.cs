namespace MediaManager.Application.Abstractions;

/// <summary>
/// Arka plan işlerinin toplu yazmalarını sıraya sokar (ADR-0017). SQLite tek yazıcılıdır; uzun toplu yazmaların
/// birbirini beklemesi yerine sırayla, kısa transaction'larla yapılmasını sağlar. Web isteklerinin küçük
/// yazmaları bu kapıdan geçmez.
/// </summary>
public interface IDbWriteGate
{
    Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken);
}
