# Windows UI checklist

Run this on Windows against the current `main` build. Read the exact text in each step. A different
text is the fault, not a wording choice.

Before you start: run `dotnet build PurviewGovernanceCopilot.sln -c Release` so the app is the new one.

## 1. Administrator sign-in (IDN-01)

1. Open **Settings**, then **Connect a tenant — plug-and-play**.
2. Leave **Tenant ID** empty and select **Sign in as administrator**.
3. A Windows account window (the Windows broker) or your browser opens. The error text
   `A window handle must be configured` must not appear.
4. After you sign in, the status reads: `Signed in as <account> with read access to <tenant>; detected tenant <guid>.`
5. **Tenant ID** now holds that guid.

Record: broker window or browser, the status text, and the tenant id.

## 2. Theme switch

1. **Settings → Appearance → Theme**. Select **Light**.
2. The window, side bar and cards turn light at once. The line to the right reads:
   `Light theme applied immediately (window background #F4F6FA). Save settings to keep it.`
3. Select **Dark**. The window turns dark and the line reads:
   `Dark theme applied immediately (window background #0B1220). Save settings to keep it.`
4. Restart the app. The saved theme is used again.

If "The palette did not switch…" appears, copy that whole sentence.

## 3. Drop-down values

In **Settings**, pick a value in each drop-down and look at the closed box after the list closes:

| Drop-down | The closed box must show |
| --- | --- |
| Application theme | `Dark`, `Light` or `System` |
| Auth mode | `Certificate` or the mode you picked |
| Cloud environment | `Commercial`, `Gcc`, `GccHigh` or `Dod` |
| Custom provider kind | the kind you picked, for example `OpenAi` |

A closed box with no text is a failure. There is no built-in provider drop-down any more.

## 4. Demo and live switch

1. **Assessment**. Tick **Demo data (sample tenant)**.
2. The line reads: `Demo data: the built-in sample tenant. No tenant is contacted.`
3. The main button reads **Run demo assessment**. Select it.
4. The status reads `Completed <time> UTC · overall <score>/100 · …`, and the tenant card ends with
   `(demo data)`.
5. Open **Executive Dashboard**. No "An unexpected error occurred" window appears.
6. Return to **Assessment** and clear the tick. The line reads:
   `Live tenant: the run reads the tenant saved in Settings.` The button reads **Discover tenant**.
7. Restart the app and open **Assessment**. The tick is as you left it.

## 5. Windows smoke tests

Run these on Windows. They skip on Linux.

```
dotnet test tests/PurviewCopilot.UI.SmokeTests -c Release
```

Three of the tests cover this page set: a closed drop-down must draw its value, the theme switch must
repaint a themed border and the window background brush, and the Assessment demo switch must run the
sample tenant.

## 6. Pages changed in December

The code-quality pass changed three pages. Look at each one once.

1. **About**: the company name reads `Belle-Raja Corp` and the line under it reads
   `Identity, Cloud and Managed IT Services`.
2. **Approvers**: the role drop-down lists `Viewer`, `Analyst`, `Designer`, `Operator`, `Approver`,
   `Auditor` and `ApplicationAdministrator`. The closed box shows a role, not an empty box.
3. **Deployment**: open it with no plan yet. The buttons **Simulate**, **Submit for approval**,
   **Export package**, **Export script**, **Export rollback**, **Apply** and **Export decision pack**
   are greyed out, because each one needs a plan. **Build plan** is enabled when the selected mode
   allows a plan. **Import package**, **Export objects** and **Save IaC templates** are enabled.
   Build a plan, then check that the greyed-out buttons become enabled.

These three reads catch a broken static binding or a missing command. Record the text you see.
