using MediaManager.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Kullanıcı ve rol adlarının arama anahtarı (ADR-0021, ADR-0032). Identity'nin varsayılanı
/// <c>ToUpperInvariant</c> kullanır: "İlker" → "İLKER" ama "ilker" → "ILKER" olduğundan Türkçe adlar büyük/küçük harf
/// farkıyla girilince bulunamaz. <see cref="TextFolding"/> i ailesini, büyük/küçük harfi ve aksanları katlar; böylece
/// "İlker", "ilker" ve "ILKER" aynı hesaptır ve birbirine çok benzeyen iki ad ("Ayşe"/"Ayse") ayrı hesap olamaz.
/// </summary>
public sealed class TurkishLookupNormalizer : ILookupNormalizer
{
    public string? NormalizeName(string? name) => name is null ? null : TextFolding.Fold(name);

    public string? NormalizeEmail(string? email) => email is null ? null : TextFolding.Fold(email);
}
