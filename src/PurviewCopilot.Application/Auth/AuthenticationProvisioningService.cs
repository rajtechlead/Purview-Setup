using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Auth;

/// <summary>Safety evidence required before an authentication provisioning request may write.</summary>
public sealed record ProvisioningAuthorization(
    TenantEnvironment Environment,
    DisclaimerAcceptance? Disclaimer,
    ProductionConfirmation? ProductionConfirmed);

/// <summary>
/// Guided onboarding: creates the Entra application, service principal,
/// certificate or lab secret, owners and Graph consent, then validates the resulting credential.
/// Dry run performs every check and returns the plan and rollback script without changing the tenant.
/// A live run fails closed unless the disclaimer and production-use gate allows the tenant.
/// </summary>
public sealed class AuthenticationProvisioningService
{
    /// <summary>Step state for work that has not run yet.</summary>
    private const string PlannedState = "planned";

    public static readonly int[] SupportedValidityMonths = CertificateLifecyclePolicy.SupportedValidityMonths;
    public static readonly int[] SupportedSecretMonths = ClientSecretPolicy.SupportedMonths;

    private readonly IAuthenticationProvisioningGateway _gateway;
    private readonly ICertificateService _certificates;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public AuthenticationProvisioningService(
        IAuthenticationProvisioningGateway gateway,
        ICertificateService certificates,
        IAuditLog audit,
        IClock clock)
    {
        _gateway = gateway;
        _certificates = certificates;
        _audit = audit;
        _clock = clock;
    }
    /// <summary>Dry run: every step is planned, and nothing is written to the tenant.</summary>
    private async Task<ProvisioningResult> PlanOnlyAsync(
        ProvisioningRequest request,
        CancellationToken cancellationToken)
    {
        await SafeAuditAsync(request.Operator, "AuthProvisioningDryRun", request.TenantId,
            $"Mode={request.Mode}; Algorithm={request.Algorithm}; Months={request.CertificateMonths}", cancellationToken)
            .ConfigureAwait(false);

        return new ProvisioningResult(
            true,
            "Dry run complete. No tenant change was made.",
            null, null, null, null, null,
            BuildRollbackScript(request, "<application-object-id>", "<service-principal-id>", "<thumbprint>"),
            PlannedSteps(request));
    }

    /// <summary>The planned step list a dry run shows.</summary>
    private static List<ProvisioningStep> PlannedSteps(ProvisioningRequest request) =>
    [
        new ProvisioningStep("Validate request", PlannedState, "Validity and environment checks passed."),
        new ProvisioningStep("Create application", PlannedState, $"Display name '{request.DisplayName}', single tenant."),
        new ProvisioningStep("Create service principal", PlannedState, "Enterprise application and service principal."),
        request.Mode == AuthMode.ClientSecret
            ? new ProvisioningStep("Create client secret", PlannedState, $"{request.SecretMonths}-month secret; lab only; DPAPI at rest.")
            : new ProvisioningStep("Create certificate", PlannedState, $"{request.Algorithm}, {request.CertificateMonths} months, CurrentUser\\My, uploaded as keyCredentials."),
        new ProvisioningStep("Assign owners", PlannedState,
            request.Owners.Count == 0 ? "No additional owners." : string.Join(", ", request.Owners)),
        new ProvisioningStep("Grant Graph permissions", PlannedState,
            $"{string.Join(", ", GraphPermissionManifest.ProvisionedNames)} with admin consent (app roles resolved against the tenant's Graph service principal)."),
        new ProvisioningStep("Validate authentication", PlannedState, "Acquire a token and read the organization object.")
    ];

    /// <summary>
    /// Creating an app registration, credential and consent writes to the tenant. A live run must
    /// pass the same disclaimer gate as a deployment phase; a dry run writes nothing.
    /// </summary>
    private void EnsureProductionUseAllowed(
        ProvisioningRequest request,
        ProvisioningAuthorization? authorization,
        ProductionConfirmation? attemptConfirmation)
    {
        if (request.DryRun) return;

        var productionUse = DisclaimerPolicy.Evaluate(
            authorization?.Disclaimer,
            authorization?.Environment ?? TenantEnvironment.Unknown,
            attemptConfirmation?.IsConfirmed ?? false,
            request.Operator,
            _clock.UtcNow);

        if (!productionUse.Allowed)
        {
            throw new InvalidOperationException(
                $"The safety gate blocked authentication provisioning. {productionUse.Summary}");
        }
    }


    public async Task<ProvisioningResult> ProvisionAsync(
        ProvisioningRequest request,
        ProvisioningAuthorization? authorization = null,
        CancellationToken cancellationToken = default)
    {
        var steps = new List<ProvisioningStep>();
        string? createdApplicationId = null;

        // Spend the operator's confirmation before validation, so a live request refused for a
        // rule violation still spends it and a retry needs a new confirmation. Dry runs write
        // nothing and leave the confirmation untouched.
        var attemptConfirmation = request.DryRun
            ? null
            : authorization?.ProductionConfirmed?.BeginAttempt();

        try
        {
            Validate(request);

            EnsureProductionUseAllowed(request, authorization, attemptConfirmation);

            if (request.DryRun) return await PlanOnlyAsync(request, cancellationToken).ConfigureAwait(false);

            var application = await _gateway.CreateApplicationAsync(request.DisplayName, request.BootstrapAuth, cancellationToken)
                .ConfigureAwait(false);
            createdApplicationId = application.ApplicationId;
            steps.Add(new ProvisioningStep("Create application", "done", $"Application {application.ApplicationId}."));

            var servicePrincipalId = await _gateway.CreateServicePrincipalAsync(application.ApplicationId, request.BootstrapAuth, cancellationToken)
                .ConfigureAwait(false);
            steps.Add(new ProvisioningStep("Create service principal", "done", $"Service principal {servicePrincipalId}."));

            string? thumbprint = null;
            string? secret = null;

            if (request.Mode == AuthMode.ClientSecret)
            {
                secret = await _gateway.AddSecretAsync(application.ObjectId, request.DisplayName, request.SecretMonths,
                    request.BootstrapAuth, cancellationToken).ConfigureAwait(false);
                steps.Add(new ProvisioningStep("Create client secret", "done", $"{request.SecretMonths}-month secret created; it is stored through the protected settings store."));
            }
            else
            {
                var certificate = _certificates.CreateSelfSigned(
                    $"CN={request.DisplayName}", request.CertificateMonths, installToStore: true, request.Algorithm);

                thumbprint = certificate.Thumbprint;
                var publicKey = _certificates.ExportPublicDerBase64(certificate.Thumbprint);

                await _gateway.AddCertificateAsync(application.ObjectId, publicKey, request.BootstrapAuth, cancellationToken)
                    .ConfigureAwait(false);
                steps.Add(new ProvisioningStep("Create certificate", "done",
                    $"{request.Algorithm} certificate {certificate.Thumbprint} installed in CurrentUser\\My and uploaded as keyCredentials."));
            }

            foreach (var owner in request.Owners.Where(o => !string.IsNullOrWhiteSpace(o)))
            {
                await _gateway.AddOwnerAsync(application.ObjectId, owner.Trim(), request.BootstrapAuth, cancellationToken)
                    .ConfigureAwait(false);
                steps.Add(new ProvisioningStep("Assign owner", "done", owner.Trim()));
            }

            await _gateway.GrantGraphAdminConsentAsync(servicePrincipalId, request.BootstrapAuth, cancellationToken)
                .ConfigureAwait(false);
            steps.Add(new ProvisioningStep("Grant Graph permissions", "done", "Least-privilege Graph roles assigned and admin consent granted."));
            steps.Add(new ProvisioningStep("Admin consent hand-off", "done",
                $"Consent was granted programmatically. If a re-grant is ever needed, an administrator can open {ConsentLink(request, application.ApplicationId)}."));

            var auth = new AuthConfiguration(
                request.Mode,
                request.TenantId,
                application.ApplicationId,
                thumbprint,
                secret,
                null,
                request.BootstrapAuth.Cloud);

            var (ok, message) = await _gateway.ValidateAsync(auth, cancellationToken).ConfigureAwait(false);
            steps.Add(new ProvisioningStep("Validate authentication", ok ? "done" : "failed", message));

            await SafeAuditAsync(request.Operator, "AuthProvisioned", request.TenantId,
                $"ApplicationId={application.ApplicationId}; ServicePrincipal={servicePrincipalId}; Mode={request.Mode}; Operator={request.Operator}",
                cancellationToken).ConfigureAwait(false);

            return new ProvisioningResult(
                ok,
                ok ? "Authentication provisioned and validated." : $"Provisioned, but validation failed: {message}",
                application.ApplicationId,
                application.ObjectId,
                servicePrincipalId,
                thumbprint,
                auth,
                BuildRollbackScript(request, application.ObjectId, servicePrincipalId, thumbprint),
                steps);
        }
        catch (Exception ex)
        {
            var consentRefusal = ProvisioningConsent.LooksLikeConsentFailure(ex.Message);
            steps.Add(new ProvisioningStep("Provisioning", "failed", ex.Message));

            if (consentRefusal)
            {
                steps.Add(new ProvisioningStep("Grant administrator consent", "action required",
                    ProvisioningConsent.Guidance));
            }

            if (createdApplicationId is not null)
            {
                steps.Add(new ProvisioningStep("Grant admin consent manually", "action required",
                    $"An administrator with Privileged Role Administrator or Global Administrator can open {ConsentLink(request, createdApplicationId)} to grant consent, then validate the connection."));
            }

            await SafeAuditAsync(request.Operator, "AuthProvisioningFailed", request.TenantId,
                ex.GetType().Name, cancellationToken).ConfigureAwait(false);

            return new ProvisioningResult(
                false,
                consentRefusal ? $"Provisioning failed: {ProvisioningConsent.Guidance}" : $"Provisioning failed: {ex.Message}",
                null, null, null, null, null,
                BuildRollbackScript(request, "<application-object-id>", "<service-principal-id>", "<thumbprint>"),
                steps);
        }
    }

    private static string ConsentLink(ProvisioningRequest request, string applicationId) =>
        AdminConsentLink.Build(request.BootstrapAuth.Cloud, request.TenantId, applicationId);

    public string BuildRollbackScript(
        ProvisioningRequest request,
        string objectId,
        string servicePrincipalId,
        string? thumbprint)
    {
        return $$"""
            # Purview Deployment & Governance Assistant — authentication rollback
            # Review before running. Removes the application, service principal and local certificate.
            # Requires Microsoft Graph PowerShell: Install-Module Microsoft.Graph -Scope CurrentUser
            Connect-MgGraph -Scopes 'Application.ReadWrite.All', 'Directory.ReadWrite.All'

            Remove-MgServicePrincipal -ServicePrincipalId '{{servicePrincipalId}}' -ErrorAction SilentlyContinue
            Remove-MgApplication -ApplicationId '{{objectId}}' -ErrorAction SilentlyContinue

            $thumbprint = '{{thumbprint ?? "<thumbprint>"}}'
            if ($thumbprint -notlike '<*') {
                Remove-Item -Path "Cert:\CurrentUser\My\$thumbprint" -Force -ErrorAction SilentlyContinue
            }

            Write-Host 'Rollback complete. Revoke any client secret from the application if it was not deleted.'
            """;
    }

    private static void Validate(ProvisioningRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.TenantId) || !Guid.TryParse(request.TenantId, out _))
            throw new InvalidOperationException("A valid tenant id is required.");

        if (string.IsNullOrWhiteSpace(request.DisplayName))
            throw new InvalidOperationException("An application display name is required.");

        // Connecting a tenant is done by the administrator who signs in for it, so authentication
        // provisioning carries no separate approver. Deployment phases still keep the rule
        // (SeparationOfDuties is enforced by the phased deployment service).
        if (request.Mode == AuthMode.ClientSecret)
        {
            if (request.Environment != ProvisioningEnvironment.Lab)
                throw new InvalidOperationException("Client secret authentication is permitted only for lab, test or development environments.");

            ClientSecretPolicy.ValidateLifetime(request.SecretMonths);
        }
        else
        {
            CertificateLifecyclePolicy.ValidateLifetime(request.CertificateMonths, request.AcknowledgeLongLivedCertificate);
        }

        if (!Guid.TryParse(request.BootstrapAuth.ClientId, out _) ||
            !Guid.TryParse(request.BootstrapAuth.TenantId, out _))
            throw new InvalidOperationException("The bootstrap connection needs a tenant id and an application (client) id.");
    }

    private async Task SafeAuditAsync(string actor, string action, string target, string detail, CancellationToken cancellationToken)
    {
        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, string.IsNullOrWhiteSpace(actor) ? "unknown" : actor,
            action, target, detail, null), cancellationToken).ConfigureAwait(false);
    }
}
