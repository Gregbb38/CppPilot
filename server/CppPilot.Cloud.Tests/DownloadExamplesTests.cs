using System.IO.Compression;
using System.Net;
using CppPilot.Cloud;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CppPilot.Cloud.Tests;

public class DownloadExamplesTests
{
    [Theory]
    [InlineData("lnk2001")]
    [InlineData("c2440")]
    [InlineData("c2664")]
    [InlineData("c2065")]
    [InlineData("c1083")]
    [InlineData("c1010")]
    [InlineData("lnk2019")]
    [InlineData("c4996")]
    public void DownloadsContainCompleteSourcesMatchingTheArticle(string code)
    {
        var result = Assert.IsType<FileContentHttpResult>(SitePages.DownloadErrorExample(code + ".zip"));
        Assert.Equal("application/zip", result.ContentType);
        Assert.Equal("cpppilot-" + code + ".zip", result.FileDownloadName);
        using var stream = new MemoryStream(result.FileContents.ToArray());
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        string[] files = code switch
        {
            "c1083" => ["README.txt", "build.cmd", "include/message.hpp", "main.cpp"],
            "c1010" => ["README.txt", "broken/main.cpp", "build.cmd", "fixed/main.cpp", "pch.cpp", "pch.h"],
            "lnk2019" => ["README.txt", "build.cmd", "compute.cpp", "compute.h", "main.cpp"],
            _ => ["README.txt", "broken/main.cpp", "build.cmd", "fixed/main.cpp"],
        };
        Assert.Equal(files,
            archive.Entries.Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal));
        var html = Assert.IsType<ContentHttpResult>(SitePages.Error(new SiteOptions(), code)).ResponseContent!;
        Assert.Contains("/examples/" + code + ".zip", html);
        Assert.Contains("id=\"reproduce\"", html);
        Assert.Contains("href=\"#reproduce\"", html);
        foreach (var file in files.Where(file => Path.GetExtension(file) is ".cpp" or ".h" or ".hpp"))
        {
            using var reader = new StreamReader(archive.GetEntry(file)!.Open());
            var source = reader.ReadToEnd();
            if (Path.GetFileName(file) == "main.cpp") Assert.Contains("int main()", source);
            Assert.Contains(WebUtility.HtmlEncode(source.ReplaceLineEndings()), html);
        }
        using var readme = new StreamReader(archive.GetEntry("README.txt")!.Open());
        Assert.Contains(code.ToUpperInvariant(), readme.ReadToEnd());
    }

    [Theory]
    [InlineData("c2039.zip")]
    [InlineData("C2440.zip")]
    [InlineData("../c2440.zip")]
    [InlineData("c2440/main.cpp")]
    public void DownloadsOnlyServeTheExplicitlyPublishedArchives(string name) =>
        Assert.IsType<NotFound>(SitePages.DownloadErrorExample(name));
}
