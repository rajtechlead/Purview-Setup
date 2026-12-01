using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class ProvisioningTests
{
    private const string Tenant = "11111111-1111-1111-1111-111111111111";
    private const string Client = "22222222-2222-2222-2222-222222222222";

    [Fact]
    public async Task DryRun_PlansEveryStep_AndChangesNothing()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(dryRun: true));

        Assert.True(result.Succeeded);
        Assert.Null(result.ApplicationId);
        Assert.Contains(result.Steps, s => s.Name == "Create application" && s.Status == "planned");
        Assert.Contains("Remove-MgApplication", result.RollbackScript, StringComparison.Ordinal);
        Assert.Equal(0, gateway.Calls);
    }

    [Fact]
    public async Task CertificateProvisioning_CreatesAppServicePrincipalAndValidates()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), Safety());

        Assert.True(result.Succeeded);
        Assert.Equal(FakeGateway.AppId, result.ApplicationId);
        Assert.Equal("sp-id", result.ServicePrincipalId);
        Assert.Equal("THUMB", result.Thumbprint);
        Assert.Equal(AuthMode.Certificate, result.Auth!.Mode);
        Assert.Equal(Tenant, result.Auth.TenantId);
        Assert.Equal(1, gateway.CertificatesAdded);
        Assert.Equal(1, gateway.ConsentsGranted);
        Assert.Contains("Remove-MgServicePrincipal", result.RollbackScript, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClientSecret_IsAllowedOnlyInLab()
    {
        var service = new AuthenticationProvisioningService(new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var production = await service.ProvisionAsync(
            Request(mode: AuthMode.ClientSecret, environment: ProvisioningEnvironment.Production), Safety());
        var lab = await service.ProvisionAsync(
            Request(mode: AuthMode.ClientSecret, environment: ProvisioningEnvironment.Lab),
            Safety(environment: TenantEnvironment.Sandbox, productionConfirmed: false));

        Assert.False(production.Succeeded);
        Assert.Contains("lab", production.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.True(lab.Succeeded);
        Assert.Equal("secret-value", lab.Auth!.ClientSecret);
    }

    [Fact]
    public async Task SecretBeyondEntrasMaximum_IsRejected()
    {
        var service = new AuthenticationProvisioningService(
            new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var refused = await service.ProvisionAsync(Request(
            mode: AuthMode.ClientSecret, environment: ProvisioningEnvironment.Lab, secretMonths: 36), Safety());

        Assert.False(refused.Succeeded);
        Assert.Contains("24-month maximum", refused.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TenYearCertificate_RequiresAcknowledgement()
    {
        var service = new AuthenticationProvisioningService(new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(months: 120, acknowledge: false), Safety());

        Assert.False(result.Succeeded);
        Assert.Contains("acknowledgement", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("alice", "Change Manager")]
    [InlineData("bob", "Global Administrator")]
    public async Task SeparationOfDuties_BlocksSelfApprovalAndAdminRoles(string approver, string role)
    {
        var service = new AuthenticationProvisioningService(new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(approver: approver, approverRole: role), Safety());

        Assert.False(result.Succeeded);
        Assert.Contains("Separation of duties", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnsupportedValidity_IsRejected()
    {
        var service = new AuthenticationProvisioningService(new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(months: 18), Safety());

        Assert.False(result.Succeeded);
        Assert.Contains("6, 12, 24, 36, 60 or 120", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedConsent_ProvidesAnAdminConsentHandOffStep()
    {
        var service = new AuthenticationProvisioningService(
            new FakeGateway(failConsent: true), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), Safety());

        Assert.False(result.Succeeded);
        var step = Assert.Single(result.Steps, s => s.Name == "Grant admin consent manually");
        Assert.Contains($"client_id={FakeGateway.AppId}", step.Detail, StringComparison.Ordinal);
        Assert.Contains("/v2.0/adminconsent?", step.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SuccessfulConsent_RecordsAReGrantLink()
    {
        var service = new AuthenticationProvisioningService(
            new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), Safety());

        Assert.True(result.Succeeded);
        Assert.Contains(result.Steps, s => s.Name == "Admin consent hand-off" && s.Detail.Contains(FakeGateway.AppId, StringComparison.Ordinal));
    }

    [Fact]
    public void AuthenticationGateway_ExposesNoUngatedTenantDeletion()
    {
        // Rollback is a reviewed script generated by the gated provisioning service. A direct
        // gateway delete would be a second tenant-mutation path with no disclaimer check.
        Assert.DoesNotContain(
            typeof(IAuthenticationProvisioningGateway).GetMethods(),
            method => method.Name.Contains("Delete", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Provisioning_WithoutDisclaimer_IsBlockedBeforeAnyTenantWrite()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), new ProvisioningAuthorization(
            TenantEnvironment.Production, null, new ProductionConfirmation(true)));

        Assert.False(result.Succeeded);
        AssertNoGatewayWrites(gateway);
        Assert.Contains("disclaimer", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provisioning_WithoutAuthorization_IsBlockedBeforeAnyTenantWrite()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request());

        Assert.False(result.Succeeded);
        AssertNoGatewayWrites(gateway);
        Assert.Contains("Classify the tenant", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(TenantEnvironment.Unknown, "Classify")]
    [InlineData(TenantEnvironment.Production, "different user")]
    public async Task Provisioning_InvalidAuthorization_IsBlockedBeforeAnyTenantWrite(
        TenantEnvironment environment, string reason)
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());
        var acceptance = environment == TenantEnvironment.Production
            ? Accepted() with { AcceptedBy = "bob" }
            : Accepted();

        var result = await service.ProvisionAsync(Request(), new ProvisioningAuthorization(
            environment, acceptance, ProductionConfirmed: new ProductionConfirmation(true)));

        Assert.False(result.Succeeded);
        AssertNoGatewayWrites(gateway);
        Assert.Contains(reason, result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provisioning_ProductionNeedsConfirmationBeforeAnyTenantWrite()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), Safety(
            environment: TenantEnvironment.Production, productionConfirmed: false));

        Assert.False(result.Succeeded);
        AssertNoGatewayWrites(gateway);
        Assert.Contains("production confirmation", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provisioning_ProductionNeedsSandboxValidationOrException()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), new ProvisioningAuthorization(
            TenantEnvironment.Production, Accepted(sandboxValidated: false), new ProductionConfirmation(true)));

        Assert.False(result.Succeeded);
        AssertNoGatewayWrites(gateway);
        Assert.Contains("sandbox validation", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provisioning_ConsumesProductionConfirmationForOneRun()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());
        var authorization = new ProvisioningAuthorization(
            TenantEnvironment.Production, Accepted(), new ProductionConfirmation(true));

        var first = await service.ProvisionAsync(Request(), authorization);
        var writesAfterFirstRun = gateway.Calls;
        var second = await service.ProvisionAsync(Request(), authorization);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(writesAfterFirstRun, gateway.Calls);
        Assert.Contains("production confirmation", second.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provisioning_SpendsTheConfirmationEvenWhenTheRequestIsRefused()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());
        var confirmation = new ProductionConfirmation(true);
        var authorization = new ProvisioningAuthorization(
            TenantEnvironment.Production, Accepted(), confirmation);

        var refused = await service.ProvisionAsync(Request(approver: "alice"), authorization);

        Assert.False(refused.Succeeded);
        Assert.Contains("Separation of duties", refused.Summary, StringComparison.Ordinal);
        Assert.False(confirmation.IsConfirmed);
        AssertNoGatewayWrites(gateway);

        var retry = await service.ProvisionAsync(Request(), authorization);

        Assert.False(retry.Succeeded);
        Assert.Contains("production confirmation", retry.Summary, StringComparison.OrdinalIgnoreCase);
        AssertNoGatewayWrites(gateway);
    }

    [Fact]
    public async Task Provisioning_DryRunDoesNotSpendTheConfirmation()
    {
        var service = new AuthenticationProvisioningService(
            new FakeGateway(), new FakeCertificates(), new FakeAudit(), new FakeClock());
        var confirmation = new ProductionConfirmation(true);

        var result = await service.ProvisionAsync(Request(dryRun: true), new ProvisioningAuthorization(
            TenantEnvironment.Production, Accepted(), confirmation));

        Assert.True(result.Succeeded);
        Assert.True(confirmation.IsConfirmed);
    }

    [Fact]
    public void AppSettings_DoesNotPersistProductionConfirmation()
    {
        Assert.DoesNotContain(
            typeof(AppSettings).GetProperties(),
            property => property.Name == "ProductionConfirmed");
    }

    [Fact]
    public async Task Provisioning_SandboxNeedsNoProductionConfirmation()
    {
        var gateway = new FakeGateway();
        var service = new AuthenticationProvisioningService(gateway, new FakeCertificates(), new FakeAudit(), new FakeClock());

        var result = await service.ProvisionAsync(Request(), Safety(
            environment: TenantEnvironment.Sandbox, productionConfirmed: false));

        Assert.True(result.Succeeded);
        Assert.True(gateway.Calls > 0);
    }

    private static void AssertNoGatewayWrites(FakeGateway gateway)
    {
        Assert.Equal(0, gateway.Calls);
        Assert.Equal(0, gateway.CertificatesAdded);
        Assert.Equal(0, gateway.ConsentsGranted);
    }

    private static ProvisioningAuthorization Safety(
        TenantEnvironment environment = TenantEnvironment.Production,
        bool productionConfirmed = true) =>
        new(environment, Accepted(), new ProductionConfirmation(productionConfirmed));

    private static DisclaimerAcceptance Accepted(bool sandboxValidated = true, bool exceptionDocumented = false) =>
        new(DisclaimerPolicy.Version, "alice", new DateTimeOffset(2025, 12, 31, 23, 55, 0, TimeSpan.Zero),
            sandboxValidated, exceptionDocumented);

    [Fact]
    public void RealCertificateCreation_SupportsRsaAndEcc()
    {
        var certificates = new Infrastructure.Auth.WindowsCertificateService();

        var rsa = certificates.CreateSelfSigned("CN=PGC Test RSA", 6, false, CertificateAlgorithm.Rsa2048);
        var ecc = certificates.CreateSelfSigned("CN=PGC Test ECC", 6, false, CertificateAlgorithm.EccP256);

        Assert.True(rsa.HasPrivateKey);
        Assert.True(ecc.HasPrivateKey);
        Assert.NotEqual(rsa.Thumbprint, ecc.Thumbprint);
    }

    private static ProvisioningRequest Request(
        bool dryRun = false,
        AuthMode mode = AuthMode.Certificate,
        int months = 12,
        bool acknowledge = true,
        string approver = "bob",
        string approverRole = "Change Manager",
        ProvisioningEnvironment environment = ProvisioningEnvironment.Production,
        int secretMonths = 12) =>
        new(
            Tenant,
            "Purview Deployment & Governance Assistant",
            mode,
            CertificateAlgorithm.Rsa4096,
            months,
            secretMonths,
            environment,
            new[] { "owner@contoso.com" },
            dryRun,
            acknowledge,
            new AuthConfiguration(AuthMode.Interactive, Tenant, Client, null, null, null),
            "alice",
            approver,
            approverRole);

    private sealed class FakeGateway : IAuthenticationProvisioningGateway
    {
        public const string AppId = "11111111-2222-3333-4444-555555555555";
        private readonly bool _failConsent;

        public FakeGateway(bool failConsent = false) => _failConsent = failConsent;

        public int Calls { get; private set; }
        public int CertificatesAdded { get; private set; }
        public int ConsentsGranted { get; private set; }

        public Task<(string ApplicationId, string ObjectId)> CreateApplicationAsync(string displayName, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult((AppId, "object-id"));
        }

        public Task<string> CreateServicePrincipalAsync(string applicationId, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult("sp-id");
        }

        public Task AddCertificateAsync(string objectId, string publicCertificateBase64, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            CertificatesAdded++;
            return Task.CompletedTask;
        }

        public Task<string> AddSecretAsync(string objectId, string displayName, int months, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult("secret-value");
        }

        public Task AddOwnerAsync(string objectId, string owner, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task GrantGraphAdminConsentAsync(string servicePrincipalId, AuthConfiguration bootstrap, CancellationToken cancellationToken = default)
        {
            ConsentsGranted++;
            return _failConsent
                ? Task.FromException(new InvalidOperationException("Graph consent requires Privileged Role Administrator."))
                : Task.CompletedTask;
        }

        public Task<(bool Ok, string Message)> ValidateAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult((true, "Validated."));
    }

    private sealed class FakeCertificates : ICertificateService
    {
        public CertificateInfo CreateSelfSigned(string subject, int validMonths, bool installToStore) =>
            CreateSelfSigned(subject, validMonths, installToStore, CertificateAlgorithm.Rsa4096);

        public CertificateInfo CreateSelfSigned(string subject, int validMonths, bool installToStore, CertificateAlgorithm algorithm) =>
            new("THUMB", subject, "CN=Test", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(validMonths), true, "Test");

        public string ExportPublicDerBase64(string thumbprint) => "base64-cert";

        public CertificateInfo ImportFromPfx(string path, string? password, bool installToStore) => throw new NotSupportedException();
        public void ExportToPfx(string thumbprint, string path, string? password) => throw new NotSupportedException();
        public void Install(string thumbprint) => throw new NotSupportedException();
        public void Remove(string thumbprint) => throw new NotSupportedException();
        public CertificateInfo? FindByThumbprint(string thumbprint) => null;
        public IReadOnlyList<CertificateInfo> List() => Array.Empty<CertificateInfo>();
        public CertificateInfo Rotate(string subject, int validMonths, bool installToStore) => throw new NotSupportedException();
    }

    private sealed class FakeAudit : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = new();

        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, Entries.Count, null, "ok"));
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
