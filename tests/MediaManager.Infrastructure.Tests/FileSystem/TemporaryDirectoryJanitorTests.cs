using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FileSystem;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.FileSystem;

public sealed class TemporaryDirectoryJanitorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Leftover_frame_files_are_deleted_on_start_and_other_cache_is_kept()
    {
        using var root = new TemporaryDirectory();
        var cache = root.Combine("Cache");
        var paths = new AppPaths(root.Path, root.Path, cache, root.Path, root.Path, root.Path, root.Path);
        var tmp = TemporaryDirectoryJanitor.TemporaryFramesDirectory(paths);
        Directory.CreateDirectory(tmp);
        Directory.CreateDirectory(Path.Combine(cache, "artwork"));
        await File.WriteAllTextAsync(Path.Combine(tmp, "kalan.png"), "x", Ct);
        await File.WriteAllTextAsync(Path.Combine(cache, "artwork", "poster.webp"), "x", Ct);

        await new TemporaryDirectoryJanitor(paths, NullLogger<TemporaryDirectoryJanitor>.Instance).StartAsync(Ct);

        Assert.Empty(Directory.GetFiles(tmp));
        Assert.True(File.Exists(Path.Combine(cache, "artwork", "poster.webp")));
    }

    [Fact]
    public async Task Missing_temporary_directory_is_not_an_error()
    {
        using var root = new TemporaryDirectory();
        var paths = new AppPaths(root.Path, root.Path, root.Combine("Cache"), root.Path, root.Path, root.Path, root.Path);

        await new TemporaryDirectoryJanitor(paths, NullLogger<TemporaryDirectoryJanitor>.Instance).StartAsync(Ct);
    }
}
