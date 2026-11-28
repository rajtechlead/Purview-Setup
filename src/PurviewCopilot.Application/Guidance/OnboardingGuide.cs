using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Guidance;

/// <summary>One term a first-time operator must understand before changing a tenant.</summary>
public sealed record GlossaryTerm(string Term, string Meaning, string AppliesTo);

/// <summary>A stage of the recommended learning path for a new administrator.</summary>
public sealed record LearningStage(string Order, string Name, string Outcome, string Evidence);

/// <summary>
/// A hands-on exercise a new operator can complete with the demo tenant and the shipped CLI. Every
/// step uses a command or screen that exists, and no lab asks the reader to apply a change.
/// </summary>
public sealed record LabExercise(
    string Order,
    string Title,
    string Goal,
    IReadOnlyList<string> Steps,
    string Evidence,
    string Safety);

public sealed record GuidedRecommendation(
    string Id,
    string What,
    string Why,
    string Prerequisites,
    string Role,
    string Licence,
    string Impact,
    string Risk,
    string Evidence,
    string Recovery);

/// <summary>
/// The nine questions a novice asks before approving a change, answered from the recommendation,
/// the collected licences and the operation reversibility — not from free text that can drift away
/// from what the plan will actually do.
/// </summary>
public static class OnboardingGuideBuilder
{
    public static GuidedRecommendation Explain(Recommendation recommendation, TenantSnapshot? tenant = null)
    {
        ArgumentNullException.ThrowIfNull(recommendation);

        var irreversible = recommendation.Operations.Count(o => o.Reversibility == Reversibility.Irreversible);
        var deletions = recommendation.Operations.Count(o => o.Action == OperationAction.Delete);
        var targets = recommendation.Operations.Select(o => o.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var missing = MissingLicences(recommendation, tenant);

        return new GuidedRecommendation(
            recommendation.Id,
            recommendation.Title,
            string.IsNullOrWhiteSpace(recommendation.Rationale)
                ? "The assessment flagged this control."
                : recommendation.Rationale,
            PrerequisitesText(recommendation, tenant, missing),
            OwnerFor(recommendation.Module),
            LicenceText(recommendation, tenant, missing),
            ImpactText(recommendation, targets),
            RiskText(recommendation, irreversible, deletions),
            EvidenceText(recommendation),
            RecoveryText(recommendation, irreversible));
    }

    public static IReadOnlyList<GlossaryTerm> Glossary { get; } = new[]
    {
        new GlossaryTerm("Microsoft Purview", "The compliance and data-governance family covering classification, DLP, retention, audit and insider risk.", "Whole product"),
        new GlossaryTerm("Sensitivity label", "A persistent classification (for example Confidential) that can encrypt and mark content wherever it travels.", "Information protection"),
        new GlossaryTerm("Label policy", "The publishing rule that decides which users and workloads see which labels.", "Information protection"),
        new GlossaryTerm("Auto-labelling", "Server-side classification that applies a label without asking the user.", "Information protection"),
        new GlossaryTerm("DLP policy", "Rules that detect sensitive content and block, warn or audit its use.", "Data loss prevention"),
        new GlossaryTerm("Test mode", "A DLP policy that records matches without blocking; useful before enforcement, dangerous if left forever.", "Data loss prevention"),
        new GlossaryTerm("Retention policy", "A rule that keeps, deletes or disposes content after a period across chosen locations.", "Records management"),
        new GlossaryTerm("Disposition review", "A human decision step before content is permanently deleted.", "Records management"),
        new GlossaryTerm("Unified audit log", "The tenant-wide record of user and admin activity that every investigation depends on.", "Audit"),
        new GlossaryTerm("Insider risk policy", "Detects risky user behaviour such as mass download or exfiltration signals.", "Insider risk"),
        new GlossaryTerm("eDiscovery case", "A legal or investigation container for holds, searches and review sets.", "eDiscovery"),
        new GlossaryTerm("DSPM", "Data Security Posture Management: posture and risk views over data repositories and AI usage.", "DSPM"),
        new GlossaryTerm("Copilot governance", "Controls that decide which data Microsoft 365 Copilot may surface and how it is audited.", "Copilot governance"),
        new GlossaryTerm("Change plan", "The reviewable set of configuration operations with impact, backup and approval.", "Change management"),
        new GlossaryTerm("Quorum", "The minimum number of distinct approvers per stage before a plan can proceed.", "Change management"),
        new GlossaryTerm("Drift", "A configuration change that moved away from the approved baseline.", "Monitoring"),
        new GlossaryTerm("Reversibility", "Whether an operation can be undone from a configuration backup.", "Change management"),
        new GlossaryTerm("Greenfield", "A tenant with no Purview configuration yet, where a first-run baseline applies.", "Onboarding"),
        new GlossaryTerm("Brownfield", "An existing tenant with partial configuration, drift and debt to remediate incrementally.", "Onboarding")
    };

    public static IReadOnlyList<LearningStage> LearningPath { get; } = new[]
    {
        new LearningStage("1", "Collect evidence", "Understand what the tenant actually has before touching it.", "Assessment report"),
        new LearningStage("2", "Read the findings", "Separate critical exposure from cosmetic gaps.", "Findings with remediation"),
        new LearningStage("3", "Build a change plan", "Select only the operations you can explain and fund.", "Change impact pack"),
        new LearningStage("4", "Simulate and back up", "See the effect and capture a restore point.", "Simulation log and backup"),
        new LearningStage("5", "Approve", "Obtain the required quorum for each stage.", "Approval history"),
        new LearningStage("6", "Apply one phase", "Change a slice, then stop and verify.", "Execution log"),
        new LearningStage("7", "Verify and monitor", "Re-assess, compare with the baseline and watch for drift.", "Re-assessment and drift report")
    };

    public static IReadOnlyList<LabExercise> Labs { get; } = new[]
    {
        new LabExercise("1", "Read a demo tenant end to end",
            "Learn what the assessment actually collects before touching a real tenant.",
            new[]
            {
                "Run `pgc assess --demo` and open the generated report.",
                "In the desktop app, open the Assessment page and read each module score from highest risk down.",
                "Pick three failing controls and read their remediation text in the Findings list."
            },
            "The assessment report and your three chosen findings, with the module each belongs to.",
            "Uses the built-in demo snapshot only: no Graph or PowerShell call and no tenant change."),

        new LabExercise("2", "Interrogate one recommendation",
            "Practise answering what, why, prerequisites, role, licence, impact, risk, evidence and recovery.",
            new[]
            {
                "Run `pgc decision-pack --demo` to generate the decision pack for the demo tenant.",
                "Choose the recommendation with the highest risk and read all nine answers.",
                "Check the licence and role answers against the tenant snapshot; note anything you could not explain to an approver."
            },
            "The decision pack plus a short written rationale for the recommendation you chose.",
            "Read-only: generating the pack does not build, approve or apply a plan, so no tenant change is made."),

        new LabExercise("3", "Build a plan you would refuse to approve",
            "Recognise an unsafe plan by its targets, reversibility and missing rollback.",
            new[]
            {
                "From the demo assessment, create a change plan containing at least one update to existing configuration.",
                "Inspect each operation's target and reversibility, then run simulation mode and read the predicted effect.",
                "Write down the backup and rollback steps you would require, and leave the plan unapproved."
            },
            "The simulated plan, its operation list and your written rollback requirements.",
            "Stop before approval: the lab never applies a change, no tenant change is made, and it can be repeated safely in demo mode.")
    };

    public static string OwnerFor(ModuleKey module) => module switch
    {
        ModuleKey.InformationProtection or ModuleKey.SensitivityLabels or ModuleKey.AutoLabeling
            or ModuleKey.DataClassification => "Information Protection Administrator",
        ModuleKey.DataLossPrevention or ModuleKey.EndpointDlp => "Data Security Administrator",
        ModuleKey.Audit or ModuleKey.RecordsManagement or ModuleKey.DataLifecycle
            or ModuleKey.CommunicationCompliance or ModuleKey.EDIscovery => "Compliance Manager",
        ModuleKey.InsiderRisk => "Insider Risk Administrator",
        ModuleKey.CopilotGovernance or ModuleKey.AiGovernance => "AI Governance Lead",
        ModuleKey.ComplianceManager or ModuleKey.Dspm => "Compliance Manager",
        _ => "Purview Administrator"
    };

    private static IReadOnlyList<string> MissingLicences(Recommendation recommendation, TenantSnapshot? tenant)
    {
        if (tenant is null || recommendation.RequiredLicenses.Count == 0)
        {
            return Array.Empty<string>();
        }

        return recommendation.RequiredLicenses
            .Where(licence => !tenant.HasLicenseContaining(licence))
            .ToArray();
    }

    private static string PrerequisitesText(Recommendation recommendation, TenantSnapshot? tenant, IReadOnlyList<string> missing)
    {
        if (missing.Count > 0)
        {
            return $"Blocked: the tenant has no licence containing {string.Join(", ", missing)}. Obtain it or mark the control as out of scope.";
        }

        if (recommendation.RequiredLicenses.Count > 0 && tenant is null)
        {
            return $"Confirm the tenant holds {string.Join(", ", recommendation.RequiredLicenses)}; no snapshot was supplied to check.";
        }

        return recommendation.RequiredLicenses.Count > 0
            ? $"Licence confirmed ({string.Join(", ", recommendation.RequiredLicenses)}). Run an assessment so the change targets current configuration."
            : "No licence requirement; run an assessment so the change targets current configuration.";
    }

    private static string LicenceText(Recommendation recommendation, TenantSnapshot? tenant, IReadOnlyList<string> missing)
    {
        if (recommendation.RequiredLicenses.Count == 0)
        {
            return "Included in the base compliance SKU used by this control.";
        }

        if (tenant is null)
        {
            return string.Join(", ", recommendation.RequiredLicenses);
        }

        return missing.Count == 0
            ? $"{string.Join(", ", recommendation.RequiredLicenses)} — present in the tenant"
            : $"{string.Join(", ", recommendation.RequiredLicenses)} — missing {string.Join(", ", missing)}";
    }

    private static string ImpactText(Recommendation recommendation, IReadOnlyList<string> targets)
    {
        if (recommendation.Operations.Count == 0)
        {
            return "No configuration operation is attached; this is guidance only.";
        }

        var actions = recommendation.Operations
            .GroupBy(o => o.Action)
            .Select(g => $"{g.Key} ×{g.Count()}");
        return $"{recommendation.Operations.Count} operation(s) [{string.Join(", ", actions)}] on {targets.Count} target(s): {string.Join(", ", targets.Take(4))}{(targets.Count > 4 ? "…" : string.Empty)}.";
    }

    private static string RiskText(Recommendation recommendation, int irreversible, int deletions)
    {
        var risk = $"Change risk {recommendation.ChangeRisk}, effort {recommendation.Effort}.";
        if (irreversible == 0)
        {
            return risk + " Every operation is restorable from a configuration backup.";
        }

        return risk + $" {irreversible} operation(s) are irreversible and {deletions} delete configuration; they need a written risk acceptance.";
    }

    private static string EvidenceText(Recommendation recommendation) =>
        $"Keep the assessment finding for {recommendation.Id}, the simulation output and the post-change re-assessment that shows the control passing.";

    private static string RecoveryText(Recommendation recommendation, int irreversible) =>
        irreversible == 0
            ? "A pre-phase backup restores the previous configuration; re-run the assessment afterwards to confirm."
            : "Configuration backup restores policy, not deleted content. Record what cannot be restored before approval, and follow the disposition or legal-hold process.";
}
