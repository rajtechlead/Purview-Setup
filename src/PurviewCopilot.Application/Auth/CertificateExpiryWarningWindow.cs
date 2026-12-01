using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Application.Auth;

/// <summary>
/// Editable certificate-expiry warning window. The desktop Settings view model delegates its
/// load and save of <see cref="AppSettings.CertificateExpiryWarningDays"/> to this seam so the
/// mapping is testable without a WPF host.
/// </summary>
public sealed class CertificateExpiryWarningWindow
{
    public const int DefaultDays = 30;

    /// <summary>The window currently shown by the editor.</summary>
    public int Days { get; private set; } = DefaultDays;

    /// <summary>Reads the persisted threshold into the editor and returns it.</summary>
    public int Load(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Days = Normalize(settings.CertificateExpiryWarningDays);
        return Days;
    }

    /// <summary>Writes the edited threshold back to the settings document.</summary>
    public void Save(AppSettings settings, int days)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Days = Normalize(days);
        settings.CertificateExpiryWarningDays = Days;
    }

    public static int Normalize(int days) => Math.Max(0, days);
}
