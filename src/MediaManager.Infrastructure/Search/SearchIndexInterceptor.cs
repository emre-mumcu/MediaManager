using System.Runtime.CompilerServices;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MediaManager.Infrastructure.Search;

/// <summary>
/// Artımlı indeks güncellemesi (Architecture §6.8): kaydedilen öğeler, kişi/tür/etiket bağlantıları ve dosyalar (albüm adı) toplanır;
/// kayıt başarılı olunca ilgili öğelerin satırları aynı bağlantıda (varsa aynı transaction'da) yeniden yazılır. Tarama, metadata
/// birleştirme, düzenleme ve fotoğraf işleme ayrıca bir şey yapmaz.
/// </summary>
internal sealed class SearchIndexInterceptor : SaveChangesInterceptor
{
    private static readonly ConditionalWeakTable<DbContext, HashSet<Guid>> Pending = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is MediaDbContext context && Pending.TryGetValue(context, out var ids) && ids.Count > 0)
        {
            var batch = ids.ToList();
            ids.Clear();
            await SearchDocuments.UpdateAsync(context, batch, cancellationToken);
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is MediaDbContext context && Pending.TryGetValue(context, out var ids) && ids.Count > 0)
        {
            var batch = ids.ToList();
            ids.Clear();
            SearchDocuments.UpdateAsync(context, batch, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } context && Pending.TryGetValue(context, out var ids))
        {
            ids.Clear();
        }
    }

    private static void Collect(DbContext? context)
    {
        if (context is not MediaDbContext)
        {
            return;
        }

        var ids = Pending.GetValue(context, _ => []);
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            switch (entry.Entity)
            {
                case MediaItem item:
                    ids.Add(item.Id);
                    break;
                case MediaFile file when entry.State != EntityState.Modified || entry.Property(nameof(MediaFile.RelativePath)).IsModified:
                    ids.Add(file.MediaItemId);
                    break;
                case MediaPerson person:
                    ids.Add(person.MediaItemId);
                    break;
                case Dictionary<string, object> join when join.TryGetValue("MediaItemId", out var value) && value is Guid itemId:
                    ids.Add(itemId);
                    break;
            }
        }
    }
}
