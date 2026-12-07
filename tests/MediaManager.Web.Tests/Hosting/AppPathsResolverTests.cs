using MediaManager.Application.Storage;
using MediaManager.Web.Hosting;

namespace MediaManager.Web.Tests.Hosting;

public sealed class AppPathsResolverTests
{
    private const string ProgramData = @"C:\ProgramData";

    [Fact]
    public void Development_defaults_to_dev_folder_under_program_data()
    {
        var paths = AppPathsResolver.Resolve(new StorageOptions(), isDevelopment: true, ProgramData);

        Assert.Equal(@"C:\ProgramData\MediaManager-Dev", paths.Root);
        Assert.Equal(@"C:\ProgramData\MediaManager-Dev\Data", paths.Data);
        Assert.Equal(@"C:\ProgramData\MediaManager-Dev\Logs", paths.Logs);
    }

    [Fact]
    public void Production_defaults_to_product_folder_with_all_subdirectories()
    {
        var paths = AppPathsResolver.Resolve(new StorageOptions(), isDevelopment: false, ProgramData);

        Assert.Equal(@"C:\ProgramData\MediaManager", paths.Root);
        Assert.Equal(
            [
                @"C:\ProgramData\MediaManager",
                @"C:\ProgramData\MediaManager\Data",
                @"C:\ProgramData\MediaManager\Cache",
                @"C:\ProgramData\MediaManager\Uploads",
                @"C:\ProgramData\MediaManager\Transcoding",
                @"C:\ProgramData\MediaManager\Backups",
                @"C:\ProgramData\MediaManager\Logs",
            ],
            paths.All);
    }

    [Fact]
    public void Overrides_are_normalized_and_used()
    {
        var options = new StorageOptions
        {
            DataRoot = @"D:\MM\",
            CacheDirectory = @"E:\Cache\..\MMCache",
            TranscodingDirectory = @"E:\Temp\Transcode\",
            BackupDirectory = @"F:\Backups",
        };

        var paths = AppPathsResolver.Resolve(options, isDevelopment: false, ProgramData);

        Assert.Equal(@"D:\MM", paths.Root);
        Assert.Equal(@"D:\MM\Data", paths.Data);
        Assert.Equal(@"E:\MMCache", paths.Cache);
        Assert.Equal(@"E:\Temp\Transcode", paths.Transcoding);
        Assert.Equal(@"F:\Backups", paths.Backups);
        Assert.Equal(@"D:\MM\Uploads", paths.Uploads);
    }

    [Theory]
    [InlineData("relative\\path")]
    [InlineData("C:relative")]
    [InlineData("\\rooted-but-no-drive")]
    public void Relative_paths_are_rejected(string path)
    {
        var options = new StorageOptions { TranscodingDirectory = path };

        var exception = Assert.Throws<InvalidOperationException>(
            () => AppPathsResolver.Resolve(options, isDevelopment: false, ProgramData));

        Assert.Contains("TranscodingDirectory", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_values_fall_back_to_defaults(string blank)
    {
        var options = new StorageOptions { DataRoot = blank, CacheDirectory = blank };

        var paths = AppPathsResolver.Resolve(options, isDevelopment: false, ProgramData);

        Assert.Equal(@"C:\ProgramData\MediaManager\Cache", paths.Cache);
    }

    [Fact]
    public void Root_comes_from_configuration_then_location_file_then_default()
    {
        Assert.Equal(
            (@"D:\Yapilandirma", DataRootSource.Configuration),
            AppPathsResolver.SelectRoot(@"D:\Yapilandirma", () => throw new InvalidOperationException("Seçim dosyası okunmamalı.")));
        Assert.Equal((@"E:\Secilen", DataRootSource.Selected), AppPathsResolver.SelectRoot(" ", () => @"E:\Secilen"));
        Assert.Equal(((string?)null, DataRootSource.Default), AppPathsResolver.SelectRoot(null, () => null));
        Assert.Equal(@"C:\ProgramData\MediaManager-Dev", AppPathsResolver.DefaultRoot(isDevelopment: true, ProgramData));
    }
}
