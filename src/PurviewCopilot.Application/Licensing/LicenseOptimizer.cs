using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Licensing;

public sealed record LicenseInsight(
    string Id,
    string Title,
    string Detail,
    string Recommendation,
    Severity Severity,
    double MonthlyOpportunityUsd);

/// <summary>
/// Analyses entitled SKUs for unused capacity, prerequisite gaps and over-assignment.
/// Cost figures are indicative only (no price list is embedded); utilization is exact from SKU counts.
/// </summary>
public static class LicenseOptimizer
{
    public static IReadOnlyList<LicenseInsight> Analyze(
        TenantSnapshot snapshot,
        IReadOnlyDictionary<string, double>? monthlyPricePerSeat = null)
    {
        var insights = new List<LicenseInsight>();
        var prices = monthlyPricePerSeat ?? new Dictionary<string, double>();

        if (snapshot.Licenses.Count == 0)
        {
            insights.Add(NoLicenseData());
            return insights;
        }

        AddUnusedCapacity(insights, snapshot, prices);
        AddOversubscribed(insights, snapshot, prices);
        AddE5Gap(insights, snapshot);
        AddCopilotPrerequisites(insights, snapshot);
        AddCopilotLabelGap(insights, snapshot);
        AddSkuMix(insights, snapshot);
        return insights;
    }

    private static LicenseInsight NoLicenseData() =>
        new(
            "LIC-000", "No licence data collected",
            "SKU inventory is empty, so optimisation cannot be performed.",
            "Run discovery with Organization.Read.All consent or attach the admin-center licence report.",
            Severity.Medium, 0);

    /// <summary>Seats that nobody uses. One insight per SKU with ten or more free seats.</summary>
    private static void AddUnusedCapacity(
        List<LicenseInsight> insights, TenantSnapshot snapshot, IReadOnlyDictionary<string, double> prices)
    {
        foreach (var sku in snapshot.Licenses.Where(l => l.Enabled - l.Consumed >= 10))
        {
            var free = sku.Enabled - sku.Consumed;
            insights.Add(new LicenseInsight(
                $"LIC-UNUSED-{sku.PartNumber}",
                $"Unused capacity in {sku.PartNumber}",
                $"{free} of {sku.Enabled} seats are unassigned.",
                "Reclaim or right-size the subscription at renewal; confirm no planned onboarding depends on the seats.",
                Severity.Low, Opportunity(prices, sku.PartNumber, free)));
        }
    }

    /// <summary>More seats assigned than enabled. One insight per SKU.</summary>
    private static void AddOversubscribed(
        List<LicenseInsight> insights, TenantSnapshot snapshot, IReadOnlyDictionary<string, double> prices)
    {
        foreach (var sku in snapshot.Licenses.Where(l => l.Consumed > l.Enabled))
        {
            insights.Add(new LicenseInsight(
                $"LIC-OVER-{sku.PartNumber}",
                $"{sku.PartNumber} is over-assigned",
                $"{sku.Consumed} assigned against {sku.Enabled} enabled seats.",
                "Resolve the assignment inconsistency before the next true-up to avoid billing surprises.",
                Severity.High, Opportunity(prices, sku.PartNumber, sku.Consumed - sku.Enabled)));
        }
    }

    private static void AddE5Gap(List<LicenseInsight> insights, TenantSnapshot snapshot)
    {
        var hasE3 = snapshot.HasLicenseContaining("E3") ||
                    snapshot.HasLicenseContaining("G3") ||
                    snapshot.HasLicenseContaining("A3");
        if (!hasE3 || snapshot.IsE5Class)
        {
            return;
        }

        insights.Add(new LicenseInsight(
            "LIC-E5-GAP",
            "E3-class licensing limits Purview capability",
            "Insider Risk, advanced eDiscovery, Audit Premium, adaptive protection and advanced auto-labelling require E5/A5/G5 or add-ons.",
            "Either upgrade the in-scope population to E5, purchase the specific Purview add-ons, or record the affected controls as compensating manual controls.",
            Severity.High, 0));
    }

    private static void AddCopilotPrerequisites(List<LicenseInsight> insights, TenantSnapshot snapshot)
    {
        if (snapshot.CopilotLicenses <= 0 || snapshot.IsE5Class)
        {
            return;
        }

        insights.Add(new LicenseInsight(
            "LIC-COPILOT-PREREQ",
            "Copilot is assigned without E5-class data controls",
            $"{snapshot.CopilotLicenses} Copilot licence(s) exist but no E5/A5/G5 SKU was detected.",
            "Microsoft 365 Copilot requires a base licence plus sufficient data protection; confirm prerequisites and labels before rollout.",
            Severity.High, 0));
    }

    private static void AddCopilotLabelGap(List<LicenseInsight> insights, TenantSnapshot snapshot)
    {
        if (snapshot.CopilotLicenses <= 0 || snapshot.SensitivityLabelCount >= 4)
        {
            return;
        }

        insights.Add(new LicenseInsight(
            "LIC-COPILOT-LABELS",
            "Copilot rollout outpaces labelling",
            "Copilot can surface any content the user can already access, including unlabelled sensitive files.",
            "Complete the label taxonomy and publish before expanding Copilot to more users.",
            Severity.High, 0));
    }

    private static void AddSkuMix(List<LicenseInsight> insights, TenantSnapshot snapshot)
    {
        var families = snapshot.Licenses
            .GroupBy(l => Family(l.PartNumber))
            .Where(g => g.Key != "Other" && g.Count() > 2)
            .ToList();

        foreach (var family in families)
        {
            insights.Add(new LicenseInsight(
                $"LIC-MIX-{family.Key}",
                $"Multiple {family.Key} SKUs in use",
                $"{family.Count()} {family.Key} SKUs: {string.Join(", ", family.Select(l => l.PartNumber))}.",
                "Consolidate overlapping SKUs to reduce cost and simplify capability reporting.",
                Severity.Low, 0));
        }
    }

    private static double Opportunity(
        IReadOnlyDictionary<string, double> prices, string partNumber, int seats) =>
        prices.TryGetValue(partNumber, out var price) ? Math.Round(Math.Max(0, seats) * price, 2) : 0;

    public static double UtilizationPercent(LicenseSku sku) =>
        sku.Enabled == 0 ? 0 : Math.Round(sku.Consumed * 100.0 / sku.Enabled, 1);

    private static string Family(string partNumber)
    {
        if (partNumber.Contains("E5", StringComparison.OrdinalIgnoreCase) || partNumber.Contains("A5", StringComparison.OrdinalIgnoreCase) || partNumber.Contains("G5", StringComparison.OrdinalIgnoreCase)) return "E5";
        if (partNumber.Contains("E3", StringComparison.OrdinalIgnoreCase) || partNumber.Contains("A3", StringComparison.OrdinalIgnoreCase) || partNumber.Contains("G3", StringComparison.OrdinalIgnoreCase)) return "E3";
        if (partNumber.Contains("PURVIEW", StringComparison.OrdinalIgnoreCase)) return "Purview";
        if (partNumber.Contains("COPILOT", StringComparison.OrdinalIgnoreCase)) return "Copilot";
        return "Other";
    }
}
