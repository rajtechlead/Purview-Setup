using Xunit;

namespace PurviewCopilot.Tests;

public class InstallerDefinitionTests
{
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { Root() }.Concat(parts).ToArray()));

    [Fact]
    public void InstallerIsAPerUserExeSetupWithShortcutsAndUninstall()
    {
        var iss = Read("installer", "PurviewDeploymentGovernanceAssistant.iss");

        Assert.Contains("AppName={#MyAppName}", iss, StringComparison.Ordinal);
        Assert.Contains("MyAppName \"Purview Deployment & Governance Assistant\"", iss, StringComparison.Ordinal);
        Assert.Contains("MyAppPublisher \"Belle-Raja Corp\"", iss, StringComparison.Ordinal);
        Assert.Contains("OutputBaseFilename=Purview-Deployment-Governance-Assistant-Setup", iss, StringComparison.Ordinal);
        Assert.Contains("PrivilegesRequired=lowest", iss, StringComparison.Ordinal);
        Assert.Contains(@"DefaultDirName={localappdata}\Programs\", iss, StringComparison.Ordinal);
        Assert.Contains(@"Name: ""{autoprograms}\{#MyAppName}""", iss, StringComparison.Ordinal);
        Assert.Contains(@"Name: ""{autodesktop}\{#MyAppName}""", iss, StringComparison.Ordinal);
        Assert.Contains("Flags: unchecked", iss, StringComparison.Ordinal);
        Assert.Contains("UninstallDisplayName={#MyAppName}", iss, StringComparison.Ordinal);
        Assert.DoesNotContain("OutputBaseFilename=*.msi", iss, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UserDataLivesOutsideTheInstallDirectoryAndIsNotDeleted()
    {
        var iss = Read("installer", "PurviewDeploymentGovernanceAssistant.iss");

        Assert.Contains(@"%LOCALAPPDATA%\PurviewGovernanceCopilot", iss, StringComparison.Ordinal);
        var uninstall = iss[iss.IndexOf("[UninstallDelete]", StringComparison.Ordinal)..];
        Assert.Contains(@"Name: ""{app}""", uninstall, StringComparison.Ordinal);
        Assert.DoesNotContain("Name: \"{localappdata}", uninstall, StringComparison.Ordinal);
        Assert.DoesNotContain("PurviewGovernanceCopilot", uninstall.Split("\n").First(l => l.StartsWith("Type:", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.DoesNotContain("UsePreviousAppDir=no", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildScriptProducesOnlyTheExeSetupAndTreatsSigningAsOptional()
    {
        var script = Read("installer", "build.ps1");

        Assert.Contains("PurviewDeploymentGovernanceAssistant.iss", script, StringComparison.Ordinal);
        Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
        Assert.Contains("Purview-Deployment-Governance-Assistant-Setup.exe", script, StringComparison.Ordinal);
        Assert.Contains("Get-FileHash", script, StringComparison.Ordinal);
        Assert.Contains("if ($SigningCertificate)", script, StringComparison.Ordinal);
        Assert.DoesNotContain("msiexec", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".msi", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductMetadataUsesTheApprovedNameAndOwner()
    {
        var props = Read("Directory.Build.props");
        var window = Read("src", "PurviewCopilot.UI", "MainWindow.xaml");
        var about = Read("src", "PurviewCopilot.UI", "ViewModels", "AboutViewModel.cs");

        Assert.Contains("<Product>Purview Deployment &amp; Governance Assistant</Product>", props, StringComparison.Ordinal);
        Assert.Contains("<Company>Belle-Raja Corp</Company>", props, StringComparison.Ordinal);
        Assert.Contains("Title=\"Purview Deployment &amp; Governance Assistant\"", window, StringComparison.Ordinal);
        Assert.Contains("Purview Deployment & Governance Assistant", about, StringComparison.Ordinal);
        Assert.DoesNotContain("Purview Governance Copilot", about, StringComparison.Ordinal);
        Assert.DoesNotContain("Belle-RajaCorp", props, StringComparison.Ordinal);
    }
}
