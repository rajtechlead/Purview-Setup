using PurviewCopilot.Application.Guidance;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class OnboardingGuideTests
{
    private static readonly string[] Licences = { "E5" };
    private static Recommendation Recommendation(params ChangeOperation[] operations) =>
        new("DLP-01", ModuleKey.DataLossPrevention, "Enforce a DLP policy", "Sensitive data leaves unmonitored.",
            Severity.Critical, "Medium", "Medium", Licences,
            operations.Length == 0
                ? new[]
                {
                    new ChangeOperation("op-1", ModuleKey.DataLossPrevention, OperationAction.Create, "Purview/Dlp/Policy", "{}", false, true)
                }
                : operations);

    [Fact]
    public void EveryQuestionIsAnswered()
    {
        var guide = OnboardingGuideBuilder.Explain(Recommendation());

        Assert.Equal("DLP-01", guide.Id);
        foreach (var answer in new[]
                 {
                     guide.What, guide.Why, guide.Prerequisites, guide.Role, guide.Licence,
                     guide.Impact, guide.Risk, guide.Evidence, guide.Recovery
                 })
        {
            Assert.False(string.IsNullOrWhiteSpace(answer));
        }

        Assert.Equal("Data Security Administrator", guide.Role);
        Assert.Contains("restorable", guide.Risk, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingLicenceBlocksThePrerequisites()
    {
        var tenant = new TenantSnapshot
        {
            TenantId = "contoso",
            Licenses = new[] { new LicenseSku("SPE_E3", 80, 100) }
        };

        var guide = OnboardingGuideBuilder.Explain(Recommendation(), tenant);

        Assert.StartsWith("Blocked", guide.Prerequisites, StringComparison.Ordinal);
        Assert.Contains("missing E5", guide.Licence, StringComparison.Ordinal);
    }

    [Fact]
    public void PresentLicenceIsConfirmed()
    {
        var tenant = new TenantSnapshot
        {
            TenantId = "contoso",
            Licenses = new[] { new LicenseSku("SPE_E5", 80, 100) }
        };

        var guide = OnboardingGuideBuilder.Explain(Recommendation(), tenant);

        Assert.StartsWith("Licence confirmed", guide.Prerequisites, StringComparison.Ordinal);
        Assert.Contains("present in the tenant", guide.Licence, StringComparison.Ordinal);
    }

    [Fact]
    public void IrreversibleOperationsAreCalledOut()
    {
        var guide = OnboardingGuideBuilder.Explain(Recommendation(
            new ChangeOperation("op-1", ModuleKey.DataLossPrevention, OperationAction.Delete, "Purview/Dlp/Policy",
                "{}", true, true, Reversibility.Irreversible)));

        Assert.Contains("irreversible", guide.Risk, StringComparison.Ordinal);
        Assert.Contains("not deleted content", guide.Recovery, StringComparison.Ordinal);
    }

    [Fact]
    public void GlossaryAndLearningPathAreComplete()
    {
        Assert.Equal(19, OnboardingGuideBuilder.Glossary.Count);
        Assert.Equal(OnboardingGuideBuilder.Glossary.Count,
            OnboardingGuideBuilder.Glossary.Select(t => t.Term).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(OnboardingGuideBuilder.Glossary, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Meaning));
            Assert.False(string.IsNullOrWhiteSpace(t.AppliesTo));
        });

        Assert.Equal(7, OnboardingGuideBuilder.LearningPath.Count);
        Assert.Equal(Enumerable.Range(1, 7).Select(i => i.ToString()),
            OnboardingGuideBuilder.LearningPath.Select(s => s.Order));
        Assert.All(OnboardingGuideBuilder.LearningPath, s =>
            Assert.False(string.IsNullOrWhiteSpace(s.Evidence)));
    }

    [Fact]
    public void LabsUseShippedCommandsAndNeverAskForAnApply()
    {
        Assert.Equal(3, OnboardingGuideBuilder.Labs.Count);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => i.ToString()),
            OnboardingGuideBuilder.Labs.Select(l => l.Order));

        var steps = string.Join(" ", OnboardingGuideBuilder.Labs.SelectMany(l => l.Steps));
        Assert.Contains("pgc assess --demo", steps, StringComparison.Ordinal);
        Assert.Contains("pgc decision-pack --demo", steps, StringComparison.Ordinal);

        Assert.All(OnboardingGuideBuilder.Labs, lab =>
        {
            Assert.NotEmpty(lab.Steps);
            Assert.False(string.IsNullOrWhiteSpace(lab.Goal));
            Assert.False(string.IsNullOrWhiteSpace(lab.Evidence));
            Assert.Contains("no tenant change", lab.Safety, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void OwnersCoverEveryStandardModule()
    {
        foreach (var module in Enum.GetValues<ModuleKey>().Where(m => m != ModuleKey.Custom))
        {
            Assert.False(string.IsNullOrWhiteSpace(OnboardingGuideBuilder.OwnerFor(module)));
        }
    }
}
