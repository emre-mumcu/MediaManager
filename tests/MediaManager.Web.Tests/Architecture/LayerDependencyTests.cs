using System.Reflection;

namespace MediaManager.Web.Tests.Architecture;

/// <summary>
/// Katmanlar arası bağımlılık yönünü doğrular (CLAUDE.md §3, Architecture.md §3).
/// Derleyici kullanılmayan referansları derlemeye yazmadığından bu testler,
/// bir katmanda yasak bir tip gerçekten kullanıldığı anda başarısız olur.
/// </summary>
public sealed class LayerDependencyTests
{
    [Fact]
    public void Domain_references_only_the_base_class_library()
    {
        var references = ReferencedAssemblyNames("MediaManager.Domain");

        var violations = references
            .Where(name => !IsBaseClassLibrary(name))
            .ToList();

        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("MediaManager.Application", "MediaManager.Infrastructure")]
    [InlineData("MediaManager.Application", "MediaManager.Web")]
    [InlineData("MediaManager.Application", "Microsoft.AspNetCore")]
    [InlineData("MediaManager.Application", "Microsoft.Data.Sqlite")]
    [InlineData("MediaManager.Application", "Microsoft.EntityFrameworkCore.Sqlite")]
    [InlineData("MediaManager.Infrastructure", "MediaManager.Web")]
    public void Layer_does_not_reference_forbidden_assembly(string layer, string forbiddenPrefix)
    {
        var references = ReferencedAssemblyNames(layer);

        var violations = references
            .Where(name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal))
            .ToList();

        Assert.Empty(violations);
    }

    private static List<string> ReferencedAssemblyNames(string assemblyName) =>
        Assembly.Load(new AssemblyName(assemblyName))
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();

    private static bool IsBaseClassLibrary(string name) =>
        name.Equals("System", StringComparison.Ordinal)
        || name.StartsWith("System.", StringComparison.Ordinal)
        || name.Equals("netstandard", StringComparison.Ordinal)
        || name.Equals("mscorlib", StringComparison.Ordinal);
}
