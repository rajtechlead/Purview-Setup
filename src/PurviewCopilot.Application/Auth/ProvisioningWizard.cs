using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Auth;

/// <summary>Everything the provisioning step needs that the wizard does not decide itself.</summary>
public sealed record ProvisioningWizardInputs(
    string TenantId,
    string DisplayName,
    CertificateAlgorithm Algorithm,
    ProvisioningEnvironment Environment,
    IReadOnlyList<string> Owners,
    bool DryRun,
    bool AcknowledgeLongLivedCertificate,
    AuthConfiguration BootstrapAuth,
    string Operator,
    int CertificateMonths,
    int SecretMonths);

/// <summary>
/// WPF-free state of the plug-and-play authentication wizard: the credential method and lifetime,
/// the administrator sign-in and permission-review gates, and the request that may be provisioned.
/// The Settings view model only mirrors these values, so the rules are testable without a window.
/// </summary>
public sealed class ProvisioningWizard
{
    public const int DefaultMonths = 12;

    public AuthMode Mode { get; private set; } = AuthMode.Certificate;
    public int Months { get; private set; } = DefaultMonths;
    public bool AdministratorSignedIn { get; private set; }
    public bool PermissionsReviewed { get; private set; }

    public bool UsesCertificate => Mode == AuthMode.Certificate;

    /// <summary>Both gates must be satisfied; changing the method re-arms the permission review.</summary>
    public bool CanProvision => AdministratorSignedIn && PermissionsReviewed;

    public IReadOnlyList<int> Durations => UsesCertificate
        ? AuthenticationProvisioningService.SupportedValidityMonths
        : AuthenticationProvisioningService.SupportedSecretMonths;

    /// <summary>A client secret is lab-only by policy, so the environment follows the method.</summary>
    public ProvisioningEnvironment EnvironmentFor(ProvisioningEnvironment selected) =>
        UsesCertificate ? selected : ProvisioningEnvironment.Lab;

    public string Summary =>
        $"{(UsesCertificate ? "Certificate" : "Client secret")} authentication · {Months}-month credential · " +
        $"{GraphPermissionManifest.Names.Count} read-only Microsoft Graph app roles plus the approval mailbox " +
        $"send/read permissions assigned with admin consent, and delegated {InteractiveAdminScopes.Describe()} " +
        $"consented by the administrator sign-in that creates the app" +
        (UsesCertificate ? "." : ", lab environment only.");

    /// <summary>Selects the method and keeps the lifetime on a value the new method supports.</summary>
    public bool SelectMode(AuthMode mode)
    {
        if (mode == Mode) return false;

        Mode = mode;
        if (!Durations.Contains(Months)) Months = DefaultMonths;
        PermissionsReviewed = false;
        AdministratorSignedIn = false;
        return true;
    }

    /// <summary>Only a lifetime the current method allows is accepted.</summary>
    public bool SelectMonths(int months)
    {
        if (!Durations.Contains(months) || months == Months) return false;

        Months = months;
        return true;
    }

    public bool MarkAdministratorSignedIn(bool signedIn)
    {
        if (signedIn == AdministratorSignedIn) return false;

        AdministratorSignedIn = signedIn;
        return true;
    }

    public bool ReviewPermissions(bool reviewed)
    {
        if (reviewed == PermissionsReviewed) return false;

        PermissionsReviewed = reviewed;
        return true;
    }

    /// <summary>
    /// Builds the provisioning request, or throws when the gates are not satisfied. The lifetime is
    /// taken from the selected method so a request can never mix the two.
    /// </summary>
    public ProvisioningRequest CreateRequest(ProvisioningWizardInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!CanProvision)
        {
            throw new InvalidOperationException(
                "An administrator must sign in and the permission review must be confirmed before provisioning.");
        }

        return new ProvisioningRequest(
            inputs.TenantId.Trim(),
            inputs.DisplayName.Trim(),
            Mode,
            inputs.Algorithm,
            UsesCertificate ? Months : inputs.CertificateMonths,
            UsesCertificate ? inputs.SecretMonths : Months,
            EnvironmentFor(inputs.Environment),
            inputs.Owners,
            inputs.DryRun,
            inputs.AcknowledgeLongLivedCertificate,
            inputs.BootstrapAuth,
            inputs.Operator);
    }
}
