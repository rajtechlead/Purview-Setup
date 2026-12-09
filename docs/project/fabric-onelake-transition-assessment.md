# Fabric and OneLake transition assessment — December 2026

**Checked:** 9 December 2026. **Method:** Microsoft Learn first, then the Microsoft announcement and
Fabric blog for status. Every claim below carries its source URL, its last-updated date where the page
shows one, and whether it is **GA**, **preview** or **announced**.

**What this document is not.** It does not claim one-to-one parity between the classic Microsoft
Purview data-governance capabilities and Fabric or OneLake. It does not automate a migration. It
records what is verified, what has no verified equivalent, and what the owner must decide before any
work is scheduled.

**Scope.** The governance outcomes this product assesses (the sixteen modules), whether Fabric or
OneLake now carries each one, and the licence, permission and sequence a transition would need.

## 1. What changed

| Fact | Status | Source (last updated) |
| --- | --- | --- |
| Microsoft Purview data governance (Data Map, Unified Catalog, Workflows, Azure Purview governance) is in maintenance mode, announced 12 November 2026, support ends **12 November 2027**. Existing accounts keep working until then; new data-governance accounts can no longer be created. Purview data security and compliance are **not** retiring. | Announced | [Microsoft data-governance announcement](https://techcommunity.microsoft.com/blog/microsoft-security-blog/a-next-step-in-the-evolution-of-the-microsoft-data-governance-strategy/4572227) (12 Nov 2026); [Purview data-governance overview](https://learn.microsoft.com/en-us/purview/data-governance-overview) (12 Nov 2026) |
| Microsoft points customers to Fabric and the OneLake catalog for data governance. The reviewed Learn pages name no supported bulk migration or export tool from classic Data Map to the OneLake catalog. | Announced; no automated path verified | [Partner Center announcement](https://learn.microsoft.com/en-us/partner-center/announcements/2026-november) (25 Nov 2026) |
| The **OneLake catalog** is Fabric's catalog. Its Explore and Govern experiences cover discovery, governance insights, recommended actions, domains, endorsements and lineage. Govern reached GA in the September 2026 release wave. | GA | [OneLake catalog overview](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-overview) (26 Aug 2026); [Fabric What's New](https://learn.microsoft.com/en-us/fabric/fundamentals/whats-new) (16 Nov 2026) |
| "Microsoft Purview in Fabric" is the **protection and compliance** integration (labels, DLP, audit, risk, compliance). It does not replace the OneLake catalog and does not by itself need a separate Purview account. | GA; per-capability status varies | [Use Microsoft Purview with Fabric](https://learn.microsoft.com/en-us/fabric/governance/microsoft-purview-fabric) (29 Sep 2026); [Governance and compliance in Fabric](https://learn.microsoft.com/en-us/fabric/governance/governance-compliance-overview) (29 Sep 2026) |

**Consequence for this product.** `DSC-15` (Data Map and Unified Catalog) already tells the owner not to
create a new legacy account. That instruction now has a date: any Data Map work is maintenance and
transition planning up to 12 November 2027. It is not a platform to build on.

## 2. Governance outcomes mapped to verified Fabric capabilities

Status key: **Supported** — a verified capability carries the outcome; **Limited** — verified, with
named restrictions; **Gap** — no verified Fabric equivalent; **Unverified** — no source settled it.

| Product module | Governance outcome | Fabric / OneLake today | Status | Evidence |
| --- | --- | --- | --- | --- |
| Sensitivity Labels | Labels on data items, default and inherited | Fabric items and Power BI items can carry sensitivity labels. Downstream inheritance is on by default for Power BI → Power BI, Fabric → Fabric and Fabric → Power BI, but **not** Power BI → Fabric. Mandatory labeling is complete for Power BI items only. | Limited | [Information protection in Fabric](https://learn.microsoft.com/en-us/fabric/governance/information-protection) (13 Jul 2026) |
| Auto-labeling | Client- and service-side auto-labelling | Auto-labelling remains a Purview capability. The reviewed Fabric pages cover labels and default labels on items, not service-side auto-label rule evaluation inside Fabric. | Unverified | [Information protection in Fabric](https://learn.microsoft.com/en-us/fabric/governance/information-protection) (13 Jul 2026) |
| Data Loss Prevention | DLP policies over the data estate | DLP for Fabric covers semantic models, lakehouses, warehouses and KQL databases. The March 2026 expansion, DLP Restrict Access for structured OneLake data, was **preview** and added SQL database, KQL database and warehouse coverage. | Supported; preview for Restrict Access | [DLP overview](https://learn.microsoft.com/en-us/fabric/governance/data-loss-prevention-overview); [Configure DLP for Fabric](https://learn.microsoft.com/en-us/fabric/governance/data-loss-prevention-configure); [Fabric data-protection blog](https://blog.fabric.microsoft.com/en-US/blog/new-data-protection-capabilities-in-microsoft-fabric-native-security-for-the-modern-data-estate/) (23 Mar 2026) |
| Endpoint DLP | DLP on the Windows endpoint | Not a Fabric capability. Endpoint DLP stays in Purview. | Gap | — |
| Data Classification | Sensitive-information types and classification | Classification stays in Purview; Fabric carries the resulting labels. Fabric-side classifier behaviour is not settled by the reviewed pages. | Unverified | [Use Microsoft Purview with Fabric](https://learn.microsoft.com/en-us/fabric/governance/microsoft-purview-fabric) (29 Sep 2026) |
| Records Management | Retention labels, disposition review, file plan | No verified Fabric-item records management equivalent in the reviewed pages. Retention and disposition remain Purview and Microsoft 365 workloads. | Gap | — |
| Data Lifecycle | Retention policies across locations | Same as Records Management: Purview retention, not a Fabric catalog capability. | Gap | — |
| Audit | Who did what, on which item | Fabric exposes audit through Purview; the Copilot integration page names auditing as supported. Audit coverage of every Fabric item type was not enumerated. | Limited | [Purview for Copilot in Fabric](https://learn.microsoft.com/en-us/purview/ai-copilot-fabric) (1 May 2026) |
| Insider Risk | Risk policies over user activity | Purview Insider Risk Management is named in the product's `DSC-16` gap. It is not a Fabric catalog feature. | Gap | — |
| Communication Compliance | Supervision of communications | Not a Fabric capability. | Gap | — |
| eDiscovery | Holds, searches, review sets | Not a Fabric capability. | Gap | — |
| DSPM | Posture over data estate | DSPM for AI covers Copilot in Fabric, including Fabric workspace risk assessments. Prerequisites include an app or service principal, Fabric-admin access and pay-as-you-go billing. | Supported for AI interactions; full DSPM inventory unverified | [Purview for Copilot in Fabric](https://learn.microsoft.com/en-us/purview/ai-copilot-fabric) (1 May 2026); [DSPM for AI considerations](https://learn.microsoft.com/en-us/purview/dspm-for-ai-considerations) (1 May 2026) |
| Compliance Manager | Improvement actions and score | No public API exists; `DSC-11` already records this. Fabric does not change it. | Gap | — |
| AI Governance | Controls over AI prompts, responses and agents | DSPM for AI monitors Copilot and agent interactions. The reviewed page states that sensitivity-label application, encryption without labels and DLP do **not** apply to those AI interactions. | Limited | [Purview for Copilot in Fabric](https://learn.microsoft.com/en-us/purview/ai-copilot-fabric) (1 May 2026) |
| Copilot Governance | Readiness derived from labels and audit | Readiness is still derived by this product from collected labels and audit signals. Fabric Copilot has its own capacity prerequisites (paid Fabric capacity), which are **not** governance prerequisites. | Unverified | [Copilot in Fabric Data Warehouse](https://learn.microsoft.com/en-us/fabric/data-warehouse/copilot) (2 Sep 2026) |
| Data Map and Unified Catalog (`DSC-15` scope) | Sources, scans, domains, lineage, data quality | The OneLake catalog carries discovery, domains, endorsements and lineage for Fabric items. Data quality and scan management for non-Fabric sources were not verified as catalog features. | Limited; classic Data Map retires 12 Nov 2027 | [OneLake catalog overview](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-overview) (26 Aug 2026); [Govern with OneLake catalog](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-govern) (26 Aug 2026) |
| Native access control (not a product module) | Who can read the data itself | **OneLake security** is GA: role-based, data-plane access defined per item, separate from workspace and item permissions. | Supported | [OneLake security update](https://community.fabric.microsoft.com/t5/Fabric-Updates-Blog/New-OneLake-security-improvements-for-Microsoft-Fabric/ba-p/5314377) (28 Jul 2026); [OneLake data security](https://learn.microsoft.com/en-us/fabric/onelake/security/get-started-security) (1 Sep 2026) |

## 3. Gaps, stated plainly

- **Five product modules have no verified Fabric equivalent:** Endpoint DLP, Records Management, Data
  Lifecycle, Insider Risk, Communication Compliance and eDiscovery. They stay Microsoft 365 and
  Purview workloads. A transition to Fabric does not carry them.
- **Classification and auto-labelling** are Purview capabilities; Fabric consumes their output as
  item labels. Do not describe Fabric as classifying data.
- **Labels do not flow from Power BI to Fabric.** Inheritance runs Fabric → Power BI, not the reverse.
- **DLP enforcement over structured OneLake data ("Restrict Access") was preview** in March 2026. A
  production claim must say preview and name the item types it covered.
- **DLP and labels are not applied to Copilot and agent interactions** in Fabric, per Microsoft's own
  limitation.
- **No supported automated migration** from classic Data Map, Unified Catalog, glossary or workflows to
  the OneLake catalog was verified. Plan a rebuild of outcomes, not a transfer of objects.
- **Data products** are not verified as a distinct OneLake catalog object; the classic Unified Catalog
  data-product concept must not be assumed to move unchanged.
- **A legacy Purview role to Fabric role crosswalk is not verified.** Do not map Purview roles onto
  Fabric admin or domain admin without a recorded test.

## 4. Licensing

| Need | What is verified | Source |
| --- | --- | --- |
| Fabric catalog and governance (OneLake catalog, domains, endorsements, metadata scanning) | Included with a Fabric licence or capacity: an F SKU, or a Power BI Premium P SKU that supports Fabric. Microsoft's announcement says Fabric governance is included in capacity and not billed through a separate meter. | [Governance and compliance in Fabric](https://learn.microsoft.com/en-us/fabric/governance/governance-compliance-overview) (29 Sep 2026); [Fabric licences](https://learn.microsoft.com/en-us/fabric/enterprise/licenses) (15 Jun 2026) |
| Configuring DLP for Fabric | Microsoft 365 E5, E5 Compliance, E5 Information Protection and Governance, or Purview capacities. E5 is one path, not a universal prerequisite. | [Configure DLP for Fabric](https://learn.microsoft.com/en-us/fabric/governance/data-loss-prevention-configure) |
| DSPM for AI over Copilot in Fabric | Purview pay-as-you-go billing must be enabled, and the tenant setting **Allow Microsoft Purview to secure AI interactions** must be on (documented as on by default). | [Purview for Copilot in Fabric](https://learn.microsoft.com/en-us/purview/ai-copilot-fabric) (1 May 2026) |
| Security Copilot / SCU | No governance capability in this assessment needs an SCU allocation. Do not present an SCU purchase as a governance prerequisite. | [Copilot in Fabric Data Warehouse](https://learn.microsoft.com/en-us/fabric/data-warehouse/copilot) (2 Sep 2026) |

## 5. Permissions

- **Fabric administrator** — tenant settings, domains, domain administrators and contributors.
  ([Fabric admin roles](https://learn.microsoft.com/en-us/fabric/admin/roles))
- **Domain administrator / domain contributor** — manage one domain, its contributors and its
  workspaces. ([Domains](https://learn.microsoft.com/en-us/fabric/governance/domains))
- **Capacity administrator** — capacity controls inside the OneLake catalog Govern experience.
  ([Govern with OneLake catalog](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-govern), 26 Aug 2026)
- **Workspace and item permissions** remain separate from both the catalog and OneLake security.
- **Data steward** is documented as a persona, not as one tenant-wide role with fixed permissions.
  Treat it as a responsibility, not a role id.
- **OneLake security roles** control data-plane reads and writes, per item.
- The catalog hides what a user may not see; there is no single "governance admin" that reads
  everything without the matching role.

## 6. Sequence for a transition

1. **Inventory the outcomes that must survive.** Use the sixteen modules and the classic Data Map
   contents. Mark each as Supported, Limited, Gap or Unverified in this document's table.
2. **Check the licence path.** Confirm the Fabric capacity (F SKU or P SKU) and the Purview path for
   DLP and DSPM for AI. Record the meter, not just the product name.
3. **Assign the roles.** Fabric administrator, domain administrators and capacity administrators, with
   named people. Do not reuse Purview role names as a crosswalk.
4. **Create the domains and attach workspaces** before any label or DLP policy, so policy scope matches
   the intended business boundaries.
5. **Publish and verify labels** on a pilot item of each supported type, then prove inheritance
   Fabric → Power BI and note that Power BI → Fabric does not inherit.
6. **Turn on DLP** for semantic models, lakehouses, warehouses and KQL databases. If Restrict Access
   for structured data is used, label it preview and name the item types.
7. **Define OneLake security roles** for the pilot items and prove that a workspace reader without the
   bucket role cannot read the data.
8. **Enable DSPM for AI** for Copilot in Fabric (tenant setting plus pay-as-you-go) and record what it
   does and does not cover.
9. **Record the gap list** for the modules Fabric does not carry, so no report claims parity.
10. **Set the transition date against 12 November 2027** and keep classic Data Map work in maintenance
    mode until then.

## 7. Approvals and decisions needed

| Decision | Why it is needed | Recommended answer |
| --- | --- | --- |
| Does Fabric governance enter the product's assessed scope? | `DSC-15` and `DSC-16` are owner-run portal rows today. Assessing Fabric items needs Fabric APIs or a portal runbook, and a licence. | Keep the portal runbook for now; add a requirement row only if the owner wants Fabric items assessed automatically. |
| Which licence path is approved? | DLP configuration and DSPM for AI have different meters from Fabric capacity. | Owner states the capacity and Purview path before any pilot. |
| Is a pilot authorised? | Steps 4 to 8 change a live tenant. | One domain, one workspace and one item of each supported type. |
| Who accepts the gap list? | Six modules have no Fabric equivalent. | The owner accepts the list in section 3 before any parity wording is used. |

No tenant, licence, Fabric capacity or portal was contacted for this assessment. Nothing here was
executed against a live service.

## 8. Not verified

- A Microsoft-supported automated migration or export tool from classic Data Map to the OneLake
  catalog.
- A complete legacy Purview role to Fabric role mapping.
- Whether data products exist as a OneLake catalog object.
- The full DSPM for AI data-collection inventory.
- Auto-labelling rule behaviour inside Fabric items.
- Data quality and scan management for non-Fabric sources in the OneLake catalog.
- GA status of every label and DLP capability: the pages describe them as supported, not all as GA.

## 9. Sources

All last-updated dates are the ones the pages showed on 9 December 2026.

1. [A next step in the evolution of the Microsoft data governance strategy](https://techcommunity.microsoft.com/blog/microsoft-security-blog/a-next-step-in-the-evolution-of-the-microsoft-data-governance-strategy/4572227) (12 Nov 2026)
2. [Purview data-governance overview](https://learn.microsoft.com/en-us/purview/data-governance-overview) (12 Nov 2026)
3. [Partner Center announcements, November 2026](https://learn.microsoft.com/en-us/partner-center/announcements/2026-november) (25 Nov 2026)
4. [OneLake catalog overview](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-overview) (26 Aug 2026)
5. [Govern with OneLake catalog](https://learn.microsoft.com/en-us/fabric/governance/onelake-catalog-govern) (26 Aug 2026)
6. [Fabric What's New](https://learn.microsoft.com/en-us/fabric/fundamentals/whats-new) (16 Nov 2026)
7. [Use Microsoft Purview with Fabric](https://learn.microsoft.com/en-us/fabric/governance/microsoft-purview-fabric) (29 Sep 2026)
8. [Governance and compliance in Fabric](https://learn.microsoft.com/en-us/fabric/governance/governance-compliance-overview) (29 Sep 2026)
9. [Information protection in Fabric](https://learn.microsoft.com/en-us/fabric/governance/information-protection) (13 Jul 2026)
10. [Data loss prevention overview](https://learn.microsoft.com/en-us/fabric/governance/data-loss-prevention-overview)
11. [Configure DLP for Fabric](https://learn.microsoft.com/en-us/fabric/governance/data-loss-prevention-configure)
12. [New data-protection capabilities in Microsoft Fabric](https://blog.fabric.microsoft.com/en-US/blog/new-data-protection-capabilities-in-microsoft-fabric-native-security-for-the-modern-data-estate/) (23 Mar 2026)
13. [Purview for Copilot in Fabric](https://learn.microsoft.com/en-us/purview/ai-copilot-fabric) (1 May 2026)
14. [DSPM for AI considerations](https://learn.microsoft.com/en-us/purview/dspm-for-ai-considerations) (1 May 2026)
15. [Fabric licences and capacity](https://learn.microsoft.com/en-us/fabric/enterprise/licenses) (15 Jun 2026)
16. [Fabric admin roles](https://learn.microsoft.com/en-us/fabric/admin/roles)
17. [Domains](https://learn.microsoft.com/en-us/fabric/governance/domains)
18. [OneLake security update](https://community.fabric.microsoft.com/t5/Fabric-Updates-Blog/New-OneLake-security-improvements-for-Microsoft-Fabric/ba-p/5314377) (28 Jul 2026)
19. [OneLake data security](https://learn.microsoft.com/en-us/fabric/onelake/security/get-started-security) (1 Sep 2026)
20. [OneLake shortcuts](https://learn.microsoft.com/en-us/fabric/onelake/onelake-shortcuts) (8 Nov 2026)
