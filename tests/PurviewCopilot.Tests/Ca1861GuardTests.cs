using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// CA1861 asks for a named field instead of a constant array at a call. The analyzer only reports it
/// on a build with AnalysisMode=All, which no routine build turns on. This guard reads the product
/// source and fails on a new literal array passed to a call, so the site cannot land unnoticed.
/// </summary>
public class Ca1861GuardTests
{
    private static readonly Regex CallArgument = new(
        @"(?:\(|,)\s*new\[\]\s*\{([^{}]*)\}", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex ConstantArray = new(
        @"^(""[^""]*""|'[^']*')(\s*,\s*(""[^""]*""|'[^']*'))*$", RegexOptions.Compiled);

    [Fact]
    public void ProductCodeDoesNotPassAConstantArrayToACall()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PurviewGovernanceCopilot.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(root!.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in CallArgument.Matches(text))
            {
                if (!ConstantArray.IsMatch(match.Groups[1].Value.Trim()))
                {
                    continue;
                }

                var line = text[..match.Index].Count(c => c == '\n') + 1;
                offenders.Add($"{Path.GetRelativePath(root.FullName, file)}:{line}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Pass a named field or a collection expression instead of a literal array: " +
            string.Join(", ", offenders));
    }
}
