using MediaManager.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Hiçbir öğeye bağlı olmayan tür, etiket, kişi ve koleksiyon kayıtlarını siler (Database-Design §3.5). Günlük bakım işinde,
/// kayıp dosya temizliğinden sonra çalışır.
/// </summary>
public sealed class OrphanMetadataCleanup(IMediaDbContext db, IDbWriteGate writeGate)
{
    /// <returns>Silinen kayıt sayısı.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            var removed = await db.Genres.Where(genre => !db.MediaItems.Any(item => item.Genres.Any(g => g.Id == genre.Id))).ExecuteDeleteAsync(cancellationToken);
            removed += await db.Tags.Where(tag => !db.MediaItems.Any(item => item.Tags.Any(t => t.Id == tag.Id))).ExecuteDeleteAsync(cancellationToken);
            removed += await db.People.Where(person => !db.MediaPeople.Any(link => link.PersonId == person.Id)).ExecuteDeleteAsync(cancellationToken);
            removed += await db.Collections.Where(collection => !db.CollectionItems.Any(link => link.CollectionId == collection.Id)).ExecuteDeleteAsync(cancellationToken);
            return removed;
        }
    }
}
