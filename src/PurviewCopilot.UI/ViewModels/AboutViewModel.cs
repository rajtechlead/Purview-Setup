using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class AboutViewModel : PageViewModel
{
    public override string Title => "About";
    public override string Subtitle => "Purview Deployment & Governance Assistant — enterprise assessment and governance workspace.";

    public string Product => "Purview Deployment & Governance Assistant";
    public string Version => "1.0.0";
    public string DesignedBy => "Raj Raja";
    public string Owner => "Belle-Raja Corp";
    public static string CompanyName => "Belle-Raja Corp";
    public static string CompanyTagline => "Identity, Cloud and Managed IT Services";
    public string Contact => "contact@belle-rajacorp.com";
    public string Platform => ".NET 10 LTS · WPF · Microsoft Graph · Security & Compliance PowerShell · SQLite";
    public string SupportNote =>
        "Assessment and reporting are read-only. Tenant changes require an acknowledged disclaimer, a generated change plan, simulation, backup and a completed approval workflow. AI prompts are sanitized locally and audited. Not affiliated with or endorsed by Microsoft.";

    public string LegalNotice =>
        "DRAFT — LEGAL REVIEW REQUIRED. Use at your own risk; test in a non-production sandbox tenant before production use.";

    public string BuildInfo => $"Build {typeof(AboutViewModel).Assembly.GetName().Version} · {Environment.OSVersion}";
}
