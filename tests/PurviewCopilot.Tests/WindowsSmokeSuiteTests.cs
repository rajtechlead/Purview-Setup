using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The WPF smoke suite needs Microsoft.WindowsDesktop.App, which does not exist on Linux: its test
/// host aborts before any skip attribute is evaluated. It therefore stays out of the solution and is
/// run by its own Windows CI step. This guard fails if someone adds it back, which would break a
/// solution-wide test run on Linux.
/// </summary>
public class WindowsSmokeSuiteTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    [Fact]
    public void WpfSmokeProjectIsNotPartOfTheSolution()
    {
        var solution = File.ReadAllText(Path.Combine(Root, "PurviewGovernanceCopilot.sln"));

        Assert.DoesNotContain("PurviewCopilot.UI.SmokeTests", solution);

        var project = Path.Combine(Root, "tests", "PurviewCopilot.UI.SmokeTests", "PurviewCopilot.UI.SmokeTests.csproj");
        Assert.True(File.Exists(project), "The Windows smoke project is missing.");
        Assert.Contains("<UseWPF>true</UseWPF>", File.ReadAllText(project));
    }

    [Fact]
    public void WindowsWorkflowDefinesTheSmokeProjectOnItsOwnStep()
    {
        var workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "ci.yml"));

        Assert.Contains("tests/PurviewCopilot.UI.SmokeTests/PurviewCopilot.UI.SmokeTests.csproj", workflow);
        Assert.Contains("ui-smoke-results.trx", workflow);
        Assert.Contains("runs-on: windows-latest", workflow);
    }
}
