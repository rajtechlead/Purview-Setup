# Microsoft lifecycle alignment — December 2026

**Checked:** 9 December 2026. **Method:** Microsoft Learn first, then the announcement or Message
Center notice. Each row names the date, what changes, what happens to existing configurations, the
replacement path, whether it is **announced**, **preview** or **GA**, the source URL and the page date.

**What this document is not.** It is not a claim that Microsoft Purview is retiring. Microsoft
retires individual experiences and workloads. The data security and compliance capabilities stay.
It also does not automate any migration.

## 1. What changed, and when

### 1.1 Defender for Cloud Apps file policies — two dates, not one

| Field | Detail |
| --- | --- |
| Dates | **6 January 2027** for SharePoint and OneDrive, **30 April 2027** for non-Microsoft workloads |
| What changes | File-based DLP policies retire from Defender for Cloud Apps. Defender for Cloud Apps keeps SaaS app discovery, posture management and threat detection. |
| Existing configurations | The migration tool creates the Purview policy but does **not** remove the original. Running both can cause enforcement conflicts, and some capabilities have no one-to-one equivalent, so each policy needs review. |
| Replacement | **Purview DLP** for detection and response, **Purview auto-labelling** for labelling. The automated tool covers the Microsoft workloads only. |
| Status | Announced. |
| Source | [Migrate Defender for Cloud Apps file policies to Purview](https://learn.microsoft.com/en-us/defender-cloud-apps/migrate-file-policies-to-purview) — last updated **9 Dec 2026**. Exact wording: "SharePoint and OneDrive workloads: January 6, 2027. Non-Microsoft workloads: April 30, 2027." |

**Correction to the earlier note.** The master-prompt audit said "6 Jan 2027" alone. That date
covers SharePoint and OneDrive only. Non-Microsoft workloads have until 30 April 2027.

### 1.2 DSPM classic and DSPM for AI classic

| Field | Detail |
| --- | --- |
| Date | Retirement complete **by the end of January 2027**; no exact day is published |
| What changes | The **DSPM classic** and **DSPM for AI classic** experiences in the Purview portal stop being available. DSPM itself is not retiring; the classic interfaces are. |
| Existing configurations | Microsoft tells organisations still using them to move their workflows. The notice does not say the classic configuration is migrated for you, and it does not say the classic data is deleted. |
| Replacement | The current experience: **Purview portal → Solutions → DSPM**. |
| Status | Announced retirement. Current DSPM is **GA**; partner solutions for non-Microsoft sources and the Data Security Posture Agent remain **preview**. |
| Source | Message Center notice MC1481315, published **28 Sep 2026**, last updated **1 Dec 2026** (archived copy: `https://msmessagecenter.com/MC1481315`); [DSPM overview](https://learn.microsoft.com/en-us/purview/data-security-posture-management-learn-about); [Purview release notes](https://learn.microsoft.com/en-us/purview/whats-new) |

### 1.3 Purview Data Governance

| Field | Detail |
| --- | --- |
| Dates | Announced **12 November 2026**; support ends **12 November 2027** |
| What changes | Data Map, Unified Catalog, Workflows and Azure Purview solutions reach end of support. New data-governance accounts can no longer be created. |
| Existing configurations | Maintenance mode until 12 November 2027. The notice does not promise that accounts or data are deleted on that day, and it gives no exact shutdown time. |
| Replacement | **Microsoft Fabric and the OneLake catalog.** See the [Fabric and OneLake transition assessment](fabric-onelake-transition-assessment.md). |
| Status | Announced support end. |
| What is not retiring | Purview data security and compliance, and the Purview portal, are explicitly out of scope. DSPM classic has its own separate retirement (1.2). |
| Source | [Microsoft data-governance announcement](https://techcommunity.microsoft.com/blog/microsoft-security-blog/a-next-step-in-the-evolution-of-the-microsoft-data-governance-strategy/4572227) (**12 Nov 2026**); [Unified Catalog](https://learn.microsoft.com/en-us/purview/unified-catalog) (**12 Nov 2026**); [Partner Center November 2026](https://learn.microsoft.com/en-us/partner-center/announcements/2026-november) (**25 Nov 2026**) |

### 1.4 Purview DLP and auto-labelling for non-Microsoft connected apps

| Field | Detail |
| --- | --- |
| Dates | Public preview **paused**; new public preview **15 March 2027**; GA **31 March 2027** (notice updated 8 Dec 2026) |
| What changes | During the pause, no new third-party-app DLP or auto-labelling policies can be created. |
| Scope | DLP for connected apps such as Google Workspace, Box, Dropbox, Salesforce, ServiceNow, AWS and Cisco Webex; auto-labelling locations listed as Google Workspace and Box. Policies use Defender for Cloud Apps connectors. |
| Replacement | This is itself the replacement for non-Microsoft file policies (1.1). It is not available for new policies until the preview restarts. |
| Status | **Preview**, currently paused. |
| Source | Message Center notice MC1449180, published **6 Aug 2026**, last updated **8 Dec 2026** (archived copy: `https://mc.merill.net/message/MC1449180`); [DLP for non-Microsoft connected applications](https://learn.microsoft.com/en-us/purview/dlp-non-microsoft-connected-applications) (**28 Aug 2026**, labelled preview) |

**Effect on 1.1.** The non-Microsoft file-policy deadline is 30 April 2027, but the replacement
cannot be configured for new policies until the preview restarts on 15 March 2027. That leaves about
six weeks. Plan the policy inventory before March, not after.

### 1.5 DSPM partner integrations leave preview

| Field | Detail |
| --- | --- |
| Date | **7 December 2026** (already passed) |
| What changes | The public-preview DSPM partner integrations for Varonis/Salesforce, BigID/Databricks, Cyera/Snowflake and OneTrust/GCP stop being available. Their data is no longer ingested, processed or displayed in DSPM. |
| Replacement | None stated. The notice gives no replacement path. Other DSPM capabilities are unaffected. |
| Status | **Preview** retirement. |
| Source | Message Center notice MC1545691, published **9 Nov 2026** (archived copy: `https://mc.merill.net/message/MC1545691`). No Microsoft Learn page was found for it. |

### 1.6 Search-UnifiedAuditLog PowerShell cmdlet

| Field | Detail |
| --- | --- |
| Date | **15 October 2027** |
| What changes | The `Search-UnifiedAuditLog` cmdlet retires. The unified audit log itself is not retiring, and portal audit search is not retiring. |
| Existing configurations | Scripts, reports and investigations that call the cmdlet must move. |
| Replacement | Microsoft Graph **AuditLogQuery API**, announced **GA in October 2026**; it exports up to one million records per query. |
| Status | Cmdlet retirement **announced**; replacement API **GA**. |
| Source | Message Center notice MC1505599, published **12 Oct 2026** (archived copy: `https://mc.merill.net/message/MC1505599`); [AuditLogQuery resource](https://learn.microsoft.com/en-us/graph/api/resources/security-auditlogquery) (**17 Jun 2026**) |

### 1.7 Already past — listed so no one re-plans them

- Classic Content Search and classic eDiscovery (Standard and Premium) retired **31 August 2025**.
  ([eDiscovery legacy solutions](https://learn.microsoft.com/en-us/purview/ediscovery), 31 Oct 2024)
- Classic Audit Search retired **30 November 2023**.
  ([Audit solutions](https://learn.microsoft.com/en-us/purview/audit-solutions-overview), 18 May 2026)

## 2. What this product must not claim

- **Not that Purview is retiring.** Only Data Governance (1.3) and two classic DSPM experiences
  (1.2) retire. Purview data security and compliance continue.
- **Not that Defender for Cloud Apps is retiring.** Only its file-based DLP policies retire; discovery,
  posture and threat detection stay.
- **Not that 6 January 2027 is the only file-policy date.** Non-Microsoft workloads have 30 April
  2027 (1.1).
- **Not that the migration tool removes the old policies.** It creates the new ones and leaves the
  originals in place, which can cause enforcement conflicts (1.1).
- **Not that every policy has a Purview equivalent.** Microsoft states that some capabilities do not
  map one-to-one.
- **Not that non-Microsoft app protection is available now.** The preview is paused until 15 March
  2027 (1.4).
- **Not that the DSPM partner integrations have a replacement.** None was published (1.5).
- **Not that the product performs any of this migration.** It reads, assesses and plans; it does not
  move policies, labels or catalog objects.

## 3. What the owner must do, in date order

| Before | Action | Why |
| --- | --- | --- |
| Now | Inventory Defender for Cloud Apps file policies and split them into SharePoint, OneDrive and non-Microsoft workloads. | The two deadlines differ by almost four months (1.1). |
| Now | List the workflows that still use DSPM classic or DSPM for AI classic, and the reports that read them. | Classic retires by the end of January 2027 and the configuration is not promised to move (1.2). |
| Now | Check whether any script or report calls `Search-UnifiedAuditLog`. | The replacement API is GA and the cmdlet retires in October 2027 (1.6). |
| Before 6 January 2027 | Recreate the SharePoint and OneDrive policies in Purview DLP or auto-labelling, test them, then disable the old ones. | Running both products on the same workload can conflict (1.1). |
| Before the end of January 2027 | Move DSPM work to the current DSPM experience. | Classic interfaces stop (1.2). |
| Before 15 March 2027 | Finish the non-Microsoft policy inventory and decide which policies have a Purview equivalent. | The replacement preview restarts on 15 March 2027 and no new third-party policies can be created before that (1.4). |
| Before 30 April 2027 | Recreate the non-Microsoft file policies in Purview and validate them. | Non-Microsoft file policies retire (1.1). |
| Before 12 November 2027 | Plan and run the Data Governance transition to Fabric and the OneLake catalog. | Support ends (1.3). |

These steps touch a live tenant. This product can plan and track them, but the work stays a portal
and Microsoft 365 admin task.

## 4. Not verified

- Any exact shutdown day for DSPM classic beyond "by end of January 2027".
- Whether classic DSPM configuration or data is migrated or deleted.
- Whether the Defender for Cloud Apps migration tool will support non-Microsoft workloads later.
- A replacement path for the four retired DSPM partner integrations.
- A dated retirement of the Purview portal or the compliance portal as a whole.
- A separate 2027 retirement of Defender for Cloud Apps legacy APIs.
- A Microsoft Learn page for the DSPM partner-integration retirement: only the Message Center copy was found.

## 5. Sources

1. [Defender for Cloud Apps file-policy migration](https://learn.microsoft.com/en-us/defender-cloud-apps/migrate-file-policies-to-purview) — 9 Dec 2026
2. MC1481315, DSPM classic retirement (archived) — 28 Sep 2026, updated 1 Dec 2026
3. [DSPM overview](https://learn.microsoft.com/en-us/purview/data-security-posture-management-learn-about)
4. [Purview release notes](https://learn.microsoft.com/en-us/purview/whats-new)
5. [Microsoft data-governance announcement](https://techcommunity.microsoft.com/blog/microsoft-security-blog/a-next-step-in-the-evolution-of-the-microsoft-data-governance-strategy/4572227) — 12 Nov 2026
6. [Unified Catalog](https://learn.microsoft.com/en-us/purview/unified-catalog) — 12 Nov 2026
7. [Partner Center announcements, November 2026](https://learn.microsoft.com/en-us/partner-center/announcements/2026-november) — 25 Nov 2026
8. MC1449180, non-Microsoft connected apps preview reschedule (archived) — 6 Aug 2026, updated 8 Dec 2026
9. [DLP for non-Microsoft connected applications](https://learn.microsoft.com/en-us/purview/dlp-non-microsoft-connected-applications) — 28 Aug 2026
10. MC1545691, DSPM partner integrations (archived) — 9 Nov 2026
11. MC1505599, Search-UnifiedAuditLog retirement (archived) — 12 Oct 2026
12. [Graph AuditLogQuery resource](https://learn.microsoft.com/en-us/graph/api/resources/security-auditlogquery) — 17 Jun 2026
13. [eDiscovery legacy solutions](https://learn.microsoft.com/en-us/purview/ediscovery) — 31 Oct 2024
14. [Audit solutions](https://learn.microsoft.com/en-us/purview/audit-solutions-overview) — 18 May 2026
