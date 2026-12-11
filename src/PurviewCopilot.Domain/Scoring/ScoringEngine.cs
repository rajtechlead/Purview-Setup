using PurviewCopilot.Domain;

namespace PurviewCopilot.Domain.Scoring;

/// <summary>
/// Deterministic, testable scoring. No I/O, no randomness: the same findings always
/// produce the same scores, which is required for auditability of report output.
/// </summary>
public static class ScoringEngine
{
    public const double PassPoints = 100;
    public const double WarningPoints = 60;
    public const double FailPoints = 0;

    private static readonly ModuleKey[] SecurityModules =
    {
        ModuleKey.InformationProtection, ModuleKey.SensitivityLabels, ModuleKey.DataLossPrevention,
        ModuleKey.EndpointDlp, ModuleKey.Audit, ModuleKey.InsiderRisk
    };

    private static readonly ModuleKey[] GovernanceModules =
    {
        ModuleKey.DataLifecycle, ModuleKey.RecordsManagement, ModuleKey.Dspm,
        ModuleKey.ComplianceManager, ModuleKey.AiGovernance, ModuleKey.CopilotGovernance,
        ModuleKey.DataClassification
    };

    private static readonly ModuleKey[] ComplianceModules =
    {
        ModuleKey.DataLossPrevention, ModuleKey.CommunicationCompliance, ModuleKey.EDIscovery,
        ModuleKey.RecordsManagement, ModuleKey.Audit, ModuleKey.DataLifecycle
    };

    private static readonly ModuleKey[] AiModules =
    {
        ModuleKey.AiGovernance, ModuleKey.Dspm, ModuleKey.CopilotGovernance
    };

    private static readonly ModuleKey[] CopilotModules =
    {
        ModuleKey.SensitivityLabels, ModuleKey.DataLossPrevention, ModuleKey.Audit,
        ModuleKey.AiGovernance, ModuleKey.CopilotGovernance, ModuleKey.DataClassification
    };

    public static ScoreSet Compute(
        IEnumerable<Finding> findings,
        IReadOnlyDictionary<ModuleKey, double>? weights = null)
    {
        var list = findings as IReadOnlyCollection<Finding> ?? findings.ToList();
        var modules = Enum.GetValues<ModuleKey>().Select(module => ScoreModule(module, list)).ToList();
        var overall = Weighted(Enum.GetValues<ModuleKey>(), modules, weights);

        return new ScoreSet(
            Security: Weighted(SecurityModules, modules, weights),
            Governance: Weighted(GovernanceModules, modules, weights),
            Compliance: Weighted(ComplianceModules, modules, weights),
            Maturity: overall,
            MaturityLevel: MaturityFor(overall),
            Risk: ComputeRisk(list),
            AiGovernance: Weighted(AiModules, modules, weights),
            CopilotReadiness: Weighted(CopilotModules, modules, weights),
            Overall: overall,
            Modules: modules);
    }

    /// <summary>One module row. A module with no assessed findings scores zero, not "missing".</summary>
    private static ModuleScore ScoreModule(ModuleKey module, IReadOnlyCollection<Finding> list)
    {
        var moduleFindings = list
            .Where(f => f.Module == module && f.Status != FindingStatus.NotAssessed)
            .ToList();

        if (moduleFindings.Count == 0)
        {
            return new ModuleScore(module, 0, 0, 0, 0, 0);
        }

        var points = moduleFindings.Sum(f => f.Status switch
        {
            FindingStatus.Pass => PassPoints,
            FindingStatus.Warning => WarningPoints,
            _ => FailPoints
        });

        return new ModuleScore(
            module,
            Math.Round(points / moduleFindings.Count, 2),
            moduleFindings.Count,
            moduleFindings.Count(f => f.Status == FindingStatus.Pass),
            moduleFindings.Count(f => f.Status == FindingStatus.Warning),
            moduleFindings.Count(f => f.Status == FindingStatus.Fail));
    }

    /// <summary>Average of the assessed modules, weighted. An empty set or zero weight gives 0.</summary>
    private static double Weighted(
        IEnumerable<ModuleKey> keys,
        IReadOnlyList<ModuleScore> modules,
        IReadOnlyDictionary<ModuleKey, double>? weights)
    {
        var considered = keys
            .Select(k => modules.First(m => m.Module == k))
            .Where(m => m.Assessed > 0)
            .ToList();

        if (considered.Count == 0)
        {
            return 0;
        }

        var totalWeight = considered.Sum(m => weights?.GetValueOrDefault(m.Module, 1.0) ?? 1.0);
        if (totalWeight <= 0)
        {
            return 0;
        }

        return Math.Round(
            considered.Sum(m => m.Score * (weights?.GetValueOrDefault(m.Module, 1.0) ?? 1.0)) / totalWeight,
            2);
    }

    private static MaturityLevel MaturityFor(double score) => score switch
    {
        >= 85 => MaturityLevel.Optimized,
        >= 70 => MaturityLevel.Managed,
        >= 50 => MaturityLevel.Defined,
        >= 30 => MaturityLevel.Developing,
        _ => MaturityLevel.Initial
    };

    /// <summary>
    /// Risk exposure 0–100 where higher is worse. Weighted per open finding by severity;
    /// warnings count at 40% of a failure. Capped so a single finding cannot saturate the score.
    /// </summary>
    public static double ComputeRisk(IEnumerable<Finding> findings)
    {
        double exposure = 0;

        foreach (var finding in findings)
        {
            if (finding.Status is FindingStatus.Pass or FindingStatus.NotAssessed) continue;

            var severityWeight = finding.Severity switch
            {
                Severity.Critical => 25,
                Severity.High => 15,
                Severity.Medium => 8,
                Severity.Low => 3,
                _ => 1
            };

            exposure += severityWeight * (finding.Status == FindingStatus.Warning ? 0.4 : 1.0);
        }

        return Math.Round(Math.Min(100, exposure), 2);
    }
}
