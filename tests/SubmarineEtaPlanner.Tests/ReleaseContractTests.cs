using System.Text.Json;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class ReleaseContractTests
{
    [Fact]
    public void PublicPluginManifestsKeepPositioningAndIdentityInSync()
    {
        var repositoryRoot = RepositoryFiles.Root;
        var repoJsonPath = Path.Combine(repositoryRoot, "repo.json");
        var sourceManifestPath = Path.Combine(repositoryRoot, "src", "SubmarineEtaPlanner", "SubmarineEtaPlanner.json");
        var projectPath = Path.Combine(repositoryRoot, "src", "SubmarineEtaPlanner", "SubmarineEtaPlanner.csproj");
        var projectVersion = System.Xml.Linq.XDocument.Load(projectPath).Descendants("Version").Single().Value;
        using var repoDocument = JsonDocument.Parse(File.ReadAllText(repoJsonPath));
        using var sourceDocument = JsonDocument.Parse(File.ReadAllText(sourceManifestPath));
        var repoManifest = repoDocument.RootElement[0];
        var sourceManifest = sourceDocument.RootElement;
        const string expectedPunchline = "Plan and monitor your Free Company submarine fleets.";
        const string expectedDescription = "Plan submarine builds and see which parts to craft across your Free Companies, even before you have a workshop. Track parts and gil locally. Enable Submarine Tracker to monitor returns and fitted parts, forecast leveling and sector unlocks, review salvage income, project farming earnings, plan routes and estimate fuel needs. Open with /seta. The installer icon was created with AI assistance.";

        foreach (var propertyName in new[] { "Author", "Name", "Punchline", "Description", "InternalName", "ApplicableVersion", "RepoUrl", "IconUrl" })
            Assert.Equal(sourceManifest.GetProperty(propertyName).GetString(), repoManifest.GetProperty(propertyName).GetString());

        Assert.Equal(
            sourceManifest.GetProperty("Tags").EnumerateArray().Select(tag => tag.GetString()),
            repoManifest.GetProperty("Tags").EnumerateArray().Select(tag => tag.GetString()));
        Assert.Equal("Submarine ETA Planner", repoManifest.GetProperty("Name").GetString());
        Assert.Equal("SubmarineEtaPlanner", repoManifest.GetProperty("InternalName").GetString());
        Assert.Equal(expectedPunchline, repoManifest.GetProperty("Punchline").GetString());
        Assert.Equal(expectedDescription, repoManifest.GetProperty("Description").GetString());
        Assert.Equal(projectVersion, repoManifest.GetProperty("AssemblyVersion").GetString());
        Assert.Equal("https://github.com/AlexValliere/submarineEtaPlanner", repoManifest.GetProperty("RepoUrl").GetString());
        Assert.Equal("https://alexvalliere.github.io/submarineEtaPlanner/SubmarineEtaPlanner/latest.zip", repoManifest.GetProperty("DownloadLinkInstall").GetString());
        Assert.Equal("https://alexvalliere.github.io/submarineEtaPlanner/SubmarineEtaPlanner/latest.zip", repoManifest.GetProperty("DownloadLinkUpdate").GetString());
        Assert.Equal("https://alexvalliere.github.io/submarineEtaPlanner/images/icon.png", repoManifest.GetProperty("IconUrl").GetString());
        Assert.False(string.IsNullOrWhiteSpace(repoManifest.GetProperty("Changelog").GetString()));
        Assert.Equal(sourceManifest.GetProperty("Changelog").GetString(), repoManifest.GetProperty("Changelog").GetString());
        Assert.Equal(15, repoManifest.GetProperty("DalamudApiLevel").GetInt32());
    }

    [Fact]
    public void PluginIconIsASquare512PixelPng()
    {
        var repositoryRoot = RepositoryFiles.Root;
        var iconPath = Path.Combine(repositoryRoot, "images", "icon.png");
        var icon = File.ReadAllBytes(iconPath);

        Assert.Equal([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a], icon.Take(8));
        Assert.Equal(512, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(16, 4)));
        Assert.Equal(512, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(20, 4)));
    }

    [Fact]
    public void PublicReleaseAssetsIncludeLicensesAndVerifiedRouteData()
    {
        var repositoryRoot = RepositoryFiles.Root;
        var license = File.ReadAllText(Path.Combine(repositoryRoot, "LICENSE"));
        var notices = File.ReadAllText(Path.Combine(repositoryRoot, "THIRD_PARTY_NOTICES.md"));
        var aiDisclosure = File.ReadAllText(Path.Combine(repositoryRoot, "AI_USAGE.md"));
        var routeData = File.ReadAllBytes(Path.Combine(
            repositoryRoot,
            "src",
            "SubmarineEtaPlanner",
            "CalculatedData.msgpack"));
        var routeHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(routeData));

        Assert.Contains("Copyright (c) 2026 Alex Vallière", license);
        Assert.Contains("Permission is hereby granted", license);
        Assert.Contains("Copyright (c) 2023 Infi", notices);
        Assert.Contains("Copyright (c) 2017 Yoshifumi Kawai and contributors", notices);
        Assert.Contains("Copyright (c) .NET Foundation and contributors", notices);
        foreach (var library in new[] { "MessagePack.dll", "MessagePack.Annotations.dll", "Microsoft.NET.StringTools.dll", "System.Data.SQLite.dll" })
            Assert.Contains(library, notices);
        Assert.Contains("aa3b40ce3e7eb9c2db9b5ad4ce2cb489755d7a5a", notices);
        Assert.Contains("Copilot", aiDisclosure);
        Assert.Equal("24996254FAB3FFC4A74F1AFA2C9212732888A0C6387DAB026B75EA566B6D67FF", routeHash);
    }
}

internal static class RepositoryFiles
{
    internal static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "repo.json");
            if (File.Exists(candidate))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate repo.json from the test output directory.");
    }
}
