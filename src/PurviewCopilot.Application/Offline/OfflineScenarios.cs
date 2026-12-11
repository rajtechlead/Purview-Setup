using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Offline;

/// <summary>Which guided setup path the scenario demonstrates.</summary>
public enum OfflineSetupPath
{
    Greenfield,
    Brownfield,
    ModuleBased
}

/// <summary>
/// A built-in synthetic tenant. Every value is fixed, so an assessment, plan or checklist built
/// from it is reproducible and never depends on a network, tenant or credential.
/// </summary>
public sealed record OfflineScenario(
    string Id,
    string Name,
    OfflineSetupPath Path,
    string Summary,
    TenantSnapshot Snapshot,
    IReadOnlyList<ModuleKey> Modules)
{
    /// <summary>Always true; there is no constructor for live data here.</summary>
    public bool IsSynthetic => true;

    public string Label => OfflineScenarios.SyntheticLabel;

    public string ModuleSummary => Modules.Count == 0
        ? "All modules"
        : string.Join(", ", Modules.Select(OfflineScenarios.DisplayName));
}

/// <summary>
/// The offline-first catalogue: an empty tenant, a partially configured tenant, a mature tenant and
/// per-module focus scenarios. Snapshots carry a fixed collection time and a synthetic name so no
/// screen can present them as live evidence.
/// </summary>
public static class OfflineScenarios
{
    public const string SyntheticLabel =
        "Synthetic scenario data — no tenant, network, certificate or credential was used.";

    /// <summary>Fixed so repeated runs produce identical evidence.</summary>
    public static readonly DateTimeOffset SyntheticCollectedUtc =
        new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    // Declared before All, because Build reads the names and static fields run in order.
    private static readonly Dictionary<ModuleKey, string> DisplayNames = new()
    {
        [ModuleKey.InformationProtection] = "Information Protection",
        [ModuleKey.SensitivityLabels] = "Sensitivity Labels",
        [ModuleKey.AutoLabeling] = "Auto-labelling",
        [ModuleKey.DataLossPrevention] = "Data Loss Prevention",
        [ModuleKey.EndpointDlp] = "Endpoint DLP",
        [ModuleKey.DataClassification] = "Data Classification",
        [ModuleKey.RecordsManagement] = "Records Management",
        [ModuleKey.DataLifecycle] = "Data Lifecycle",
        [ModuleKey.InsiderRisk] = "Insider Risk",
        [ModuleKey.CommunicationCompliance] = "Communication Compliance",
        [ModuleKey.EDIscovery] = "eDiscovery",
        [ModuleKey.Dspm] = "DSPM",
        [ModuleKey.ComplianceManager] = "Compliance Manager",
        [ModuleKey.AiGovernance] = "AI Governance",
        [ModuleKey.CopilotGovernance] = "Copilot Governance",
    };

    /// <summary>One clearer per module group. Two modules that share signals share a clearer.</summary>
    private static readonly Dictionary<ModuleKey, Action<TenantSnapshot>> Clearers = new()
    {
        [ModuleKey.InformationProtection] = ClearLabels,
        [ModuleKey.SensitivityLabels] = ClearLabels,
        [ModuleKey.AutoLabeling] = ClearAutoLabeling,
        [ModuleKey.DataLossPrevention] = ClearDlp,
        [ModuleKey.EndpointDlp] = ClearDlp,
        [ModuleKey.DataLifecycle] = ClearRetention,
        [ModuleKey.RecordsManagement] = ClearRetention,
        [ModuleKey.Audit] = ClearAudit,
        [ModuleKey.InsiderRisk] = ClearInsiderRisk,
        [ModuleKey.CommunicationCompliance] = ClearCommunicationCompliance,
        [ModuleKey.EDIscovery] = ClearEdiscovery,
        [ModuleKey.Dspm] = ClearDspm,
        [ModuleKey.AiGovernance] = ClearAiGovernance,
        [ModuleKey.CopilotGovernance] = ClearAiGovernance
    };

    public static IReadOnlyList<OfflineScenario> All { get; } = Build();

    public static OfflineScenario? Find(string id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Builds a module-focused scenario over the partially configured baseline.</summary>
    public static OfflineScenario ForModule(ModuleKey module)
    {
        var snapshot = PartialTenant("module", module);
        ClearModule(snapshot, module);

        return new OfflineScenario(
            $"module-{module.ToString().ToLowerInvariant()}",
            $"{DisplayName(module)} module focus",
            OfflineSetupPath.ModuleBased,
            $"A partially configured tenant with {DisplayName(module)} deliberately left at zero, so the generated plan targets that module's controls.",
            snapshot,
            new[] { module });
    }

    private static IReadOnlyList<OfflineScenario> Build()
    {
        var empty = EmptyTenant();

        var partial = PartialTenant("brownfield");
        var mature = MatureTenant();

        return new[]
        {
            new OfflineScenario(
                "greenfield-empty",
                "Greenfield — empty tenant",
                OfflineSetupPath.Greenfield,
                "A new tenant with licences but no Purview configuration. Start from the foundation controls.",
                empty,
                Array.Empty<ModuleKey>()),
            new OfflineScenario(
                "brownfield-partial",
                "Brownfield — partially configured",
                OfflineSetupPath.Brownfield,
                "Audit is on and a few policies exist, but enforcement, coverage and retention are incomplete.",
                partial,
                Array.Empty<ModuleKey>()),
            new OfflineScenario(
                "brownfield-mature",
                "Brownfield — mature and complex",
                OfflineSetupPath.Brownfield,
                "A mature deployment with the remaining gaps concentrated in browser DLP, AI governance, premium eDiscovery and disposition.",
                mature,
                Array.Empty<ModuleKey>()),
            ForModule(ModuleKey.DataLossPrevention),
            ForModule(ModuleKey.InsiderRisk),
            ForModule(ModuleKey.DataLifecycle),
            ForModule(ModuleKey.AiGovernance)
        };
    }

    private static TenantSnapshot EmptyTenant() => new()
    {
        TenantId = "00000000-0000-0000-0000-000000000101",
        TenantName = "greenfield-sample (synthetic scenario)",
        TenantDomain = "greenfield-sample.example",
        CollectedUtc = SyntheticCollectedUtc,
        UsersEnabled = 25,
        Guests = 0,
        Groups = 4,
        ServicePrincipals = 2,
        Licenses = new[]
        {
            new LicenseSku("SPE_E3", 25, 25),
            new LicenseSku("PURVIEW_DSPM", 0, 0)
        },
        SecureScorePercent = 0,
        ComplianceScorePercent = 0,
        Warnings = new[] { SyntheticLabel }
    };

    private static TenantSnapshot PartialTenant(string id, ModuleKey? cleared = null)
    {
        var snapshot = new TenantSnapshot
        {
            TenantId = $"00000000-0000-0000-0000-0000000002{(cleared is null ? "01" : ((int)cleared.Value).ToString("00"))}",
            TenantName = cleared is null
                ? "brownfield-sample (synthetic scenario)"
                : $"{DisplayName(cleared.Value)}-sample (synthetic scenario)",
            TenantDomain = "brownfield-sample.example",
            CollectedUtc = SyntheticCollectedUtc,
            UsersEnabled = 420,
            Guests = 65,
            Groups = 120,
            ServicePrincipals = 28,
            AppRegistrationsWithSecrets = 3,
            GlobalAdministrators = 4,
            ConditionalAccessPolicies = 6,
            MfaRegistrationPercent = 72.5,
            PimEnabled = false,
            SecureScorePercent = 51.0,
            ComplianceScorePercent = 44.0,
            DefenderSignalsCollected = true,
            DefenderActiveIncidents = 4,
            DefenderHighSeverityIncidents = 2,
            ExchangeMailboxes = 410,
            SharePointSites = 180,
            OneDriveAccounts = 390,
            TeamsCount = 48,
            Licenses = new[]
            {
                new LicenseSku("SPE_E3", 350, 420),
                new LicenseSku("SPE_E5", 70, 80),
                new LicenseSku("COPILOT_M365", 25, 40),
                new LicenseSku("PURVIEW_DSPM", 0, 40)
            },
            UnifiedAuditEnabled = true,
            AuditRetentionDays = 90,
            AuditAlertPolicyCount = 1,
            SensitivityLabelCount = 2,
            LabelPolicyCount = 1,
            AutoLabelingRuleCount = 0,
            LabelEncryptionInUse = false,
            TrainableClassifierCount = 0,
            CustomSensitiveInfoTypeCount = 0,
            DlpPolicyCount = 1,
            DlpEnforcedCount = 0,
            EndpointDlpEnabled = false,
            DevicesOnboarded = 40,
            BrowserDlpEnabled = false,
            RetentionPolicyCount = 1,
            RetentionLabelCount = 1,
            RetentionCoversAllLocations = false,
            DispositionReviewEnabled = false,
            RegulatoryRecordsEnabled = false,
            InsiderRiskPolicyCount = 0,
            CommunicationCompliancePolicyCount = 0,
            EdiscoveryCaseCount = 0,
            EdiscoveryPremiumEnabled = false,
            DspmEnabled = false,
            DspmForAiEnabled = false,
            DspmSignalsCollected = false,
            AiGovernancePolicyConfigured = false,
            CopilotLicenses = 25,
            CopilotGovernanceControls = 0,
            Warnings = new[] { SyntheticLabel }
        };

        if (cleared is not null) ClearModule(snapshot, cleared.Value);
        return snapshot;
    }

    private static TenantSnapshot MatureTenant() => new()
    {
        TenantId = "00000000-0000-0000-0000-000000000301",
        TenantName = "mature-sample (synthetic scenario)",
        TenantDomain = "mature-sample.example",
        CollectedUtc = SyntheticCollectedUtc,
        UsersEnabled = 2400,
        Guests = 480,
        Groups = 610,
        ServicePrincipals = 190,
        AppRegistrationsWithSecrets = 4,
        GlobalAdministrators = 5,
        ConditionalAccessPolicies = 18,
        MfaRegistrationPercent = 98.2,
        PimEnabled = true,
        SecureScorePercent = 82.4,
        ComplianceScorePercent = 79.0,
        DefenderSignalsCollected = true,
        DefenderActiveIncidents = 1,
        DefenderHighSeverityIncidents = 0,
        ExchangeMailboxes = 2320,
        SharePointSites = 940,
        OneDriveAccounts = 2290,
        TeamsCount = 260,
        Licenses = new[]
        {
            new LicenseSku("SPE_E3", 900, 1200),
            new LicenseSku("SPE_E5", 1100, 1200),
            new LicenseSku("COPILOT_M365", 700, 800),
            new LicenseSku("PURVIEW_DSPM", 200, 300)
        },
        UnifiedAuditEnabled = true,
        AuditRetentionDays = 730,
        AuditAlertPolicyCount = 6,
        SensitivityLabelCount = 9,
        LabelPolicyCount = 3,
        AutoLabelingRuleCount = 5,
        LabelEncryptionInUse = true,
        TrainableClassifierCount = 4,
        CustomSensitiveInfoTypeCount = 6,
        DlpPolicyCount = 8,
        DlpEnforcedCount = 7,
        EndpointDlpEnabled = true,
        DevicesOnboarded = 1850,
        BrowserDlpEnabled = false,
        RetentionPolicyCount = 6,
        RetentionLabelCount = 12,
        RetentionCoversAllLocations = true,
        DispositionReviewEnabled = false,
        RegulatoryRecordsEnabled = true,
        InsiderRiskPolicyCount = 3,
        InsiderRiskAnonymized = true,
        CommunicationCompliancePolicyCount = 2,
        EdiscoveryCaseCount = 4,
        EdiscoveryPremiumEnabled = false,
        DspmEnabled = true,
        DspmForAiEnabled = false,
        DspmSignalsCollected = true,
        AiGovernancePolicyConfigured = false,
        CopilotLicenses = 700,
        CopilotGovernanceControls = 2,
        Warnings = new[] { SyntheticLabel }
    };

    /// <summary>Zeroes the signals owned by one module so a module-focused plan has real gaps.</summary>
    private static void ClearModule(TenantSnapshot s, ModuleKey module)
    {
        if (Clearers.TryGetValue(module, out var clear))
        {
            clear(s);
        }
    }

    private static void ClearLabels(TenantSnapshot s)
    {
        s.SensitivityLabelCount = 0;
        s.LabelPolicyCount = 0;
        s.LabelEncryptionInUse = false;
    }

    private static void ClearAutoLabeling(TenantSnapshot s) => s.AutoLabelingRuleCount = 0;

    private static void ClearDlp(TenantSnapshot s)
    {
        s.DlpPolicyCount = 0;
        s.DlpEnforcedCount = 0;
        s.EndpointDlpEnabled = false;
        s.BrowserDlpEnabled = false;
    }

    private static void ClearRetention(TenantSnapshot s)
    {
        s.RetentionPolicyCount = 0;
        s.RetentionLabelCount = 0;
        s.RetentionCoversAllLocations = false;
        s.DispositionReviewEnabled = false;
    }

    private static void ClearAudit(TenantSnapshot s)
    {
        s.UnifiedAuditEnabled = false;
        s.AuditRetentionDays = 0;
        s.AuditAlertPolicyCount = 0;
    }

    private static void ClearInsiderRisk(TenantSnapshot s) => s.InsiderRiskPolicyCount = 0;

    private static void ClearCommunicationCompliance(TenantSnapshot s) =>
        s.CommunicationCompliancePolicyCount = 0;

    private static void ClearEdiscovery(TenantSnapshot s)
    {
        s.EdiscoveryCaseCount = 0;
        s.EdiscoveryPremiumEnabled = false;
    }

    private static void ClearDspm(TenantSnapshot s)
    {
        s.DspmEnabled = false;
        s.DspmForAiEnabled = false;
    }

    private static void ClearAiGovernance(TenantSnapshot s)
    {
        s.AiGovernancePolicyConfigured = false;
        s.CopilotGovernanceControls = 0;
    }

    internal static string DisplayName(ModuleKey module) =>
        DisplayNames.TryGetValue(module, out var name) ? name : module.ToString();
}
