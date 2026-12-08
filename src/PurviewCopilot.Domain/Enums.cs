namespace PurviewCopilot.Domain;

/// <summary>Purview capability areas exposed as independent modules.</summary>
public enum ModuleKey
{
    InformationProtection = 1,
    SensitivityLabels,
    AutoLabeling,
    DataLossPrevention,
    EndpointDlp,
    DataClassification,
    RecordsManagement,
    DataLifecycle,
    Audit,
    InsiderRisk,
    CommunicationCompliance,
    EDIscovery,
    Dspm,
    ComplianceManager,
    AiGovernance,
    CopilotGovernance,

    /// <summary>External module loaded from the plugins folder; rules and descriptor come from the plugin.</summary>
    Custom = 99
}

public enum Severity
{
    Info = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public enum FindingStatus
{
    NotAssessed = 0,
    Pass,
    Warning,
    Fail
}

public enum MaturityLevel
{
    Initial = 1,
    Developing = 2,
    Defined = 3,
    Managed = 4,
    Optimized = 5
}

public enum DeploymentMode
{
    AssessmentOnly = 0,
    GuidedDeployment,
    OneClickRecommended,
    Custom,
    Expert,
    Greenfield,
    Brownfield
}

/// <summary>
/// How far an operation can be undone. A backup restores updated configuration; a deletion cannot
/// be reconstructed from configuration alone and needs an explicit risk decision.
/// </summary>
public enum Reversibility
{
    Reversible = 0,
    Restorable,
    Irreversible
}

public enum OperationAction
{
    NoOp = 0,
    Create,
    Update,
    Delete,
    Validate
}

public enum ApprovalState
{
    Draft = 0,
    PendingSecurity,
    PendingCompliance,
    PendingCab,
    Approved,
    Rejected,
    Applied,
    RolledBack
}

public enum ApprovalStage
{
    Security = 0,
    Compliance,
    Cab
}

/// <summary>
/// Which approval stage an invited approver's role decides. A role decides one stage: a business
/// owner belongs to CAB, so their approval cannot satisfy the security gate. The roles are the
/// recommended approver roles from SeparationOfDuties, mapped so each stage has at least one owner.
/// </summary>
public static class ApprovalRoleStage
{
    private static readonly Dictionary<string, ApprovalStage> ByRole = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Risk Officer"] = ApprovalStage.Security,
        ["Compliance Officer"] = ApprovalStage.Compliance,
        ["Change Manager"] = ApprovalStage.Cab,
        ["CAB Member"] = ApprovalStage.Cab,
        ["Governance Officer"] = ApprovalStage.Cab,
        ["Business Owner"] = ApprovalStage.Cab
    };

    /// <summary>The stage this role decides, or null when the role is not an approver role.</summary>
    public static ApprovalStage? For(string? role) =>
        string.IsNullOrWhiteSpace(role) ? null : ByRole.GetValueOrDefault(role.Trim());

    public static IReadOnlyList<string> RolesFor(ApprovalStage stage) =>
        ByRole.Where(pair => pair.Value == stage).Select(pair => pair.Key).ToArray();

    /// <summary>The stage as the page, the mail and the audit log write it.</summary>
    public static string Label(ApprovalStage stage) => stage == ApprovalStage.Cab ? "CAB" : stage.ToString();

    /// <summary>The roles that may decide a stage, in words a mail recipient and an operator can read.</summary>
    public static string Describe(ApprovalStage stage) => string.Join(", ", RolesFor(stage));
}

public enum ApprovalDecision
{
    Approve = 0,
    Reject,
    RequestChanges
}

public enum AiRedactionMode
{
    Redact = 0,
    Tokenize,
    Mask,
    Block
}

public enum SensitiveCategory
{
    Pii = 0,
    Secret,
    Credential,
    TenantIdentifier,
    CustomerData,
    Financial
}

public enum AiProviderKind
{
    OpenAi = 0,
    AzureOpenAi,
    Anthropic,
    Gemini,
    DeepSeek,
    Grok,
    OpenRouter,
    Ollama,
    LmStudio,
    OpenWebUi,
    Custom
}

public enum ReportType
{
    Full = 0,
    Executive,
    Governance,
    Security,
    Compliance,
    Remediation
}

public enum ReportFormat
{
    Html = 0,
    Json,
    Csv,
    Markdown,
    Pdf,
    Docx,
    Xlsx
}

public enum CloudEnvironment
{
    Commercial = 0,
    Gcc,
    GccHigh,
    Dod
}

/// <summary>
/// The seven local workstation roles, deliberately identical to the collaboration service's
/// application roles so the desktop and the service grant the same names. The numeric values of
/// the original four are unchanged (Viewer 0, Operator 1, Approver 2, application administrator 3)
/// so tenant profiles written before this alignment still load with the same role.
/// </summary>
public enum UserRole
{
    Viewer = 0,
    Operator = 1,
    Approver = 2,

    /// <summary>Formerly serialized as <c>Administrator</c> at value 3.</summary>
    ApplicationAdministrator = 3,

    Analyst = 4,
    Designer = 5,
    Auditor = 6
}

public enum CertificateAlgorithm
{
    Rsa2048 = 0,
    Rsa3072,
    Rsa4096,
    EccP256,
    EccP384
}

public enum ProvisioningEnvironment
{
    Production = 0,
    Lab
}

/// <summary>Ordered delivery phases for a production change plan.</summary>
public enum DeploymentPhase
{
    Discovery = 1,
    MonitoringAndAudit,
    InformationProtection,
    DataLossPrevention,
    RecordsManagement,
    InsiderRiskAndAi
}

public enum PhaseStatus
{
    NotStarted = 0,
    Simulated,
    AwaitingApproval,
    Approved,
    BackedUp,
    Executing,
    Executed,
    Validated,
    Failed,
    Paused,
    RolledBack
}

public enum ActionStatus
{
    Open = 0,
    InProgress,
    Blocked,
    Done
}

public enum DriftKind
{
    Configuration = 0,
    Security,
    Compliance,
    Governance
}
