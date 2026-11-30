# Offertförfrågan (11a) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The customer can measure surfaces and lines in the editor and send a quote request with contact details.
The request freezes the design version and the price as it was. The customer can send updates to the same case.
Sales staff see the cases in admin, look at the frozen design in 3D and move each case through its statuses.

**Architecture:**
- **Scene format 4** adds `measured` to surfaces and lines. The validator checks it against the real size.
- **The editor** gets a `measure` command that scales a part around its centre, and a measure field on the label of
  the selected part.
- **Pricing** exposes the whole estimate as a contract (`PriceSnapshot`), so Leads can store it unchanged.
- **The Leads module** owns cases, requests and events in schema `leads`:
  - customer endpoints under `/api/gardens/{gardenId}/quote-requests`;
  - staff endpoints under `/api/admin/quote-cases`.
- **The web app** gets a "Skicka förfrågan" panel in the editor. Admin gets a "Förfrågningar" list, a case page and
  a read-only scene viewer.

**Tech Stack:** .NET 10, EF Core + PostgreSQL (new schema `leads`), React 19 + R3F + zustand, vitest + Testing
Library, xUnit v3 + Testcontainers.

**Spec:** [docs/superpowers/specs/2026-11-25-quote-request-design.md](../specs/2026-11-25-quote-request-design.md)

## Global Constraints

- **Language:** everything the user sees is Swedish; code, identifiers, comments and commits are English. The UI uses
  Plantskolan tokens and components only (`src/web/src/ui`, DESIGN.md).
- **Modules:** Leads never references another module. It uses `IDesignWorkingCopies`, `IDesignVersions`,
  `IPriceEstimates`, `ISceneCheck`, `ICurrentCustomer` and, for staff names, `IStaffAccounts` (all in `src/Contracts`).
  `tests/Architecture` must stay green.
- **Money and units:** prices in SEK including VAT, stored as decimals, never floats. Lengths in meters, areas in m².
  Times in UTC. Ids are `Ids.New()`.
- **Prices are calculated only on the server.** The request's price is calculated from the frozen version's scene,
  never from what the browser sends.
- **Scene format:**
  - `CurrentFormatVersion = 4`, `OldestReadableFormatVersion = 1`; older versions are read with `measured = null`.
  - `measured`:
    - only on `surface` and `line`;
    - present exactly when `measurementSource` is `customer`;
    - greater than 0 and at most 10 000;
    - the real area (polygon) or length (sum of segments) differs at most 1 % from it.
  - Points, buildings and the plot never carry `customer` in 11a.
- **Contact rules:**

  | Field | Rule | Error field name |
  | --- | --- | --- |
  | `name` | required, 1–100 characters after trimming | `name` |
  | `email` | required, at most 254 characters, one `@` with text before it and a dot after it | `email` |
  | `phone` | optional, 6–20 characters of digits, spaces, `+`, `-` | `phone` |
  | `street` | required, at most 100 characters | `street` |
  | `postalCode` | required, five digits once spaces are removed; stored as `NNN NN` | `postalCode` |
  | `city` | required, at most 60 characters | `city` |
  | `contactBy` | `email` or `phone`; `phone` requires a phone number | `contactBy` |
  | `message` | optional, at most 2 000 characters | `message` |
  | `website` | honeypot, hidden in the form; any non-empty value means a robot | – |

- **Statuses:** `new`, `in-progress`, `site-visit-booked`, `quote-sent`, `won`, `lost`. Swedish: Ny, Under arbete,
  Platsbesök bokat, Offert skickad, Vunnen, Förlorad. Closed for customer updates: `quote-sent`, `won`, `lost`.
- **Limits:** at most 5 requests per customer per rolling 24 hours. The admin list has 50 per page.
- **Copy:**
  - "Skicka förfrågan" / "Skicka uppdatering";
  - "Priset är ungefärligt. Den bindande offerten kommer från säljaren.";
  - "{n} av {m} delar har uppskattade mått. Mät gärna innan du skickar, så blir priset säkrare.";
  - "{n} delar finns inte längre i sortimentet. Byt ut dem innan du skickar." (1: "1 del finns …");
  - "Vi använder dina uppgifter bara för att kontakta dig om din trädgård och din offert.";
  - "Tack! Din förfrågan är skickad. Säljaren hör av sig via e-post." (or "via telefon.");
  - "Förfrågan skickad {datum}";
  - "Offerten är skickad. Kontakta säljaren för ändringar.";
  - "Jag har mätt", "Spara mått", "Ta bort mått", "Eget mått: {värde}";
  - "Tomten lutar, så priset blir inte snävare av ett eget mått. Säljaren mäter vid platsbesöket.";
  - "{Delens namn} blir för stor för tomten."
- **Privacy:** names, e-mail, phone and address never go into logs or exception messages; log the case id only.
- **Commits:** ask Josef before every commit (memory rule). "Commit" steps mean ask, then commit.

## Review Focus

1. **A forged measure.** A saved scene with `customer` and `measured: 38` on a 42 m² lawn is refused with
   `measured-mismatch`, so nobody gets the narrower range without the size to match (Task 1).
2. **Prices change after the request.** After a catalog price change, the case still shows the old lines and total,
   to the krona (Task 6).
3. **Double click on "Skicka förfrågan".** Two requests at the same moment for the same design give one case, not
   two (Task 6).
4. **Someone else's data.** A customer cannot send for, or read, another customer's garden, and a customer cookie
   gets 401/403 on every `/api/admin/quote-cases` endpoint (Tasks 6 and 7).
5. **Measuring near the boundary.** Measuring a lawn so large that it would leave the plot changes nothing and shows
   "Gräsmattan blir för stor för tomten."; undo after a successful measure returns the exact previous document
   (Task 2).

---

### Task 1: Scene format 4 with `measured` (.NET)

**Files:**
- Modify: `src/Contracts/Scenes/SceneDocument.cs`, `src/Contracts/Scenes/SceneJson.cs`,
  `src/Modules/Design/Domain/SceneValidator.cs`
- Modify (version-number fixtures only): the tests found by `grep -rln "CurrentFormatVersion\|FormatVersion = 3\|new SceneDocument(3" tests`
- Test: `tests/Unit/Scenes/SceneJsonTests.cs`, `tests/Unit/Design/SceneValidatorTests.cs`

**Interfaces:**
- Produces: `SurfaceElement(..., SurfaceMaterial Material, double? Measured = null)` and
  `LineElement(..., string? Form = null, double? Height = null, double? Measured = null)`. `Measured` is written only
  when not null.
- Produces validator codes:
  - `measured-not-allowed`: `measured` on the wrong kind or without `customer`, or `customer` on a point, building
    or plot;
  - `measured-missing`: `customer` on a surface or line without `measured`;
  - `bad-measured`: at most 0 or over 10 000;
  - `measured-mismatch`: more than 1 % from the real size.

- [ ] **Step 1: Write the failing tests:**
  - `SceneJsonTests.Reads_version_3_and_upgrades_to_4`
  - `Round_trips_a_measured_lawn` (`measured: 38`)
  - `Refuses_version_5`
  - `SceneValidatorTests`:
    - one test per code;
    - **Review Focus 1:** a 6 × 7 m lawn (42 m²) with `measured: 38` gives `measured-mismatch`;
    - with `measured: 42.3` it is valid (0.7 %);
    - a 10 m line with `measured: 10.05` is valid.
- [ ] **Step 2:** Run `dotnet test --project tests/Unit/GardenBuilder.UnitTests.csproj`. Expected: the new tests
  FAIL.
- [ ] **Step 3:** Implement.
  - The real size uses `new Polygon(points).Area.SquareMeters` and `new Polyline(points).Length.Meters`, the same as
    `PriceCalculator.Quantity`.
  - The mismatch is `|real − measured| > 0.01 × measured`.
  - `SceneJson` needs no field upgrade: a missing `measured` is null.
- [ ] **Step 4:** Run all .NET tests (`dotnet test --solution GardenBuilder.slnx`, with Aspire stopped). Expected:
  PASS after the version fixtures are updated.
- [ ] **Step 5:** Run `npm --prefix src/web run gen:scene`, then `npm --prefix src/web test`. Expected: the types have
  `measured?: number | null` on surface and line, and the web suite passes.
- [ ] **Step 6:** Ask Josef, then commit `feat(scene): format 4 with customer measurements`.

### Task 2: The `measure` command in the editor store

**Files:**
- Create: `src/web/src/editor/measure/measure.ts`
- Modify: `src/web/src/editor/sceneStore.ts` (two commands)
- Test: `src/web/src/editor/measure/measure.test.ts`

**Interfaces:**
- Consumes: `measured` from Task 1.
- Produces in `measure.ts`:
  - `sizeOf(element: SceneElement): number | null`: m² for a surface, meters for a line, null otherwise;
  - `isMeasurable(element: SceneElement): boolean`: a surface or line with status `new` or `existing-remove`;
  - `scaledTo(element: SurfaceElement | LineElement, value: number): Point2[]`:
    - a surface scales by √(value / area) around its centroid (area-weighted);
    - a line scales by value / length around the point halfway along its length;
  - `measureProblem(document: SceneDocument, id: string, value: number): string | null`:
    - "Skriv ett mått större än 0." for ≤ 0 or NaN;
    - "Måttet kan vara högst 10 000." over 10 000;
    - "{name} blir för stor för tomten." when a scaled point is more than `PLOT_TOLERANCE` outside the plot. `name`
      is the label's `selectionName`, moved from `PlantLabel.tsx` to `label/labelFacts.ts` so that both can use it.
- Produces commands:
  - `{ type: 'measure'; id: string; value: number }`: sets the scaled points, `measurementSource: 'customer'` and
    `measured: value`;
  - `{ type: 'unmeasure'; id: string }`: sets `measurementSource: 'estimated'` and removes `measured`, points
    unchanged.
  - Both are no-ops (the same document) on parts that are not measurable.
- Produces: `measureSelected(value: number): string | null` in `measure.ts`. It runs `measureProblem` and either
  executes the command or returns the message.

- [ ] **Step 1: Write the failing tests:**
  - a 6 × 7 lawn measured to 38 has area 38 ± 0.01 and the same centroid;
  - a straight 10 m hedge measured to 12 is 12 ± 0.001 long with the same midpoint;
  - `measure` then `undo` returns the exact previous document (**Review Focus 5**);
  - `unmeasure` keeps the points;
  - an `existing-keep` surface is not measurable;
  - **Review Focus 5:** a lawn filling most of the plot measured to twice its area gives "Gräsmattan blir för stor
    för tomten." and leaves the document unchanged.
- [ ] **Step 2:** Run `npm --prefix src/web test -- measure`. Expected: FAIL.
- [ ] **Step 3:** Implement. The server's 1 % rule is met by construction; round the stored `measured` to two
  decimals.
- [ ] **Step 4:** Run `npm --prefix src/web test`. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(editor): measure command`.

### Task 3: The measure field on the label

**Files:**
- Create: `src/web/src/editor/label/MeasureField.tsx`
- Modify: `src/web/src/editor/label/PlantLabel.tsx`, `src/web/src/editor/label/label.css`
- Test: `src/web/src/editor/label/measure.test.tsx`

**Interfaces:**
- Consumes: `sizeOf`, `isMeasurable` and `measureSelected` from Task 2; the plot's `sloped`.
- Produces: `<MeasureField element={...} />`, shown in the label for measurable parts, also when the part is
  `existing-remove`. It contains:
  - "Yta ca 42 m²" or "Längd ca 18 m", with numbers formatted `sv-SE`, one decimal;
  - when `measured` is set, "Eget mått: 38 m²" and a quiet button "Ta bort mått";
  - the field "Jag har mätt", with the unit after it, and the button "Spara mått" (Enter also saves);
  - the problem text from `measureSelected` under the field, with the typed number kept;
  - on a sloped plot, the slope note under the field.

- [ ] **Step 1: Write the failing tests:**
  - selecting a new 42 m² lawn shows "Yta ca 42 m²";
  - typing 38 and pressing Enter shows "Eget mått: 38 m²";
  - "Ta bort mått" removes it;
  - an `existing-keep` part shows no field;
  - a sloped plot shows the slope note;
  - a too-large value shows the plot message and keeps "200" in the field.
- [ ] **Step 2:** Run `npm --prefix src/web test -- label`. Expected: FAIL.
- [ ] **Step 3:** Implement with `Field`, `Button` and the tokens.
- [ ] **Step 4:** Run `npm --prefix src/web test` and `npm --prefix src/web run lint`. Expected: PASS and no warnings.
- [ ] **Step 5:** Ask Josef, then commit `feat(editor): measure field on the label`.

### Task 4: The price snapshot contract

**Files:**
- Create: `src/Contracts/Pricing/PriceSnapshot.cs`
- Modify: `src/Contracts/Pricing/IPriceEstimates.cs`, `src/Modules/Pricing/Features/EstimatePrice/PriceEstimates.cs`
- Test: `tests/Integration/PriceEstimatesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record PriceSnapshotRange(decimal Low, decimal High);
  public sealed record PriceSnapshotLine(string Kind, string Label, decimal Quantity, string Unit, PriceSnapshotRange Amount);
  public sealed record PriceSnapshotSubtotals(PriceSnapshotRange Material, PriceSnapshotRange Labor, PriceSnapshotRange Removal, PriceSnapshotRange Fixed);
  public sealed record PriceSnapshot(IReadOnlyList<PriceSnapshotLine> Lines, PriceSnapshotSubtotals Subtotals,
      PriceSnapshotRange Total, PriceSnapshotRange Vat, string Confidence, int MissingArticles);
  ```
  The strings are the same values the `/api/pricing/estimate` endpoint writes ("material", "square-meter", "low" …).
- Produces: `Task<PriceSnapshot> SnapshotAsync(SceneDocument scene, CancellationToken cancellationToken)` on
  `IPriceEstimates`. It uses the same calculator, catalog facts and settings as `EstimateAsync`.

- [ ] **Step 1: Write the failing test** `Snapshot_matches_the_estimate_endpoint`: for one scene, the snapshot's
  lines, total, VAT and confidence equal the `/estimate` response.
- [ ] **Step 2:** Run the test. Expected: FAIL (does not compile).
- [ ] **Step 3:** Implement. Map from `PriceEstimate` with one shared mapping, so the endpoint and the snapshot
  cannot drift apart.
- [ ] **Step 4:** Run all .NET tests. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(pricing): price snapshot contract`.

### Task 5: Leads domain and data

**Files:**
- Create in `src/Modules/Leads/Domain/`: `QuoteCase.cs`, `QuoteRequest.cs`, `QuoteCaseEvent.cs`,
  `ContactDetails.cs`, `CaseStatus.cs`
- Create: `src/Modules/Leads/Infrastructure/Configurations.cs`, and a migration named `QuoteCases`
- Test: `tests/Unit/Leads/ContactDetailsTests.cs`, `tests/Unit/Leads/QuoteCaseTests.cs`

**Interfaces:**
- Produces: `ContactDetails` record (`Name`, `Email`, `Phone?`, `Street`, `PostalCode`, `City`, `ContactBy`,
  `Message?`) with `static ContactResult Create(ContactInput input)`. `ContactResult` holds either the trimmed value
  or the list of error field names from the Global Constraints table.
- Produces: `CaseStatus` enum, and `CaseStatuses.ToCode` / `TryParse` for the kebab-case codes.
- Produces: `QuoteCase`:
  - fields: `Id`, `CustomerId`, `GardenId`, `DesignId`, `Status`, `CreatedAt`, `UpdatedAt`, `Contact` (owned, jsonb),
    `SeenAt?`;
  - `IsClosed` (`quote-sent`, `won` or `lost`);
  - `static QuoteCase Open(...)` creates status `new`, request 1 and a `submitted` event;
  - `QuoteRequest AddUpdate(...)` creates the next number and an `updated` event, sets `SeenAt = null`, and keeps the
    status;
  - `ChangeStatus(CaseStatus to, Guid staffId, DateTimeOffset at)` throws `SameStatusException` when unchanged and
    logs `status-changed` with from and to.
- Produces: `QuoteRequest` (`Id`, `CaseId`, `Number`, `DesignVersionId`, `DesignVersionNumber`, `DesignRevision`,
  `Price` as jsonb `PriceSnapshot`, `Contact` as jsonb, `SubmittedAt`).
- Produces: `QuoteCaseEvent` (`Id`, `CaseId`, `At`, `Type` ∈ `submitted|updated|status-changed|opened`, `StaffId?`,
  `RequestNumber?`, `From?`, `To?`).
- Tables `leads.quote_cases` (unique index on `design_id`), `leads.quote_requests` (unique on `case_id, number`) and
  `leads.quote_case_events`.

- [ ] **Step 1: Write the failing tests:**
  - `ContactDetailsTests`: one test per row of the contact table, including "Telefon" chosen without a phone, and
    postal code "41 1 03" stored as "411 03";
  - `QuoteCaseTests`:
    - `AddUpdate` on a case in `site-visit-booked` keeps the status and clears `SeenAt`;
    - `ChangeStatus` to the same status throws;
    - any status may move to any other.
- [ ] **Step 2:** Run the unit tests. Expected: FAIL.
- [ ] **Step 3:** Implement, then add the migration with the command in CLAUDE.md (`--context LeadsDbContext`).
- [ ] **Step 4:** Run all .NET tests. Expected: PASS, including the Migrator's apply-all test.
- [ ] **Step 5:** Ask Josef, then commit `feat(leads): quote cases, requests and events`.

### Task 6: The customer's endpoints

**Files:**
- Create: `src/Modules/Leads/Features/SubmitRequest/SubmitRequest.cs` (endpoint and handler),
  `src/Modules/Leads/Features/SubmitRequest/MyRequest.cs` (GET)
- Modify: `src/Modules/Leads/LeadsModule.cs` (map under `/api/gardens/{gardenId}/quote-requests`)
- Test: `tests/Integration/QuoteRequestEndpointTests.cs`

**Interfaces:**
- Consumes: Tasks 4 and 5; `IDesignWorkingCopies`, `IDesignVersions`, `ISceneCheck`, `ICurrentCustomer`.
- Produces: `POST /api/gardens/{gardenId}/quote-requests`:
  - body `{ designId, name, email, phone, street, postalCode, city, contactBy, message, website }`;
  - 201 `{ caseId, number, submittedAt }`.
  - Errors:
    - 404 for a missing or someone else's garden or design;
    - 400 `{ code: "invalid-contact", fields: [...] }`;
    - 400 `invalid-scene`;
    - 409 `{ code: "missing-articles", count }`;
    - 409 `no-changes`;
    - 409 `case-closed`;
    - 429 `too-many-requests`.
- Produces: `GET /api/gardens/{gardenId}/quote-requests`:
  - 200 `{ caseId, number, submittedAt, status: "sent" | "closed", changedSince, contact }`;
  - 204 when the design has no case;
  - 404 for someone else's garden.
- The order of the submit steps:
  1. owner;
  2. honeypot (a 201 with a fresh id and number 1, nothing saved);
  3. contact;
  4. rate limit;
  5. case closed;
  6. no changes (the working copy revision equals the latest request's `DesignRevision`);
  7. scene check;
  8. freeze the version;
  9. snapshot the frozen scene (`missing-articles` deletes nothing: the version stays as a harmless extra version);
  10. save the case, request and event in one transaction.
- Concurrency: on a unique violation on `design_id`, clear the change tracker and retry once as an update.

- [ ] **Step 1: Write the failing tests:**
  - `Submitting_opens_a_case_with_version_and_price`;
  - `An_update_joins_the_same_case_and_keeps_its_status`;
  - `No_changes_gives_409`;
  - `A_closed_case_refuses_updates`;
  - `Each_bad_contact_field_is_named`;
  - `The_honeypot_saves_nothing_but_looks_fine`;
  - `The_sixth_request_in_a_day_gives_429`;
  - `Missing_articles_give_409_with_the_count`;
  - **Review Focus 2:** `A_catalog_price_change_does_not_change_the_case`;
  - **Review Focus 3:** `Two_requests_at_once_make_one_case`;
  - **Review Focus 4:** `Another_customers_garden_gives_404`;
  - `My_request_says_changed_after_a_save`.
- [ ] **Step 2:** Run `dotnet test --project tests/Integration/GardenBuilder.IntegrationTests.csproj -- --filter-class "*QuoteRequestEndpointTests"`.
  Expected: FAIL.
- [ ] **Step 3:** Implement. The owner check follows `DreamImageEndpoints` (the design's `CustomerId` and `GardenId`
  against `ICurrentCustomer.FindAsync`).
- [ ] **Step 4:** Run all .NET tests, including `tests/Architecture`. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(leads): customer quote request endpoints`.

### Task 7: The staff endpoints

**Files:**
- Create in `src/Modules/Leads/Features/Cases/`: `ListCases.cs`, `GetCase.cs`, `CaseScene.cs`, `ChangeStatus.cs`
- Modify: `src/Modules/Leads/LeadsModule.cs` (group `/api/admin/quote-cases`, `RequireAuthorization(StaffPolicies.Staff)`)
- Modify if missing: `src/Contracts/Identity/IStaffAccounts.cs` with
  `Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)`
- Test: `tests/Integration/QuoteCaseAdminTests.cs`

**Interfaces:**
- Produces: `GET /api/admin/quote-cases?status=open|all|{code}&page=1`:
  - `{ items: [{ id, status, name, city, street, low, high, confidence, updatedAt, unread, kind: "new" | "updated", requests }], total, unread }`;
  - `open` is the default and means everything except `won` and `lost`;
  - newest `updatedAt` first, 50 per page.
- Produces: `GET /api/admin/quote-cases/{id}`:
  - `{ id, status, contact, createdAt, requests: [{ number, submittedAt, versionNumber, price }], events: [{ at, type, staffName, from, to, requestNumber }] }`;
  - sets `SeenAt` and adds an `opened` event unless this staff member already has one for the latest request number.
- Produces: `GET /api/admin/quote-cases/{id}/requests/{number}/scene`, which returns the frozen `SceneDocument` as
  JSON (`SceneJson`).
- Produces: `POST /api/admin/quote-cases/{id}/status` `{ status }`:
  - 204 on success;
  - 409 `same-status`;
  - 400 `unknown-status`;
  - 404 for an unknown case.

- [ ] **Step 1: Write the failing tests:**
  - `The_list_shows_new_cases_first_with_the_unread_count`;
  - `Open_hides_won_and_lost`;
  - `Opening_marks_read_once_per_person_and_request`;
  - `An_update_makes_it_unread_again`;
  - `A_status_change_is_logged_with_the_staff_name`;
  - `The_scene_is_the_frozen_version_not_the_working_copy`;
  - **Review Focus 4:** `A_customer_cookie_cannot_reach_admin`, which tries all four endpoints.
- [ ] **Step 2:** Run the filter for `QuoteCaseAdminTests`. Expected: FAIL.
- [ ] **Step 3:** Implement. Log only the case id.
- [ ] **Step 4:** Run all .NET tests. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(leads): staff case endpoints`.

### Task 8: The "Skicka förfrågan" panel in the editor

**Files:**
- Create: `src/web/src/api/quotes.ts`, `src/web/src/editor/quote/quoteStore.ts`, `src/web/src/editor/quote/QuotePanel.tsx`,
  `src/web/src/editor/quote/quote.css`
- Modify: `src/web/src/editor/shell/EditorHeader.tsx` (the button), the side panel's group list if the panel lives
  there
- Test: `src/web/src/editor/quote/quoteStore.test.ts`, `src/web/src/editor/quote/quotePanel.test.tsx`

**Interfaces:**
- Consumes: the endpoints from Task 6; the price store's `missingArticles`; `isMeasurable` and `sizeOf` from Task 2.
- Produces in `api/quotes.ts`:
  - `submitQuote(gardenId, input): Promise<{ caseId: string; number: number; submittedAt: string }>`;
  - `myQuote(gardenId): Promise<MyQuote | null>`;
  - `QuoteError` with `code`, `fields?` and a Swedish message per code.
- Produces in `quoteStore.ts`: `useQuoteStore` with `mine: MyQuote | null`, `state: 'idle' | 'sending' | 'sent' | 'failed'`,
  `fieldErrors`, `loadQuote(gardenId)` and `sendQuote(input)`.
- The button:
  - says "Skicka förfrågan", or "Skicka uppdatering" when `mine.changedSince`;
  - is disabled until the design is saved;
  - is disabled with the closed text when `mine.status === 'closed'`.
- The panel:
  - shows the price span, the reminder and the missing-articles notice (which disables sending);
  - holds the form, filled from `mine.contact`, and the hidden `website` field (`tabIndex -1`, `autocomplete off`,
    `aria-hidden`);
  - shows the privacy line and, after sending, the thank-you text;
  - once a request exists, the line "Förfrågan skickad {datum}" shows next to the button (date `sv-SE`, day and
    month);
  - each server field error appears under its field in Swedish.

- [ ] **Step 1: Write the failing tests:**
  - the store sends the exact body;
  - a 400 `invalid-contact` sets `fieldErrors` for the named fields;
  - the panel shows "3 av 5 delar har uppskattade mått …" for 3 estimated of 5 measurable parts, and no reminder on a
    sloped plot;
  - `missingArticles: 2` shows the notice and disables "Skicka förfrågan";
  - after sending, the thank-you text names e-post or telefon;
  - an existing request shows "Förfrågan skickad 24 nov";
  - `changedSince` turns the button into "Skicka uppdatering";
  - closed shows the closed text.
- [ ] **Step 2:** Run `npm --prefix src/web test -- quote`. Expected: FAIL.
- [ ] **Step 3:** Implement with Plantskolan components (`Field`, `Button`, `Notice`, `Card`).
- [ ] **Step 4:** Run `npm --prefix src/web test`, `lint` and `build`. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(editor): quote request panel`.

### Task 9: "Förfrågningar" in admin with a read-only scene

**Files:**
- Create: `src/web/src/api/adminQuotes.ts`, `src/web/src/admin/quotes/QuoteList.tsx`,
  `src/web/src/admin/quotes/QuoteCasePage.tsx`, `src/web/src/admin/quotes/quotes.css`,
  `src/web/src/editor/viewer/SceneViewer.tsx`
- Modify:
  - `src/web/src/admin/AdminPage.tsx`: replace the "Ärenden" placeholder card with `QuoteList`;
  - `src/web/src/routes.tsx`: add `/admin/forfragningar/:id` inside `RequireStaff`;
  - `src/web/src/editor/sceneStore.ts`: add `readOnly: boolean`; `execute` does nothing when it is set;
  - `src/web/src/editor/SceneCanvas.tsx` and `label/PlantLabel.tsx`: hide tools, handles, actions and the measure
    input when `readOnly`, but keep "Eget mått".
- Test: `src/web/src/admin/quotes/quotes.test.tsx`, `src/web/src/editor/viewer/viewer.test.tsx`

**Interfaces:**
- Consumes: the endpoints from Task 7.
- Produces: `<SceneViewer document={scene} />`. It puts the document in the scene store with `readOnly: true`, clears
  undo history and selection, and restores `readOnly: false` on unmount. It renders `SceneCanvas` and `PlantLabel`.
- The list:
  - a table with status badge, name, ort, prisspann, säkerhetsnivå and "senast uppdaterad";
  - unread rows have a dot and the badge "Ny" or "Uppdaterad";
  - a status filter with the default "Öppna";
  - the heading "Förfrågningar" with "{n} nya".
- The case page:
  - contact with `mailto:` and `tel:` links, the preferred contact way, the address and the message;
  - a status select that posts the change;
  - a request picker with the newest preselected; each request shows its price difference to the one before;
  - the viewer, the price table and the history.

- [ ] **Step 1: Write the failing tests:**
  - the list renders two cases with the unread badge;
  - changing the filter refetches with `status=all`;
  - the case page posts the new status and shows it in the history;
  - picking request 1 loads its scene;
  - in the viewer, `execute` leaves the document unchanged and no "Ta bort" button exists.
- [ ] **Step 2:** Run `npm --prefix src/web test -- quotes viewer`. Expected: FAIL.
- [ ] **Step 3:** Implement with Plantskolan components; the price table reuses the formatting in
  `editor/priceFormat.ts`.
- [ ] **Step 4:** Run `npm --prefix src/web test`, `lint` and `build`. Expected: PASS.
- [ ] **Step 5:** Ask Josef, then commit `feat(admin): quote cases list and case page`.

### Task 10: The whole flow in the browser and the docs

**Files:**
- Modify: `docs/superpowers/plans/2026-11-13-roadmap.md` (split row 11 into 11a, done, and 11b), `docs/design.md` (a
  line under "Prissättning och offertflöde" on customer measurements and a link to the spec), `DESIGN.md` (the quote
  panel, the measure field and the admin list)

- [ ] **Step 1:** Start Aspire (`preview_start {name:"aspire"}`). Then, as a customer:
  - measure a lawn;
  - see the price narrow;
  - send a request;
  - see "Förfrågan skickad".
- [ ] **Step 2:** As staff in `/admin`:
  - see "1 ny";
  - open the case and check that the 3D view, the price and "Eget mått" are there;
  - change the status to "Under arbete".
- [ ] **Step 3:** As the customer, change the design and send an update. In admin, check "Uppdaterad", both requests
  and the status "Under arbete" unchanged.
- [ ] **Step 4:** Save screenshots at 1440 × 900 to `.impeccable/review/quote/` and show them to Josef. Fix what the
  flow finds, with a test first.
- [ ] **Step 5:** Update the docs, run every suite (dotnet with Aspire stopped, web test, lint and build). Expected:
  PASS.
- [ ] **Step 6:** Ask Josef, then commit `docs: quote request 11a done`.

## Notes for the executor

- Surfaces and lines cannot be reshaped by dragging today (`reshape` handles only the plot and buildings). The
  spec's rule "a shape change resets the measure" therefore has no trigger in 11a. The server's `measured-mismatch`
  keeps it safe if reshaping is added later.
- The editor is one global zustand store. The admin viewer reuses it, which is safe because the admin route never
  mounts the save hook (`useSavedDesign`).
