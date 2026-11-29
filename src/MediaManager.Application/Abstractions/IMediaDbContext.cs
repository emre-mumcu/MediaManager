using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Abstractions;

/// <summary>
/// Application servislerinin veriye eriştiği sözleşme (ADR-0007). Repository katmanı yoktur;
/// sorgular doğrudan <see cref="DbSet{TEntity}"/> üzerinde yazılır.
/// </summary>
public interface IMediaDbContext
{
    DbSet<ServerSetting> ServerSettings { get; }

    DbSet<BackgroundJob> BackgroundJobs { get; }

    DbSet<AuditEntry> AuditLog { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
