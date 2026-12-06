using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.Security;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Infrastructure.Discovery;

/// <summary>
/// Microsoft Graph SDK discovery path (decision D-11). It mirrors the read-only REST collector but
/// uses the generated Graph client and typed models. The REST collector remains the default until
/// this path is verified against a live tenant; both are fault-tolerant per call.
/// </summary>
public sealed class GraphSdkTenantCollector : ITenantCollector
{
    private const string GlobalAdminRoleTemplateId = "62e90394-69f5-4237-9190-012177145e10";

    private readonly IGraphTokenSource _tokens;
    private readonly HttpClient _http;

    public GraphSdkTenantCollector(IGraphTokenSource tokens, HttpClient? http = null)
    {
        _tokens = tokens;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
    }

    public async Task<TenantSnapshot> CollectAsync(AuthConfiguration auth, CancellationToken cancellationToken = default)
    {
        var token = await _tokens.GetGraphTokenAsync(auth, cancellationToken).ConfigureAwait(false);
        var profile = CloudProfiles.For(auth.Cloud);
        var client = CreateClient(token, profile.GraphBaseUrl);
        var beta = CreateClient(token, profile.GraphBetaUrl);
        var warnings = new List<string>();
        var snapshot = new TenantSnapshot { CollectedUtc = DateTimeOffset.UtcNow };

        var organization = await GuardAsync(
            () => client.Organization.GetAsync(config => config.QueryParameters.Select = new[] { "id", "displayName" }, cancellationToken),
            "organization", warnings, cancellationToken).ConfigureAwait(false);
        var tenant = organization?.Value?.FirstOrDefault();
        snapshot.TenantId = tenant?.Id ?? string.Empty;
        snapshot.TenantName = tenant?.DisplayName ?? string.Empty;

        var domains = await GuardAsync(
            () => client.Domains.GetAsync(config => config.QueryParameters.Select = new[] { "id", "isInitial" }, cancellationToken),
            "domains", warnings, cancellationToken).ConfigureAwait(false);
        snapshot.TenantDomain = domains?.Value?.FirstOrDefault(domain => domain.IsInitial == true)?.Id ?? string.Empty;

        snapshot.UsersEnabled = await CountAsync(() => client.Users.GetAsync(config =>
            {
                config.QueryParameters.Filter = "accountEnabled eq true";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "enabled users", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.Guests = await CountAsync(() => client.Users.GetAsync(config =>
            {
                config.QueryParameters.Filter = "userType eq 'Guest'";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "guest users", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.Groups = await CountAsync(() => client.Groups.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "groups", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.ServicePrincipals = await CountAsync(() => client.ServicePrincipals.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "service principals", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.SharePointSites = await CountAsync(() => client.Sites.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "sites", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.TeamsCount = await CountAsync(() => client.Teams.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "teams", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.DevicesOnboarded = await CountAsync(() => client.DeviceManagement.ManagedDevices.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "managed devices", warnings, cancellationToken).ConfigureAwait(false);

        var policies = await GuardAsync(
            () => beta.Identity.ConditionalAccess.Policies.GetAsync(config =>
            {
                config.QueryParameters.Select = new[] { "id", "state", "grantControls" };
                config.QueryParameters.Top = 999;
            }, cancellationToken), "conditional access", warnings, cancellationToken).ConfigureAwait(false);

        if (policies?.Value is { } policyValues)
        {
            snapshot.ConditionalAccessPolicies = policyValues.Count;
            snapshot.ConditionalAccessPoliciesEnabled = policyValues.Count(policy =>
                string.Equals(policy.State?.ToString(), "enabled", StringComparison.OrdinalIgnoreCase));
            snapshot.ConditionalAccessMfaPolicies = policyValues.Count(policy =>
                string.Equals(policy.State?.ToString(), "enabled", StringComparison.OrdinalIgnoreCase) &&
                policy.GrantControls?.BuiltInControls?.Any(control =>
                    string.Equals(control.ToString(), "mfa", StringComparison.OrdinalIgnoreCase)) == true);
        }

        snapshot.DirectoryRoles = await CountAsync(() => client.DirectoryRoles.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "directory roles", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.DirectoryRoleAssignments = await CountAsync(() => client.RoleManagement.Directory.RoleAssignments.GetAsync(config =>
            {
                config.QueryParameters.Filter = "assignmentType eq 'Assigned'";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "role assignments", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.PimEnabled = await CountAsync(() => client.RoleManagement.Directory.RoleEligibilitySchedules.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "PIM eligibility", warnings, cancellationToken).ConfigureAwait(false) > 0;

        var mfaRegistered = await CountAsync(() => client.Reports.AuthenticationMethods.UserRegistrationDetails.GetAsync(config =>
            {
                config.QueryParameters.Filter = "isMfaRegistered eq true";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "MFA registration", warnings, cancellationToken).ConfigureAwait(false);

        if (mfaRegistered > 0 && snapshot.UsersEnabled > 0)
            snapshot.MfaRegistrationPercent = Math.Round(mfaRegistered * 100.0 / snapshot.UsersEnabled, 1);

        await ReadLicensesAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadSecureScoreAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadDefenderSignalsAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadApplicationsAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadServicePrincipalSecretsAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadGlobalAdministratorsAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);
        await ReadWorkloadReportsAsync(client, snapshot, warnings, cancellationToken).ConfigureAwait(false);

        snapshot.Warnings = warnings;
        return snapshot;
    }

    private GraphServiceClient CreateClient(string token, string baseUrl) =>
        new(_http, new StaticTokenAuthenticationProvider(token), baseUrl);

    private async Task ReadLicensesAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var skus = await GuardAsync(
            () => client.SubscribedSkus.GetAsync(config =>
                config.QueryParameters.Select = new[] { "skuPartNumber", "consumedUnits", "prepaidUnits" },
                cancellationToken), "licenses", warnings, cancellationToken).ConfigureAwait(false);

        var licenses = new List<LicenseSku>();
        foreach (var sku in skus?.Value ?? new List<SubscribedSku>())
        {
            if (string.IsNullOrWhiteSpace(sku.SkuPartNumber)) continue;
            licenses.Add(new LicenseSku(sku.SkuPartNumber, sku.ConsumedUnits ?? 0, sku.PrepaidUnits?.Enabled ?? 0));
        }

        snapshot.Licenses = licenses;
        snapshot.CopilotLicenses = licenses
            .Where(license => license.PartNumber.Contains("COPILOT", StringComparison.OrdinalIgnoreCase))
            .Sum(license => license.Consumed);
    }

    private async Task ReadSecureScoreAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var scores = await GuardAsync(
            () => client.Security.SecureScores.GetAsync(config => config.QueryParameters.Top = 1, cancellationToken),
            "secure score", warnings, cancellationToken).ConfigureAwait(false);

        var score = scores?.Value?.FirstOrDefault();
        if (score is { MaxScore: > 0 })
            snapshot.SecureScorePercent = Math.Round((score.CurrentScore ?? 0) * 100.0 / score.MaxScore.Value, 1);
    }

    private async Task ReadDefenderSignalsAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var active = await CountOrNullAsync(() => client.Security.Incidents.GetAsync(config =>
            {
                config.QueryParameters.Filter = "status eq 'active'";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "active incidents", warnings, cancellationToken).ConfigureAwait(false);
        if (active is null) return;

        var high = await CountOrNullAsync(() => client.Security.Incidents.GetAsync(config =>
            {
                config.QueryParameters.Filter = "status eq 'active' and severity eq 'high'";
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "high incidents", warnings, cancellationToken).ConfigureAwait(false);
        if (high is null) return;

        snapshot.DefenderActiveIncidents = active.Value;
        snapshot.DefenderHighSeverityIncidents = high.Value;
        snapshot.DefenderSignalsCollected = true;
    }

    private async Task ReadApplicationsAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var applications = await GuardAsync(
            () => client.Applications.GetAsync(config =>
            {
                config.QueryParameters.Select = new[] { "id", "passwordCredentials" };
                config.QueryParameters.Top = 999;
            }, cancellationToken), "applications", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.AppRegistrationsWithSecrets = applications?.Value?
            .Count(application => application.PasswordCredentials?.Count > 0) ?? 0;
    }

    private async Task ReadServicePrincipalSecretsAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var principals = await GuardAsync(
            () => client.ServicePrincipals.GetAsync(config =>
            {
                config.QueryParameters.Select = new[] { "id", "passwordCredentials" };
                config.QueryParameters.Top = 999;
            }, cancellationToken), "service principal secrets", warnings, cancellationToken).ConfigureAwait(false);

        snapshot.ServicePrincipalsWithSecrets = principals?.Value?
            .Count(principal => principal.PasswordCredentials?.Count > 0) ?? 0;
    }

    private async Task ReadGlobalAdministratorsAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        var roles = await GuardAsync(
            () => client.DirectoryRoles.GetAsync(config =>
                config.QueryParameters.Filter = $"roleTemplateId eq '{GlobalAdminRoleTemplateId}'",
                cancellationToken), "global administrator role", warnings, cancellationToken).ConfigureAwait(false);

        var roleId = roles?.Value?.FirstOrDefault()?.Id;
        if (string.IsNullOrWhiteSpace(roleId)) return;

        snapshot.GlobalAdministrators = await CountAsync(() => client.DirectoryRoles[roleId].Members.GetAsync(config =>
            {
                config.QueryParameters.Top = 1;
                config.QueryParameters.Count = true;
            }, cancellationToken), response => response.OdataCount, "global administrators", warnings, cancellationToken).ConfigureAwait(false);
    }

    private async Task ReadWorkloadReportsAsync(GraphServiceClient client, TenantSnapshot snapshot, List<string> warnings, CancellationToken cancellationToken)
    {
        try
        {
            var mailboxStream = await client.Reports.GetMailboxUsageDetailWithPeriod("D7")
                .GetAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (mailboxStream is null)
            {
                warnings.Add("Graph SDK mailbox usage report returned no content.");
            }
            else
            {
                using var mailbox = mailboxStream;
                using var mailboxReader = new StreamReader(mailbox);
                snapshot.ExchangeMailboxes = WorkloadReportCsv.CountRows(await mailboxReader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add($"Graph SDK mailbox usage report failed: {ex.Message}");
        }

        try
        {
            var oneDriveStream = await client.Reports.GetOneDriveUsageAccountDetailWithPeriod("D7")
                .GetAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (oneDriveStream is null)
            {
                warnings.Add("Graph SDK OneDrive usage report returned no content.");
            }
            else
            {
                using var oneDrive = oneDriveStream;
                using var oneDriveReader = new StreamReader(oneDrive);
                snapshot.OneDriveAccounts = WorkloadReportCsv.CountRows(await oneDriveReader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add($"Graph SDK OneDrive usage report failed: {ex.Message}");
        }
    }

    private static async Task<int> CountAsync<T>(
        Func<Task<T?>> read,
        Func<T, long?> odataCount,
        string name,
        List<string> warnings,
        CancellationToken cancellationToken) =>
        await CountOrNullAsync(read, odataCount, name, warnings, cancellationToken).ConfigureAwait(false) ?? 0;

    private static async Task<int?> CountOrNullAsync<T>(
        Func<Task<T?>> read,
        Func<T, long?> odataCount,
        string name,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var response = await GuardAsync(read, name, warnings, cancellationToken).ConfigureAwait(false);
        return response is null ? null : (int)(odataCount(response) ?? 0);
    }

    private static async Task<T?> GuardAsync<T>(
        Func<Task<T?>> read,
        string name,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add($"Graph SDK {name} failed: {ex.Message}");
            return default;
        }
    }

    private sealed class StaticTokenAuthenticationProvider(string token) : IAuthenticationProvider
    {
        public Task AuthenticateRequestAsync(
            RequestInformation request,
            Dictionary<string, object>? additionalAuthenticationContext = null,
            CancellationToken cancellationToken = default)
        {
            request.Headers.Add("Authorization", new[] { $"Bearer {token}" });
            // Advanced directory $count queries require eventual consistency; Graph accepts
            // the header on the other discovery reads too.
            request.Headers.Add("ConsistencyLevel", new[] { "eventual" });
            return Task.CompletedTask;
        }
    }
}
