# Windows UI checklist

Run this on Windows against the current `main` build. Read the exact text in each step. A different
text is the fault, not a wording choice.

Before you start: run `dotnet build PurviewGovernanceCopilot.sln -c Release` so the app is the new one.

Every step below was checked against the code on `main` (commit `15d718a`). The labels and texts are
the ones the code writes, not a guess.

## 1. Administrator sign-in (IDN-01)

1. Open **Settings**. Under the header **Connect a tenant — plug-and-play**, leave **Tenant ID** empty.
2. Select **Sign in as administrator**.
3. A Windows account window (the Windows broker) or your browser opens. The error text
   `A window handle must be configured` must not appear. A zero window handle takes the browser
   fallback instead.
4. After you sign in, the administrator status line under the button reads:
   `Signed in as <account> with read access to <tenant>; detected tenant <guid>.`
   The wizard status line reads:
   `Signed in interactively. Review the read-only Microsoft Graph permissions in step 3, then provision.`
5. **Tenant ID** now holds that guid.

If the sign-in does not finish, the wizard status reads
`Administrator sign-in did not complete, so provisioning stays locked.` Copy that sentence.

Record: broker window or browser, the status text, and the tenant id.

## 2. Theme switch

1. **Settings → Appearance → Theme**. Select **Light**.
2. The window, side bar and cards turn light at once. The line to the right reads:
   `Light theme applied immediately (window background #F4F6FA). Save settings to keep it.`
3. Select **Dark**. The window turns dark and the line reads:
   `Dark theme applied immediately (window background #0B1220). Save settings to keep it.`
4. Select **System**. The line reads:
   `Follows the Windows app theme. Applied immediately; save settings to keep it.`
5. Restart the app. The saved theme is used again.

If "The palette did not switch…" appears, copy that whole sentence. That text means a theme colour
key is missing from `Styles/Theme.xaml`.

## 3. Drop-down values

In **Settings**, pick a value in each drop-down and look at the closed box after the list closes:

| Drop-down | The closed box must show |
| --- | --- |
| Application theme | `Dark`, `Light` or `System` |
| Auth mode | the mode you picked: `Certificate`, `ManagedIdentity`, `Interactive` or `ClientSecret` |
| Cloud environment | `Commercial`, `Gcc`, `GccHigh` or `Dod` |
| Custom provider kind | the kind you picked, one of `OpenAi`, `AzureOpenAi`, `Anthropic`, `Gemini`, `DeepSeek`, `Grok`, `OpenRouter`, `Ollama`, `LmStudio`, `OpenWebUi` or `Custom` |

A closed box with no text is a failure. There is no built-in provider drop-down any more. The
**Kind** box in the custom provider form is the only provider drop-down.

## 4. Demo and live switch

1. **Assessment**. Tick **Demo data (sample tenant)**.
2. The line reads: `Demo data: the built-in sample tenant. No tenant is contacted.`
3. The main button reads **Run demo assessment**. Select it.
4. The status reads `Completed <time> UTC · overall <score>/100 · …`, and the tenant name ends with
   `(demo data)` because the sample tenant is named `contoso-sample (demo data)`.
5. Open **Executive Dashboard**. No "An unexpected error occurred" window appears.
6. Return to **Assessment** and clear the tick. The line reads:
   `Live tenant: the run reads the tenant saved in Settings.` The button reads **Discover tenant**.
   This button only reads the tenant; it does not change anything.
7. Restart the app and open **Assessment**. The tick is as you left it. The switch saves at once to
   the settings file.

## 5. Windows smoke tests

Run these on Windows. They skip on Linux.

```
dotnet test tests/PurviewCopilot.UI.SmokeTests -c Release
```

Three tests cover this page set:

- `AChosenComboBoxValueIsPaintedInTheClosedBox` — a closed drop-down must draw its value.
- `SwitchingTheThemeRepaintsAThemedElement` — the theme switch must repaint a themed border and the
  window background brush.
- `AssessmentPageRendersAndRunsTheSampleTenant` — the demo switch must run the sample tenant.

## 6. Pages changed in December

The code-quality pass changed three pages. Look at each one once.

1. **About**: the company name reads `Belle-Raja Corp` and the line under it reads
   `Identity, Cloud and Managed IT Services`.
2. **Approvers**: the **Role** drop-down lists `Change Manager`, `CAB Member`, `Governance Officer`,
   `Compliance Officer`, `Risk Officer` and `Business Owner`. The closed box shows a role, not an
   empty box. These are approval roles, not Microsoft Entra roles.
3. **Deployment**: open it with no plan yet.
   - These buttons are enabled, because they need no plan:
     **Export existing tenant objects (.ps1)**, **Save IaC templates (ARM/Bicep/Terraform)** and
     **Import plan**.
   - **Build change plan** is enabled for every mode except **AssessmentOnly**. In **AssessmentOnly**
     it is greyed out. In **OneClickRecommended** the app builds the plan as soon as you pick the
     mode, so the button may already be greyed out with a plan on the page.
   - These buttons are greyed out until a plan exists: **Simulate (what-if)**,
     **Submit for approval**, **Export JSON**, **Export PowerShell**, **Export rollback**,
     **Apply (gated)** and **Export decision pack (.md)**.
   - **Approve**, **Reject** and **Request changes** stay greyed out until an approval request
     exists. The phase buttons (**Simulate + backup phase**, **Back up tenant objects**,
     **Approve phase**, **Execute approved phase (live)**, **Mark rolled back**) each need their own
     earlier phase.
   - Build a plan, then check that the greyed-out buttons become enabled.

These three reads catch a broken static binding or a missing command. Record the text you see.
