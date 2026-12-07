using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The plug-and-play wizard rules live in a WPF-free helper, so these facts pin the behaviour the
/// Settings page binds to: method and lifetime switching, the administrator/permission gate and the
/// exact provisioning request the operator's choices produce.
/// </summary>
public sealed class ProvisioningWizardTests
{
    [Fact]
    public void DefaultsToACertificateAndRefusesToProvisionBeforeTheGates()
    {
        var wizard = new ProvisioningWizard();

        Assert.Equal(AuthMode.Certificate, wizard.Mode);
        Assert.True(wizard.UsesCertificate);
        Assert.Equal(ProvisioningWizard.DefaultMonths, wizard.Months);
        Assert.Equal(AuthenticationProvisioningService.SupportedValidityMonths, wizard.Durations);
        Assert.False(wizard.CanProvision);
    }

    [Fact]
    public void SwitchingToAClientSecretUsesTheLabEnvironmentAndReArmsTheReview()
    {
        var wizard = new ProvisioningWizard();
        wizard.MarkAdministratorSignedIn(true);
        wizard.ReviewPermissions(true);
        Assert.True(wizard.CanProvision);

        Assert.True(wizard.SelectMode(AuthMode.ClientSecret));

        Assert.False(wizard.UsesCertificate);
        Assert.Equal(AuthenticationProvisioningService.SupportedSecretMonths, wizard.Durations);
        Assert.Equal(ProvisioningWizard.DefaultMonths, wizard.Months);
        Assert.Equal(ProvisioningEnvironment.Lab, wizard.EnvironmentFor(ProvisioningEnvironment.Production));

        // A method change is a new credential, so the permission review and the sign-in no longer count.
        Assert.False(wizard.PermissionsReviewed);
        Assert.False(wizard.AdministratorSignedIn);
        Assert.False(wizard.CanProvision);
    }

    [Fact]
    public void OnlyLifetimesTheSelectedMethodSupportsAreAccepted()
    {
        var wizard = new ProvisioningWizard();

        Assert.True(wizard.SelectMonths(36));
        Assert.Equal(36, wizard.Months);

        // 18 months is not a lifetime either method supports, so the previous value stays.
        Assert.False(wizard.SelectMonths(18));
        Assert.Equal(36, wizard.Months);

        // A 36-month certificate becomes a 12-month default once the secret limits apply.
        wizard.SelectMode(AuthMode.ClientSecret);
        Assert.Equal(ProvisioningWizard.DefaultMonths, wizard.Months);
        Assert.True(wizard.SelectMonths(3));
        Assert.Equal(3, wizard.Months);

        Assert.False(wizard.SelectMonths(36));
        Assert.Equal(3, wizard.Months);
    }

    [Fact]
    public void BothTheAdministratorSignInAndThePermissionReviewAreRequired()
    {
        var wizard = new ProvisioningWizard();

        Assert.False(wizard.CanProvision);

        wizard.MarkAdministratorSignedIn(true);
        Assert.False(wizard.CanProvision);

        wizard.ReviewPermissions(true);
        Assert.True(wizard.CanProvision);

        wizard.MarkAdministratorSignedIn(false);
        Assert.False(wizard.CanProvision);
    }

    [Fact]
    public void RequestIsRefusedUntilBothGatesAreSatisfied()
    {
        var wizard = new ProvisioningWizard();
        wizard.ReviewPermissions(true);

        var refused = Assert.Throws<InvalidOperationException>(() => wizard.CreateRequest(Inputs()));
        Assert.Contains("administrator", refused.Message, StringComparison.OrdinalIgnoreCase);

        wizard.MarkAdministratorSignedIn(true);
        var request = wizard.CreateRequest(Inputs());

        Assert.Equal(AuthMode.Certificate, request.Mode);
        Assert.Equal(12, request.CertificateMonths);
        Assert.Equal(9, request.SecretMonths);
    }

    [Fact]
    public void CertificateRequestCarriesItsOwnLifetimeAndTheSelectedEnvironment()
    {
        var wizard = new ProvisioningWizard();
        wizard.MarkAdministratorSignedIn(true);
        wizard.ReviewPermissions(true);
        wizard.SelectMonths(36);

        var request = wizard.CreateRequest(Inputs(
            tenantId: "  contoso.onmicrosoft.com  ",
            environment: ProvisioningEnvironment.Production,
            approver: "  Approver One  "));

        Assert.Equal("contoso.onmicrosoft.com", request.TenantId);
        Assert.Equal("Provisioned by test", request.DisplayName);
        Assert.Equal(AuthMode.Certificate, request.Mode);
        Assert.Equal(36, request.CertificateMonths);
        Assert.Equal(9, request.SecretMonths);
        Assert.Equal(ProvisioningEnvironment.Production, request.Environment);
        Assert.Equal("Approver One", request.Approver);
        Assert.Equal(new[] { "owner@contoso.com" }, request.Owners);
        Assert.False(request.DryRun);
        Assert.True(request.AcknowledgeLongLivedCertificate);
        Assert.Equal(CertificateAlgorithm.EccP384, request.Algorithm);
        Assert.Equal("operator@contoso.com", request.Operator);
    }

    [Fact]
    public void SecretRequestTakesItsLifetimeIntoTheSecretSlotAndForcesTheLabEnvironment()
    {
        var wizard = new ProvisioningWizard();
        wizard.SelectMode(AuthMode.ClientSecret);
        wizard.MarkAdministratorSignedIn(true);
        wizard.ReviewPermissions(true);
        wizard.SelectMonths(3);

        var request = wizard.CreateRequest(Inputs(environment: ProvisioningEnvironment.Production));

        Assert.Equal(AuthMode.ClientSecret, request.Mode);
        Assert.Equal(12, request.CertificateMonths);
        Assert.Equal(3, request.SecretMonths);
        Assert.Equal(ProvisioningEnvironment.Lab, request.Environment);
    }

    private static ProvisioningWizardInputs Inputs(
        string tenantId = "contoso.onmicrosoft.com",
        ProvisioningEnvironment environment = ProvisioningEnvironment.Lab,
        string approver = "Approver")
    {
        return new ProvisioningWizardInputs(
            tenantId,
            "  Provisioned by test  ",
            CertificateAlgorithm.EccP384,
            environment,
            new[] { "owner@contoso.com" },
            DryRun: false,
            AcknowledgeLongLivedCertificate: true,
            BootstrapAuth: new AuthConfiguration(
                AuthMode.Certificate, tenantId, Guid.NewGuid().ToString(), null, null, null),
            Operator: "operator@contoso.com",
            Approver: approver,
            ApproverRole: "Change Manager",
            CertificateMonths: 12,
            SecretMonths: 9);
    }
}
