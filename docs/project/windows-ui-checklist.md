# Windows UI checklist

Run this on Windows against the current `main` build. Read the exact text in each step. A different
text is the fault, not a wording choice.

Before you start: run `dotnet build PurviewGovernanceCopilot.sln -c Release` so the app is the new one.

Every step below was checked against the code on `main` (commit `3e41134`, 11 December 2026). The
labels and texts are the ones the code writes, not a guess.

**How to read the proof lines**
- **Proof:** the file and line that write the text, or the test that asserts it. A local test runs on
  Linux. A smoke test runs only on Windows.
- **Windows only:** what the Linux run cannot see. Only your run proves it. These are the drawing,
  repainting and window-opening steps.

Nothing on this page has been seen on a Windows screen by the agent. The code facts are checked; the
pixels are not.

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

**Proof:** the status line is built in `src/PurviewCopilot.Infrastructure/Auth/EntraInteractiveSignIn.cs:82`.
The wizard line and its failure form are in `src/PurviewCopilot.UI/ViewModels/SettingsViewModel.cs:643`
and `:644`. The tenant id is copied at `SettingsViewModel.cs:640`. The browser fallback is
`WindowsBrokerSignIn.TryCreateOptions`, which returns null when the handle is zero or the host is not
Windows. The test project asserts none of this on Linux, because no window opens there.

**Windows only:** that a broker or browser window really opens, that the error text is absent, and the
account and tenant values in the status line.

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

**Proof:** the three sentences are built in `src/PurviewCopilot.UI/ViewModels/SettingsViewModel.cs:312`,
`:316` and `:320`. The two hex values are the palette colours: light `#F4F6FA` at
`src/PurviewCopilot.UI/Styles/Theme.xaml:28`, dark `#0B1220` at `:6`. The smoke test
`SwitchingTheThemeRepaintsAThemedElement` repaints a themed border and checks the window background
brush. It is a Windows test.

**Windows only:** that the window, side bar and cards repaint, and that the saved theme returns after
a restart.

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

**Proof:** the value lists are the enum definitions: `AppTheme` at `src/PurviewCopilot.Domain/Models.cs:499`,
`AuthMode` at `Models.cs:490`, `CloudEnvironment` at `src/PurviewCopilot.Domain/Enums.cs:195`. The
provider kinds come from `SettingsViewModel.cs:268`, which lists `Enum.GetValues<AiProviderKind>()`.
The smoke test `AChosenComboBoxValueIsPaintedInTheClosedBox` asserts that a closed box draws its
value. It is a Windows test.

**Windows only:** the closed-box text on screen for each of the four boxes.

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

**Proof:** the two lines and the two button labels are in
`src/PurviewCopilot.UI/ViewModels/AssessmentViewModel.cs:133` to `:136`. The sample tenant name is
`src/PurviewCopilot.Application/Demo/DemoTenant.cs:14`. The smoke test
`AssessmentPageRendersAndRunsTheSampleTenant` runs the sample tenant and renders the page. It is a
Windows test.

**Windows only:** the status line and score, the dashboard after the demo run, and the tick after a
restart.

## 5. Windows smoke tests

Run these on Windows. They skip on Linux.

```
dotnet test tests/PurviewCopilot.UI.SmokeTests -c Release
```

Seven tests cover this page set:

- `AChosenComboBoxValueIsPaintedInTheClosedBox` — a closed drop-down must draw its value (step 3).
- `SwitchingTheThemeRepaintsAThemedElement` — the theme switch must repaint a themed border and the
  window background brush (step 2).
- `AssessmentPageRendersAndRunsTheSampleTenant` — the demo switch must run the sample tenant (step 4).
- `SettingsPageRendersAndSavesTheCurrentSettings` — the settings page renders and saves (steps 1 to 4).
- `AboutPageRendersTheProductIdentityAndLegalNotice`, `ApproversPageRendersAndCarriesOneInvitationToVerified`
  and `DeploymentPageRendersAndBuildsAPlan` — step 6.

**Proof:** the tests are in `tests/PurviewCopilot.UI.SmokeTests/UiSmokeTests.cs`. They are marked
`WindowsUiFact`, so the Linux run skips them.

**Windows only:** the whole of step 5.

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

**Proof:** About: `src/PurviewCopilot.UI/ViewModels/AboutViewModel.cs:14` and `:15`. The desktop test
`AboutViewModelTests.AboutPageIdentifiesTheProductOwnerAndContact` asserts both strings.
Approvers: `src/PurviewCopilot.UI/ViewModels/ApproversViewModel.cs:87` returns
`SeparationOfDuties.RecommendedApproverRoles`, and `src/PurviewCopilot.Domain/Enums.cs:114` to `:117`
maps the six names to stages. Deployment: the command guards are in
`src/PurviewCopilot.UI/ViewModels/DeploymentViewModel.cs:156` to `:172`: `BuildPlanCommand` uses
`DeploymentModePolicy.AllowsPlan(Mode)`, the plan-gated commands use `Plan is not null`,
`ImportPackageCommand` uses `true`, and `ExportObjectsCommand` and `SaveIaCTemplatesCommand` have no
guard. The approval commands use `Approval is not null` at about `:180`. The automatic plan build in
**OneClickRecommended** is at about `:283`. The smoke test `DeploymentPageRendersAndBuildsAPlan`
asserts the button states that a plan changes.

**Windows only:** the text on screen, and which buttons look greyed out. The command guards are code
facts; the greyed pixels are not.
