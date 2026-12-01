using MediaManager.Domain.Common;
using MediaManager.Domain.Media;

namespace MediaManager.Domain.Tests.Media;

public sealed class MediaItemAndFileTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid LibraryId = Guid.CreateVersion7();
    private static readonly Guid FolderId = Guid.CreateVersion7();

    [Theory]
    [InlineData("The Matrix", "Matrix")]
    [InlineData("A Beautiful Mind", "Beautiful Mind")]
    [InlineData("An Education", "Education")]
    [InlineData("Theory of Everything", "Theory of Everything")]
    [InlineData("The", "The")]
    [InlineData("  Babam ve Oğlum ", "Babam ve Oğlum")]
    public void Sort_title_drops_leading_english_articles(string title, string expected) =>
        Assert.Equal(expected, MediaItem.ToSortTitle(title));

    [Fact]
    public void Movie_keeps_kind_title_and_year()
    {
        var movie = new Movie(LibraryId, " The Matrix ", 1999, Now);

        Assert.Equal(MediaItemKind.Movie, movie.Kind);
        Assert.Equal("The Matrix", movie.Title);
        Assert.Equal("Matrix", movie.SortTitle);
        Assert.Equal(1999, movie.Year);
        Assert.Equal(Now, movie.DateAdded);
    }

    [Fact]
    public void Video_has_no_year() =>
        Assert.Null(new Video(LibraryId, "Doğum günü 2019", Now).Year);

    [Theory]
    [InlineData(1879)]
    [InlineData(2201)]
    public void Implausible_year_is_rejected(int year) =>
        Assert.Throws<DomainException>(() => new Movie(LibraryId, "x", year, Now));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Title_is_required(string title) =>
        Assert.Throws<DomainException>(() => new Movie(LibraryId, title, null, Now));

    [Theory]
    [InlineData(@"Matrix (1999)\Matrix (1999).mkv", @"Matrix (1999)\Matrix (1999).mkv")]
    [InlineData("Matrix (1999)/Matrix (1999).mkv", @"Matrix (1999)\Matrix (1999).mkv")]
    [InlineData("film.mp4", "film.mp4")]
    public void Relative_path_is_accepted_and_normalized(string input, string expected)
    {
        var file = new Movie(LibraryId, "x", null, Now).AddFile(FolderId, input, 1000, Now);

        Assert.Equal(expected, file.RelativePath);
        Assert.Equal(MediaFileState.Present, file.State);
        Assert.Null(file.ProbedAt);
    }

    [Theory]
    [InlineData(@"..\gizli.mkv")]
    [InlineData(@"Filmler\..\..\Windows\win.ini")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData(@"\\NAS\paylasim\film.mkv")]
    [InlineData(@"\film.mkv")]
    [InlineData(@"C:film.mkv")]
    [InlineData(@"Filmler\\film.mkv")]
    [InlineData(@".\film.mkv")]
    [InlineData("")]
    public void Unsafe_relative_paths_are_rejected(string path) =>
        Assert.Throws<DomainException>(() => new Movie(LibraryId, "x", null, Now).AddFile(FolderId, path, 1, Now));

    [Fact]
    public void Changed_file_requires_new_probe()
    {
        var file = new Movie(LibraryId, "x", null, Now).AddFile(FolderId, "a.mkv", 1000, Now);
        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(90), 5_000_000, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);

        Assert.False(file.UpdateFileInfo(1000, Now));
        Assert.NotNull(file.ProbedAt);

        Assert.True(file.UpdateFileInfo(2000, Now));
        Assert.Null(file.ProbedAt);
    }

    [Fact]
    public void Probe_result_replaces_previous_streams()
    {
        var file = new Movie(LibraryId, "x", null, Now).AddFile(FolderId, "a.mkv", 1000, Now);
        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(1), null, [new MediaStream(0, MediaStreamType.Video, "h264"), new MediaStream(1, MediaStreamType.Audio, "ac3")], Now);

        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(1), null, [new MediaStream(0, MediaStreamType.Video, "hevc")], Now);

        var stream = Assert.Single(file.Streams);
        Assert.Equal("hevc", stream.Codec);
        Assert.Equal(TimeSpan.FromMinutes(1).Ticks, file.DurationTicks);
    }

    [Fact]
    public void Duplicate_stream_indexes_are_rejected()
    {
        var file = new Movie(LibraryId, "x", null, Now).AddFile(FolderId, "a.mkv", 1000, Now);

        Assert.Throws<DomainException>(() => file.RecordProbe(null, null, null,
            [new MediaStream(0, MediaStreamType.Video, "h264"), new MediaStream(0, MediaStreamType.Audio, "aac")], Now));
    }

    [Fact]
    public void Probe_failure_is_recorded_and_truncated()
    {
        var file = new Movie(LibraryId, "x", null, Now).AddFile(FolderId, "bozuk.mp4", 10, Now);

        file.RecordProbeFailure(new string('e', 5000), Now);

        Assert.Equal(MediaFile.MaxProbeErrorLength, file.ProbeError!.Length);
        Assert.Equal(Now, file.ProbedAt);
    }

    [Fact]
    public void Probe_replaces_chapters_in_start_order_with_a_limit()
    {
        var file = new Movie(LibraryId, "Film", 2010, Now).AddFile(Guid.CreateVersion7(), "Film.mkv", 1, Now);
        file.RecordProbe("matroska,webm", TimeSpan.FromHours(2), null, [], Now, chapters:
            [new Chapter(TimeSpan.FromMinutes(10), " İkinci "), new Chapter(TimeSpan.FromSeconds(-5), "  "), new Chapter(TimeSpan.FromMinutes(5), new string('x', 300))]);

        Assert.Equal([TimeSpan.Zero, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)], file.Chapters.Select(c => c.Start));
        Assert.Equal([null, Chapter.MaxTitleLength, 6], file.Chapters.Select(c => c.Title?.Length));

        file.RecordProbe("matroska,webm", TimeSpan.FromHours(2), null, [], Now,
            chapters: Enumerable.Range(0, MediaFile.MaxChapters + 10).Select(i => new Chapter(TimeSpan.FromSeconds(i), null)));
        Assert.Equal(MediaFile.MaxChapters, file.Chapters.Count);
        file.RecordProbe("matroska,webm", TimeSpan.FromHours(2), null, [], Now);
        Assert.Empty(file.Chapters);
    }
}
