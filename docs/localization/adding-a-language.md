# Localization: where the text lives and how to add a language

This is the guide referenced by **FR-022 / SC-009** of `specs/027-localization-support`. It is
written so a translator can produce a complete new language working **only from the resource
files and this page**, with no access to source code, and so a maintainer knows where every
user-facing string lives and how the pieces fit.

---

## 1. The one-minute version

* Every piece of app-authored user-facing text is a `name` → `value` entry in a `.resx` file.
* The **neutral** file (no culture in the name, e.g. `MembersResource.resx`) **is** the
  Australian English (`en-AU`) baseline. It is the ultimate fallback for every other language.
* To add a language you copy each neutral `.resx` to `<Marker>.<culture>.resx`
  (e.g. `MembersResource.fr-FR.resx`), translate the `<value>` of each entry, and rebuild.
  **No code changes, no list to edit.** The app discovers the new set at runtime and offers it
  in Settings → General and on the first-run language screen (`/language-select`), listed by the
  language's own name.
* A key you have not translated *yet* falls back, key by key, to the Australian English value —
  never a blank, never a raw key — but a language the app **ships** must not rely on that: every
  shipped `<culture>.resx` is complete, and a new key is translated everywhere in the same change
  (§3.2, build-enforced — §8).

---

## 2. Where the resource files live

Text is grouped into fifteen **area** files (not one file per screen). Each area has a marker
class `<Name>Resource.cs` and, beside it, the neutral `<Name>Resource.resx` plus any
`<Name>Resource.<culture>.resx` translations.

| Area file | Project / folder | Owns |
|---|---|---|
| `SharedResource` | `src/StageFright.UI/Resources/Strings/` | Cross-cutting words used everywhere — Save, Cancel, Close, Yes, No, "Loading…", "Actions", "Status". |
| `DashboardResource` | `src/StageFright.UI/Resources/Strings/` | The Dashboard page and every dashboard tile caption. |
| `MembersResource` | `src/StageFright.UI/Resources/Strings/` | All Members screens and components. |
| `OrganisationsResource` | `src/StageFright.UI/Resources/Strings/` | The external-organisations register: list, detail, contacts and financial-history screens (spec 032). |
| `RehearsalsResource` | `src/StageFright.UI/Resources/Strings/` | All Rehearsals screens and the attendance grid. |
| `EventsResource` | `src/StageFright.UI/Resources/Strings/` | Events and AGM screens. |
| `FinanceResource` | `src/StageFright.UI/Resources/Strings/` | All Finance screens. |
| `SettingsResource` | `src/StageFright.UI/Resources/Strings/` | The Settings page and its tabs, including the language picker. |
| `SetupResource` | `src/StageFright.UI/Resources/Strings/` | The first-run Setup Wizard steps, plus the pre-wizard `/language-select` screen — the display-language picker is no longer a wizard step (spec 029). |
| `NavigationResource` | `src/StageFright.Core/Modules/Localization/Resources/` | Navigation-bar item titles and short labels, and the app shell chrome. |
| `ValidationResource` | `src/StageFright.Core/Modules/Localization/Resources/` | User-facing validation and domain-error message text. |
| `EnumsResource` | `src/StageFright.Core/Modules/Localization/Resources/` | The display text of every user-facing enumeration value (see §4.4). Shared so a status reads the same on a screen and in a printed report. |
| `SystemAccountsResource` | `src/StageFright.Core/Modules/Localization/Resources/` | The names of the built-in system accounts (Petty Cash, Undeposited Funds, Member Receivable, Tax Collected, Tax Receivable, Opening Balance Equity, Accumulated Surplus, Bad Debt Expense). The app renames those accounts whenever a language is applied, so screens, reports and exports all show the translated names. |
| `JournalDescriptionsResource` | `src/StageFright.Core/Modules/Localization/Resources/` | Default descriptions the app writes on a journal entry when the user gives none (a bank deposit with no note, a cash withdrawal with no purpose, a deposit reversal). They are stored when the entry is posted, so they keep the language in use at that time. |
| `ReportsResource` | `src/StageFright.Reports/Resources/` | PDF/CSV report titles, column headers, section labels, subtotal/total labels and fixed annotations. |

Each owning project sets `<NeutralLanguage>en-AU</NeutralLanguage>` in its `.csproj`, which is
why the neutral file is the `en-AU` baseline.

The Core localization plumbing (not text — you never edit these as a translator) lives in
`src/StageFright.Core/Localization/`: `ILocalizer` / `Localizer` (the facade call sites use),
`MissingKeyLoggingLocalizerFactory` (logs every fallback), `EnumLocalizationExtensions`
(`LocalizeEnum()`), and `MoneyFormatter` (fixed-AUD money display). The runtime
language catalog and startup resolution live in `src/StageFright.Core/Modules/Localization/`
(`SupportedLanguagesCatalog`, `LanguageProvider`, `SupportedLanguage`).

---

## 3. How to add a language

### 3.1 Steps

1. Pick the **culture code** — a standard .NET culture name: language, or language-region.
   Examples: `fr` (French), `fr-CA` (Canadian French), `mi-NZ` (New Zealand Māori),
   `de-DE` (German). Region-specific is preferred when the number/date formatting differs.
2. For **every** neutral `.resx` in the table above, make a copy in the **same folder** named
   `<Marker>.<culture>.resx`. For French that is `SharedResource.fr-FR.resx`,
   `MembersResource.fr-FR.resx`, … `ReportsResource.fr-FR.resx` — fifteen files.
3. In each copy, translate the **`<value>`** of every `<data name="…">` entry. Do **not** change
   the `name`, and keep the `<comment>` (it documents the placeholders — see §4.2).
4. Rebuild the solution (`dotnet build`). The build compiles each `.resx` into a satellite
   assembly next to the main one.
5. Launch the app. The new language now appears in **Settings → General → Display language** and
   on the **first-run `/language-select` screen**, listed by its own endonym (its
   `CultureInfo.NativeName`, e.g. *Français (France)*). Selecting it presents the whole app —
   text, dates, numbers, and the separators/placement of money amounts — in that language and
   region **immediately, in the running session, with no restart**.

That is the whole process. There is no supported-languages list, no registration call, and no
screen or business-logic code to touch (**SC-003**). A maintainer's only involvement is code
review of the `.resx` files in the pull request.

### 3.2 A shipped language set must be complete

Every `<culture>.resx` set the app ships **must** carry a real translation for **every** neutral
key. Every new or reworded neutral key is translated into all shipped culture sets **in the same
change** — never neutral-only, never left as the English value (see `CLAUDE.md` → Localization).
The key-by-key fallback to the Australian English baseline, and its `Warning`
(`Missing localization key …`) in the log, exist to catch a *regression* — a key that slipped
past review — not as licence to ship a language with gaps (**FR-008 / FR-009 / SC-004**). A set
still counts as "the app ships this language" for operating-system-language matching on first run
even if a regression has briefly opened a gap, but that gap is a bug to close, not a normal state.

### 3.3 What a *complete* language means — checklist

* [ ] All twelve `<Marker>.<culture>.resx` files exist, in the correct folders.
* [ ] Every `<data name>` from the neutral file is present and translated.
* [ ] No key was renamed or removed; no key exists that the neutral file doesn't have.
* [ ] Every `{Named}` placeholder from the neutral value appears in the translation (order may
      differ — that is the point).
* [ ] Every plural pair (`…_One` / `…_Other`) is translated as a pair, with the count wording
      correct for the language.
* [ ] Enum values (`Enum_*` keys in `EnumsResource`) are all translated.
* [ ] The app runs in the language with **no** `Missing localization key` warnings in the log.

---

## 4. The rules a resource key obeys

Full contract: `specs/027-localization-support/contracts/resource-key-catalog.md`. The parts a
translator needs:

### 4.1 Key shape — `Area_Context_Meaning`

`PascalCase` segments joined by `_`, e.g. `Members_List_Title`, `Shared_Action_Save`,
`Validation_Member_FirstNameRequired`, `Reports_MemberList_ColumnJoinDate`. The key is
**wording-independent** — it never changes when the copy changes, so you translate against the
key, not against a matching English phrase. Role suffixes you will see:
`…Label`, `…Title`, `…Heading`, `…Placeholder`, `…HelpText`, `…Button`, `…Error`, `…Success`,
`…Column<Name>`, `…Required`, and the accessibility suffixes `…AriaLabel`, `…Alt`, `…Tooltip`
(screen-reader / tooltip text — translate these exactly like visible labels).

### 4.2 Placeholders — named, never bare numbers

Runtime values use **named** tokens: `{OrganisationName}`, `{Count}`, `{MemberName}`. Each token
is described in the entry's `<comment>`. You may **reorder** tokens to suit the language; you may
**not** drop one or invent a new one. Example — neutral:
`"{MemberName} joined on {JoinDate}."` → a valid French translation may read
`"{JoinDate} : arrivée de {MemberName}."`

### 4.3 Plurals — two keys, `_One` and `_Other`

Count-dependent wording is a pair of keys, e.g.
`Settings_General_AuditRetentionYears_One` = `"{Count} year"`,
`Settings_General_AuditRetentionYears_Other` = `"{Count} years"`.
Translate **both** halves. If the target language has more plural categories than English
handles here, put the most common form in `_Other`; the pairing guard only requires both halves
to exist and to use the same tokens.

### 4.4 Enumeration values — `Enum_<Type>_<Member>`

Every user-facing enum member is one key in `EnumsResource`, e.g. `Enum_MemberStatus_Active`,
`Enum_FeeType_Annual`, `Enum_TaxCode_Standard`, `Enum_Theme_Dark`. Translate the **`<value>`**
(the label a user sees). The `<Member>` part of the **key** and the value stored in the database,
used in GL, backups, sorting, and report-filter option *values* are the culture-invariant enum
identity and are never touched.

---

## 5. What is **not** translated

| Not translated | Why |
|---|---|
| User-entered data — member names, the organisation name, account names, event titles, notes. | It is the user's content, not app chrome (**FR-019**). |
| Log / diagnostic text (Serilog output). | Developer-facing; stays English (**FR-007**). |
| The currency symbol / code. | Money is always Australian dollars: `"$"` / `"AUD"` is **fixed** in every language. Only the decimal separator, digit grouping and symbol placement follow the region — handled by `MoneyFormatter`, not a resource string (**FR-015 / FR-016**). Never introduce a `.resx` entry for a currency symbol. |
| Enum storage tokens, report-filter option **values**, routes (`/members`), CSS classes, format tokens (`"N2"`, `"dd/MM/yyyy"`), `data-*` attributes, resource keys themselves. | Culture-invariant identities, not display text. |
| Decorative / empty accessibility attributes — `alt=""`, content inside `aria-hidden`. | They carry no translatable text (**FR-001**). |

---

## 6. The `qps-ploc` pseudo-locale (test only)

Beside each neutral file there is a `<Marker>.qps-ploc.resx`. This is a **pseudo-localised**
set — the English value bracketed and accented, e.g. `Save` → `⟦Šà133⟧` — generated by
`scripts/generate-pseudo-locale.py`, with about three keys deliberately omitted to exercise
per-key fallback. It exists to let the automated tests prove that switching languages and
falling back both work.

`qps-ploc` is **not a shipped language**: it is test-fixture content, and the runtime catalog
excludes any culture whose name starts with `qps-`, so it never appears in the Settings or
first-run pickers and never matches the operating-system language. Do not translate it by hand; if the
neutral files change, re-run the script.

---

## 7. Validation attribute messages

A form model's DataAnnotations messages are ordinary resource keys like every other string. An
attribute argument must be a compile-time constant, so the attribute names a property instead:
`[Required(ErrorMessageResourceType = typeof(FormValidationMessages), ErrorMessageResourceName = nameof(FormValidationMessages.Setup_Validation_OrgNameRequired))]`.
`FormValidationMessages` (`StageFright.UI/Shared/`) has one static property per message, named
after its key, which reads the area's `.resx` in the current UI culture when the form validates.
To add a message, add the key to the area's neutral file and every shipped culture, then add the
matching property. Translate these keys like any others; there is no exception for them.

These lookups go through `ResourceManager`, not `IStringLocalizer`, so a missing neutral key is not
logged at run time. `FormValidationMessagesTests` covers that instead: it fails if any property's
key is missing.

---

## 8. How it is enforced (for maintainers)

`tests/StageFright.Localization.Tests` fails the build if:

* a key is referenced in code with no neutral (`en-AU`) entry — **baseline completeness**;
* a `<culture>.resx` defines a key the neutral file doesn't — **no orphan keys**;
* a translation's `{Named}` token set differs from the neutral entry's — **placeholder parity**;
* a plural key is missing its `_One` / `_Other` partner — **plural pairing**;
* a user-facing enum member has no `Enum_<Type>_<Member>` key, or a screen renders an enum with
  `.ToString()` — **enum coverage / no raw enum display**;
* a user-facing literal remains anywhere on the app surface (all of `StageFright.UI` plus every
  user-facing exception message in `StageFright.Core`) — **residual-literal scan**, repo-wide
  since T060, including DataAnnotations `ErrorMessage` / `ValidationResult` literals (§7);
* a catch-all UI error handler shows the exception's own text instead of `ErrorDetail.For`, or
  shows an error without logging what it caught — **no raw exception text** (`UiErrorTextGuardTests`);
* a money amount is formatted with `"C"` / `{0:C}` / `FormatString="{0:C}"` — **no culture
  currency symbol**; use `MoneyFormatter`;
* a deliberately-omitted `qps-ploc` key does not fall back to `en-AU` with a logged `Warning` —
  **missing-key logging**;
* a shipped `<culture>.resx` (every satellite but `qps-ploc`) is missing — or leaves blank — a key
  its neutral file defines — **translation completeness**
  (`Us2LocalizationGuardTests.Should_TranslateEveryNeutralKey_When_ShippedCultureResxScanned`,
  FR-025 / SC-010).

Translation completeness is now build-enforced (bullet above). Reviewers still check the softer
half the test cannot: that a translated `<value>` is a real translation, not the English string
copied across.

---

## 9. Startup language resolution and in-session switching

At startup `LanguageProvider` resolves the display culture in this order (**FR-006** of spec 029,
extending spec 027's **FR-023 / SC-010**):

1. an **explicit** choice saved in `Settings.LanguageCode` that names a shipped language, once the
   database exists — always wins;
2. otherwise the **recorded no-database language preference** — `ILanguagePreferenceStore`, backed
   by the MAUI `Preferences` store (spec 029) — when it names a shipped language. This is what a
   launch that happens *before* setup completes resolves from, so onboarding comes up in the
   chosen language with no re-prompt;
3. otherwise the **operating-system display language**, if the app ships a matching set — matched
   by exact culture first (`fr-CA`), then by parent language (`fr`), `qps-*` excluded;
4. otherwise **Australian English**.

Every step is wrapped so an unreadable setting, an unknown stored code, or an unresolvable OS
culture drops to the next step rather than throwing.

`Settings.LanguageCode` is a nullable column (added by the `AddLanguageCodeToSettings`
migration). It stays `null` until the user picks a language explicitly, so an untouched install
keeps following the system language across OS changes, and an upgraded install behaves exactly as
before. A `LanguageCode` — or a recorded preference — naming a language no longer shipped is
treated as "no explicit choice" and re-resolved.

**A language change applies live, in the running session — there is no "restart required" notice
anywhere, and no next-launch delay** (spec 029, superseding spec 027's FR-021). Both entry points
call `CultureProvider.Switch(CultureInfo)` (`src/StageFright.UI/Layout/CultureProvider.razor.cs`),
which reassigns the two **process-wide culture globals** — `CultureInfo.DefaultThreadCurrentCulture`
and `DefaultThreadCurrentUICulture`, and *only* those. It deliberately does **not** touch the
`AsyncLocal`-backed `CultureInfo.CurrentCulture` / `CurrentUICulture`: a per-execution-context value
pinned there (as `MauiProgram` startup once did) shadows the globals on the Blazor renderer's own
execution context, so every `@L["Key"]` / `MoneyFormatter.Format(...)` on later renders keeps
reading the pre-switch culture until a full process restart — the spec 029 T036 defect.
`MauiProgram.RunStartupSequence` is held to the same "globals only" rule, so nothing overrides
them and every render reads `CurrentUICulture` straight through. `Switch` then updates its cascaded
`CurrentCulture` and re-renders the whole app tree it wraps:

* the first-run **`/language-select`** screen, shown before the setup wizard on a clean install
  with no recorded preference — on confirm it calls `ILanguagePreferenceStore.Set` then
  `CultureProvider.Switch`, then continues to `/setup` (or, for a Debug sample-data run, straight
  to `/dashboard`);
* **Settings → General → Display language** — on a successful save with a changed selection it
  writes both `Settings.LanguageCode` and `ILanguagePreferenceStore.Set`, then calls
  `CultureProvider.Switch`.

The setup wizard no longer has a language step; setup completion records the resolved language
into `Settings.LanguageCode`, keeping it in step with the no-database preference.
