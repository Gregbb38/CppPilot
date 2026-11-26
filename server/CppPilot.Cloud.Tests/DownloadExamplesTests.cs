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
    public void DownloadsContainCompleteSourcesMatchingTheArticle(string code)
    {
        var result = Assert.IsType<FileContentHttpResult>(SitePages.DownloadErrorExample(code + ".zip"));
        Assert.Equal("application/zip", result.ContentType);
        Assert.Equal("cpppilot-" + code + ".zip", result.FileDownloadName);
        using var stream = new MemoryStream(result.FileContents.ToArray());
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(new[] { "README.txt", "broken/main.cpp", "build.cmd", "fixed/main.cpp" },
            archive.Entries.Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal));
        var html = Assert.IsType<ContentHttpResult>(SitePages.Error(new SiteOptions(), code)).ResponseContent!;
        Assert.Contains("/examples/" + code + ".zip", html);
        foreach (var version in new[] { "broken", "fixed" })
        {
            using var reader = new StreamReader(archive.GetEntry(version + "/main.cpp")!.Open());
            var source = reader.ReadToEnd();
            Assert.Contains("int main()", source);
            Assert.Contains(WebUtility.HtmlEncode(source), html);
        }
        using var readme = new StreamReader(archive.GetEntry("README.txt")!.Open());
        Assert.Contains(code.ToUpperInvariant(), readme.ReadToEnd());
    }

    [Theory]
    [InlineData("c1083.zip")]
    [InlineData("C2440.zip")]
    [InlineData("../c2440.zip")]
    [InlineData("c2440/main.cpp")]
    public void DownloadsOnlyServeTheExplicitlyPublishedArchives(string name) =>
        Assert.IsType<NotFound>(SitePages.DownloadErrorExample(name));
}
