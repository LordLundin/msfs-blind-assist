// The update check reads the releases of the repository the build was published from: release.yml and
// preview.yml pass -p:UpdateRepository=${{ github.repository }}, the csproj writes it into assembly metadata,
// and UpdateService.Repository reads it back. A local build (this test build) passes none and takes the
// repository of its `origin` remote, so a fork's own build checks the fork, never the parent.

using System.Diagnostics;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class UpdateRepositoryTests
{
    [Fact]
    public void The_releases_url_is_the_list_endpoint_of_the_given_repository()
        => Assert.Equal("https://api.github.com/repos/someone/msfs-blind-assist/releases?per_page=30",
            UpdateService.ReleasesApiUrl("someone/msfs-blind-assist"));

    [Fact]
    public void A_local_build_checks_the_repository_of_its_origin_remote()
    {
        var git = Process.Start(new ProcessStartInfo("git", "remote get-url origin")
        {
            WorkingDirectory = ClaudeContextBudgetTests.RepoRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        string url = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();

        var match = Regex.Match(url, @"github\.com[:/]([^/\s]+/[^/\s]+?)(?:\.git)?/?$");
        string expected = git.ExitCode == 0 && match.Success ? match.Groups[1].Value : UpdateService.DefaultRepository;
        Assert.Equal(expected, UpdateService.Repository);
    }

    [Theory]
    [InlineData("release.yml")]
    [InlineData("preview.yml")]
    public void The_workflow_build_passes_the_publishing_repository(string workflow)
    {
        string[] lines = File.ReadAllLines(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), ".github", "workflows", workflow));
        Assert.Contains(lines, l => l.Contains("dotnet build MSFSBlindAssist.sln -c Release")
                                    && l.Contains("-p:UpdateRepository=${{ github.repository }}"));
    }
}
