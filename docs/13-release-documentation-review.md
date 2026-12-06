# 13 — Release documentation review

This review closes the documentation-coverage part of release gate **G11**. It is a local,
reproducible review of the checked-in guides, not a substitute for an independent audit or a
Windows assistive-technology pass.

## Gate coverage

| G11 area | Evidence in the repository |
| --- | --- |
| User workflows | [User guide](04-user-guide.md): first run, dashboard, assessment, deployment, monitoring, audit insights, reports, AI, settings, help/about |
| Administration | [Admin guide](05-admin-guide.md): supported platforms, build/publish, Entra registration, install, upgrade/rollback, operations, troubleshooting, logs, uninstall, support |
| Security | [Security architecture](03-security-architecture.md): objectives, authentication, AI privacy, cryptography, STRIDE threat model, OWASP/ASVS/CIS review; [security assurance](10-security-assurance.md) covers SDL/SSDF |
| API | [Collaboration service](11-collaboration-service.md): host configuration, endpoints, status codes and client contract |
| Permissions | [Collaboration service](11-collaboration-service.md) role matrix plus [Entra permissions tracker](project/trackers/03-entra-permissions.csv) |
| Operations | [Admin guide](05-admin-guide.md) §6 runbook, phased rollout, MSP roles and unattended CLI |
| Troubleshooting | [Admin guide](05-admin-guide.md) §7–§8 and [installer guide](12-windows-installer-guide.md) §9 |
| Build and install | [Admin guide](05-admin-guide.md) §2/§4 and [Windows build and EXE installer guide](12-windows-installer-guide.md) |

The [README](../README.md) documentation index links every guide, and the requirements dashboard
links the tracker set.

## Accessibility review

The implemented XAML has a static accessibility review guarded by
`XamlAccessibilityTests` (5 tests):

- every view is well-formed XAML;
- every text box, combo box, password box, slider, check box and radio button has an accessible
  name or labelled-by relationship;
- every button has readable text or an explicit automation name;
- no element is removed from the tab order or has tab navigation disabled;
- theme text colours meet WCAG AA 4.5:1 contrast on each surface, including white on the primary
  accent.

The user guide records the operator-facing accessibility behavior in §11: tab reachability, colour
never being the only signal and per-monitor DPI scaling.

**Not proved here:** an actual Windows screen-reader pass (Narrator or NVDA) and high-contrast
theme behavior. Those remain the missing proof in `UX-07`, which stays **Implemented**. This review
does not claim runtime assistive-technology support.

## Reproduce

```bash
dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release \
  --filter "FullyQualifiedName~XamlAccessibilityTests|FullyQualifiedName~ReleaseDocumentationReviewTests"
```

## Result

Local documentation coverage and the static accessibility review are complete. G11 can be marked
**Pass** for documentation coverage; `UX-07` remains an externally gated accessibility item, and
the release decision is still governed by the other open gates.
