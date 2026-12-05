using System.Security.Cryptography;
using System.Text;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Auth;

/// <summary>One app role declared on the Entra application registration.</summary>
public sealed record ApplicationRole(string Value, Guid Id, string DisplayName, string Description);

/// <summary>
/// The seven application roles an administrator can assign to a user. Values are the
/// <see cref="UserRole"/> names, which the service enforces and the desktop maps from the
/// app-role claim, so one name is used everywhere. Role ids are deterministic so re-provisioning
/// the same application does not churn role identifiers.
/// </summary>
public static class ApplicationRoleManifest
{
    public static IReadOnlyList<ApplicationRole> Roles { get; } = Build();

    private static IReadOnlyList<ApplicationRole> Build() =>
        Enum.GetValues<UserRole>()
            .OrderBy(role => role)
            .Select(role => new ApplicationRole(
                role.ToString(),
                DeterministicId(role),
                DisplayName(role),
                Description(role)))
            .ToArray();

    private static Guid DeterministicId(UserRole role)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"PurviewDeploymentGovernanceAssistant/appRole/{role}"));
        var bytes = hash[..16];

        // Shape the bytes as an RFC 4122 name-based identifier (version 5, variant 10xx) so the
        // value is a well-formed GUID. It is an identifier, not a security primitive.
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private static string DisplayName(UserRole role) => role switch
    {
        UserRole.Viewer => "Viewer",
        UserRole.Analyst => "Analyst",
        UserRole.Designer => "Designer",
        UserRole.Operator => "Operator",
        UserRole.Approver => "Approver",
        UserRole.Auditor => "Auditor",
        UserRole.ApplicationAdministrator => "Application administrator",
        _ => role.ToString()
    };

    private static string Description(UserRole role) => role switch
    {
        UserRole.Viewer => "Read assessments, plans, reports and audit history.",
        UserRole.Analyst => "Read and analyse assessments; cannot operate or approve.",
        UserRole.Designer => "Read and prepare designs and plans; cannot approve.",
        UserRole.Operator => "Run approved, non-destructive collection and validation operations.",
        UserRole.Approver => "Approve or reject plans at the configured approval stages.",
        UserRole.Auditor => "Read-only access to audit evidence and history.",
        UserRole.ApplicationAdministrator => "Manage settings, tenants, users, certificates and approvals.",
        _ => role.ToString()
    };
}
