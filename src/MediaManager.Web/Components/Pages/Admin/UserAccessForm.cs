using MediaManager.Application.Users;

namespace MediaManager.Web.Components.Pages.Admin;

/// <summary>
/// Kullanıcı oluşturma, düzenleme ve davet formlarının ortak alanları: rol, kütüphane erişimi, ebeveyn kontrolü ve bağlı
/// aile yöneticisi. Alanlar <see cref="UserAccessFields"/> ile <c>Form.*</c> adlarıyla çizilir.
/// </summary>
public class UserAccessForm
{
    public string Role { get; set; } = AppRoles.User;

    private List<LibraryChoice> _libraries = [];

    /// <summary>
    /// Seçeneklerle aynı sırada; işaretlenmeyen kutu <c>Selected = false</c> gelir. Hiç kütüphane alanı gönderilmezse form
    /// eşleyicisi <see langword="null"/> atar; boş liste sayılır.
    /// </summary>
    public List<LibraryChoice> Libraries
    {
        get => _libraries;
        set => _libraries = value ?? [];
    }

    public int? MaxAge { get; set; }

    public bool HideUnrated { get; set; }

    public Guid? ManagedBy { get; set; }

    public IReadOnlyList<Guid> SelectedLibraryIds => Libraries.Where(l => l.Selected).Select(l => l.Id).ToList();

    public bool IsSelected(Guid libraryId) => Libraries.Any(l => l.Id == libraryId && l.Selected);
}

public sealed class LibraryChoice
{
    public Guid Id { get; set; }

    public bool Selected { get; set; }
}
