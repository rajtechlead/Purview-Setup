using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class DeploymentModePolicyTests
{
    [Fact]
    public void AllSixRequiredModes_ArePresentAndExplained()
    {
        var required = new[]
        {
            "AssessmentOnly", "GuidedDeployment", "OneClickRecommended",
            "Custom", "Expert", "Greenfield"
        };

        var defined = Enum.GetNames<DeploymentMode>();
        Assert.All(required, mode => Assert.Contains(mode, defined));
        Assert.All(required.Select(Enum.Parse<DeploymentMode>), mode =>
            Assert.False(string.IsNullOrWhiteSpace(DeploymentModePolicy.Describe(mode, greenfield: false))));
    }

    [Fact]
    public void AssessmentOnly_CannotBuildAPlan()
    {
        Assert.False(DeploymentModePolicy.AllowsPlan(DeploymentMode.AssessmentOnly));
        Assert.All(Enum.GetValues<DeploymentMode>().Where(m => m != DeploymentMode.AssessmentOnly),
            mode => Assert.True(DeploymentModePolicy.AllowsPlan(mode)));
    }

    [Fact]
    public void Modes_SelectDifferentStartingSets()
    {
        Assert.True(DeploymentModePolicy.Preselect(DeploymentMode.GuidedDeployment, "DLP-01", Severity.High, false));
        Assert.False(DeploymentModePolicy.Preselect(DeploymentMode.GuidedDeployment, "DLP-01", Severity.Low, false));
        Assert.False(DeploymentModePolicy.Preselect(DeploymentMode.Custom, "DLP-01", Severity.Critical, false));
        Assert.True(DeploymentModePolicy.Preselect(DeploymentMode.Expert, "DLP-01", Severity.Low, false));
        Assert.False(DeploymentModePolicy.Preselect(DeploymentMode.AssessmentOnly, "DLP-01", Severity.Critical, false));
    }

    [Fact]
    public void Greenfield_OnlySelectsFoundations_OnAnEmptyTenant()
    {
        Assert.True(DeploymentModePolicy.Preselect(DeploymentMode.Greenfield, "SEN-01", Severity.Low, greenfield: true));
        Assert.False(DeploymentModePolicy.Preselect(DeploymentMode.Greenfield, "SEN-01", Severity.Low, greenfield: false));
        Assert.False(DeploymentModePolicy.Preselect(DeploymentMode.Greenfield, "UX-06", Severity.Critical, greenfield: true));
    }

    [Fact]
    public void OnlyOneClick_BuildsAutomatically()
    {
        Assert.True(DeploymentModePolicy.RequiresAutomaticPlan(DeploymentMode.OneClickRecommended));
        Assert.False(DeploymentModePolicy.RequiresAutomaticPlan(DeploymentMode.GuidedDeployment));
        Assert.False(DeploymentModePolicy.RequiresAutomaticPlan(DeploymentMode.Expert));
    }

    [Fact]
    public void OneClickRecommended_SelectsAllHighAndCritical_AndIsTheOnlyAutomaticPlan()
    {
        Assert.All(Enum.GetValues<Severity>(), severity =>
            Assert.Equal(severity >= Severity.High,
                DeploymentModePolicy.Preselect(DeploymentMode.OneClickRecommended, "DLP-01", severity, greenfield: false)));

        Assert.All(Enum.GetValues<DeploymentMode>(), mode =>
            Assert.Equal(mode == DeploymentMode.OneClickRecommended,
                DeploymentModePolicy.RequiresAutomaticPlan(mode)));
    }
}
