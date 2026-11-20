# Configurable Request Workflow — Code Review & Implementation Proposal

**Status:** **Phases 0–4 implemented.** Migrations applied to UAT (`db_ac60b4_uat`).
Phase 5 (BOQ) remains a separate piece of work.
Integration guide for the clients: [CONFIGURABLE_WORKFLOW_INTEGRATION.md](CONFIGURABLE_WORKFLOW_INTEGRATION.md).
**Workflows are configured from the Angular project only** — mobile reads stage state and sends
stage actions, it never defines a workflow.

The client asked to *"review the existing code and business logic before proposing a final
implementation"* — this document is that review and the design it produced.
**Scope requested:** purchase requests, movement settlements, financial claims.
**Reviewed against:** `Ikram-CommentV1`.

---

## 0. Decisions taken

| # | Decision | Effect |
|---|---|---|
| 1 | **BOQ is stubbed, not built.** Ship the workflow and item review with the *previously purchased* figure live; `boqQuantity` / `boqRemainingQuantity` return `null` behind stable field names until a BOQ module exists | BOQ is quoted and scheduled separately (Phase 5). Cost Control gets a working adjustment screen now, and the two fields start returning numbers later with **no API change** |
| 2 | **"Movement settlements" covers both `TransferRequest` and `LaborAttendanceRequest`** | The workflow applies to **all four** request types, not three. `TransferRequest` is the expensive one — it has no department column at all (§4.2) |
| 3 | **Option A for the department model** — `DepartmentId` means "the department that owns the request right now", with a new `OriginDepartmentId` for where it was submitted | Visibility, authorization and notifications keep working unchanged, including the multi-department feed delivered in the previous round |
| 4 | **Phase 0 only in this round**, then review | The `Status.Kind` prerequisite is implemented and verified; the engine is not built yet |

---

## 1. Executive summary

The request is buildable, and the existing data model is closer to it than it first looks: all four
request types already store their status as a `master.Statuses` row, so one engine can drive all of
them. But there are **three things that must be dealt with first**, because a naive
"let admins add stages to the Statuses table" approach would quietly break the live system:

1. **Business behaviour is driven by matching words in the status name.** Goods-receipt triggering,
   "this request is final", missing-information notifications and the auto-delay job all work by
   substring-matching the status name against keyword lists. 25 call sites. Add a stage called
   *"Review Completed"* and the goods-receipt flow fires early; add *"Rejected Items Review"* and
   the request becomes permanently un-actionable. **This must be replaced before any stage
   configuration is exposed.** (§3.1)

2. **A request belongs to exactly one department, and everything derives from it** — visibility,
   authorization, notifications, the form's special fields. "Each stage assignable to a department"
   means the request has to move between departments. There is a clean way to do that without
   rewriting the visibility engine, but it's a deliberate decision. (§3.2)

3. **There is no BOQ in this codebase.** I searched the whole solution: zero references. *"Cost
   Control should adjust quantities based on approved BOQs"* needs a BOQ module that does not exist
   — project BOQs, line items, approved quantities, variations. That is a separate feature of
   comparable size to this one. *"Previous purchases"* **can** be computed from existing data today.
   (§3.3, §6)

Everything else — up to 20 sequential stages, mandatory approval per stage, an intermediate Cost
Control / Finance stage before Procurement, removing unapproved items while approved ones proceed —
fits the proposed model with no architectural fight.

**Recommended shape:** two small configuration tables (`RequestWorkflows`,
`RequestWorkflowStages`), three new columns on each request type, one generic transition endpoint,
and a per-stage item-review endpoint. Config stays deliberately thin: a stage is
*order + department + status + two flags*. No rules engine, no conditional branching, no
expression language.

---

## 2. What exists today

### 2.1 Status model

`master.Statuses` is a flat lookup shared by **all** request types:

```csharp
// Contracting.Domain/Entities/master/Status.cs
class Status { string? nameEn, nameAr, Code; int orderNumber; bool showInDropdown; string? iconName; }
```

Admins can already CRUD these (`StatusController`: POST/PUT/DELETE/GET/dropdown). Six codes are
resolved by name in code (`MasterStatusCodes`): `NEW`, `IN_PROGRESS`, `COMPLETED`, `REJECTED`,
`missing_information`, `ON_HOLD`. `StatusResolver.LoadRequestStatusIdsAsync` **throws** if any of
the first five is missing.

There is **no concept of a sequence of stages, and no link between a status and a department.**
`orderNumber` is display ordering only — except in two places where it is (incorrectly) treated as
workflow position: `EngineerRequestService.cs:88` and `:388` pick the first status with
`orderNumber == 1` as the initial status of a new request.

### 2.2 How each request type transitions

| Type | Status field | Transition logic | Validated? |
|---|---|---|---|
| `EngineerRequest` (purchase requests) | `StatusId` | `TakeActionOnRequestAsync` — client sends a raw `statusId`, it is assigned directly | **No.** Any status → any status |
| `FinancialClearance` (financial claims) | `StatusId` | `TakeActionInternalAsync` — hard-coded `switch` on `actionType` (`assign/submit/review/approve/close/reject/missing_info/hold/resume`) | Yes, hard-coded |
| `TransferRequest` (movement settlements) | `StatusId` | hard-coded `switch` (`submit/confirmreceipt/confirmpartialreceipt/acknowledge/cancel/hold/resume`) | Yes, hard-coded |
| `LaborAttendanceRequest` | `StatusId` | hard-coded `switch` (`assign/validate/reject/missing_info/hold/resume`) | Yes, hard-coded |

So three of the four types already have an action-based API — the right shape to generalise. The
fourth (`EngineerRequest`, the main one in scope) has the weakest contract: it accepts arbitrary
status jumps, which is precisely what "must pass through stages sequentially" forbids.

### 2.3 Authorization, today

`TakeActionOnRequestAsync` (`EngineerRequestService.cs:1286-1364`) resolves everything from
`request.DepartmentId`:

- department has a team lead → only the team lead or the assignee may act
- no team lead, request assigned → only the assignee
- no team lead, unassigned → any engineer in that department (and they auto-claim it)

`FinancialClearanceService` repeats the same rules. This is good news: a stage-based model that
keeps "the department that currently owns the request" in `DepartmentId` inherits all of it
unchanged.

### 2.4 Line items

Purchase request items live in two tables, depending on how the department's form is configured:

```csharp
EngineerRequestSpecialFieldItem      { ConstructionItemId, Quantity, ReceivedQuantity }   // picker-based
EngineerRequestSpecialFieldListItem  { RowIndex, value, ReceivedQuantity }                // free-text rows
```

Both already carry `ReceivedQuantity` for goods receipt. Neither has any notion of an
*approved* quantity, or of an item being struck off. `TransferRequestItem` has
`Quantity`/`ReceivedQuantity`; `FinancialClearanceItem` has only `Value`.

### 2.5 Audit trail

Each type has an activity table, already sufficient for an approval log:

- `EngineerRequestActivite` — `StatusId`, `ActionType`, `Comments`, `EngineerId`
- `FinancialClearanceActivity` / `TransferRequestActivity` — `FromStatusId`, `ToStatusId`, `ActionType`, `Comments`

`EngineerRequestActivite` records only the resulting status, not the previous one — worth aligning
with the other two while we are here.

---

## 3. The three blockers

### 3.1 Behaviour keyed off status *names* (must fix first)

```csharp
// EngineerRequestService.cs:47-58
static readonly string[] InProgressKeywords  = { "in progress", "progress", "processing", "working" };
static readonly string[] DelayedKeywords     = { "delay", "delayed", "late", "overdue" };
static readonly string[] CompletedKeywords   = { "completed", "complete", "done", "finished", "finish", "closed" };
static readonly string[] NewPendingKeywords  = { "new", "pending", "open", "submitted", "created" };
static readonly string[] RejectedKeywords    = { "rejected", "reject", "denied", "deny" };
static readonly string[] PendingInfoKeywords = { "missing information", "missing info", "missing_information" };

static bool StatusMatchesKeywords(Status s, string[] keywords)
    => keywords.Any(k => s.Code?.Contains(k, OrdinalIgnoreCase) == true
                      || s.nameEn?.Contains(k, OrdinalIgnoreCase) == true
                      || s.nameAr?.Contains(k, OrdinalIgnoreCase) == true);
```

This **substring** match decides real behaviour:

| Call site | Consequence of a false match |
|---|---|
| `:1307` rejected check | Request becomes permanently un-actionable |
| `:1573` completed check | Goods-receipt loop fires early; site engineer asked to confirm goods that were never ordered |
| `:1557` missing-info check | Wrong notification to the request creator |
| `:718` auto-reset after edit | Request silently jumps backwards |
| `:3426-3429` nightly job | Requests auto-moved to In Progress / Delayed from the wrong stage |
| `EngineerRequestAnalysisService.cs:816-843` | KPI and performance numbers wrong |
| `sole_agent` `task-details.helpers.ts:52-58` | Web hides action buttons on live requests |

Any 20-stage configuration will contain names like "Cost Control Review", "Finance Approval",
"Procurement Processing", "Delivery Completed". Several of those match these lists today.

**Fix (prerequisite, no behaviour change):** add a semantic kind to the status and key behaviour off
it instead of the name.

```csharp
class Status
{
    // … existing …
    public string Kind { get; set; } = StatusKinds.Custom;  // Open|InProgress|PendingInfo|OnHold|Approved|Completed|Rejected|Cancelled|Delayed|Custom
}
```

- Migration backfills `Kind` from the existing `Code`/name, so nothing changes on day one.
- Replace all 25 call sites with `status.Kind == StatusKinds.Completed` etc.
- Make `Kind` required when an admin creates a status, so a new stage must declare its meaning.
- The web/mobile helpers switch from code lists to `kind`.

This is mechanical, contained, and it is what makes user-defined stages safe. **I would not ship
stage configuration without it.**

### 3.2 One request, one department

`EngineerRequest.DepartmentId` is the pivot for visibility (`GetEngineerRequestsWithOriginalLogicAsync`),
authorization (§2.3), notification routing, `RequiresGoodsReceipt`, and the special-field form
shape. "Each stage assignable to a department" requires the request to move between departments.

**Option A — `DepartmentId` means "department that owns the request right now" (recommended).**
Advancing a stage sets `DepartmentId` to the next stage's department. A new `OriginDepartmentId`
column preserves where it was submitted.

- Visibility, authorization and notifications work **unchanged** — the request simply appears in the
  next department's queue and disappears from the previous one's. The multi-department feed work
  just completed stays correct.
- Special-field *values* are stored against `DepartmentSpecialFieldId`, which belongs to the origin
  department, so the form keeps rendering correctly after the request moves. Verified.
- Cost: `DepartmentId` changes meaning. Reports that group "requests by department" become
  "requests currently sitting in department X". Historical reporting uses `OriginDepartmentId`.
  Both numbers are reconstructable from the activity log.

**Option B — keep `DepartmentId` as the origin, add `CurrentStageDepartmentId`.**
Reporting semantics stay as they are, but every visibility and authorization query has to consider
both columns — a rewrite of the code just reworked in point 1, and a much wider blast radius.

**Decided (§0.3): Option A.** One migration, no rewrite of the access-control engine.

### 3.3 BOQ does not exist

> *"Cost Control should be able to review and adjust requested quantities based on approved BOQs and previous purchases."*

- **"previous purchases" — buildable now.** For a given project + construction item, sum the
  approved/received quantities on that project's earlier closed requests. All the data is present
  (`EngineerRequestSpecialFieldItem.ReceivedQuantity`, `PurchaseRequestReceipt`,
  `EngineerRequest.ProjectId`). I can surface this on the Cost Control review screen as
  *"already purchased on this project: N"*.
- **"approved BOQs" — does not exist.** No BOQ table, entity, DTO, controller or column anywhere in
  the solution. The nearest thing is `master.ConstructionItems` (a catalogue of items with codes and
  units — no quantities, no project link, no budget). A real BOQ needs: BOQ per project, line items
  with contracted quantity and rate, revisions/variation orders, and an approval state. It also
  needs a source — someone has to get the BOQ data in, by import or by data entry.

**Decided (§0.1):** build the workflow and the item-review step with the *previous purchases*
figure live and the BOQ figures returned as `null` behind stable field names
(`boqQuantity`, `boqRemainingQuantity`). Cost Control gets a working adjustment screen immediately,
and when a BOQ module lands those two fields start returning numbers with no API change. BOQ is
quoted and scheduled as its own item (Phase 5).

---

## 4. Proposed model

Deliberately minimal — a stage is *order + department + status + two flags*.

### 4.1 Configuration (new, `master` schema)

```csharp
/// One workflow definition per branch + request type. Versioned: editing an active workflow
/// creates a new version so that in-flight requests keep running the definition they started on.
class RequestWorkflow : BaseAuditableEntity
{
    public Guid   BranchId { get; set; }
    public string RequestType { get; set; }   // EngineerRequest | TransferRequest | FinancialClearance
    public int    Version { get; set; }
    public bool   IsActive { get; set; }      // exactly one active version per (branch, requestType)
    public string? NameEn { get; set; }
    public string? NameAr { get; set; }
    public ICollection<RequestWorkflowStage> Stages { get; set; }
}

class RequestWorkflowStage : BaseAuditableEntity
{
    public Guid   RequestWorkflowId { get; set; }
    public int    Sequence { get; set; }      // 1..N, contiguous, max 20
    public Guid   DepartmentId { get; set; }  // the department that owns the request at this stage
    public Guid   StatusId { get; set; }      // master.Statuses row shown while the request sits here
    public string? NameEn { get; set; }
    public string? NameAr { get; set; }

    /// This stage may adjust approved quantities and exclude items (Cost Control / Finance).
    public bool CanAdjustItems { get; set; }
    /// Completing this stage completes the request.
    public bool IsFinal { get; set; }
}
```

Mirrors the existing `RequestTypeDefaultDepartments` pattern (per-branch, per-request-type,
unique filtered index on active rows) so it slots into the admin area already built for that.

**Why `StatusId` per stage rather than giving stages their own identity:** web, mobile, analytics,
dashboards, filters and notifications are all built on `master.Statuses`. Pointing each stage at a
status row means every existing status-driven screen keeps working. Admins can reuse `IN_PROGRESS`
across several stages, or create one status per stage for finer-grained dashboards.

**Why versioning:** without it, an admin adding or reordering a stage corrupts every in-flight
request. With it, `IsActive` + `Version` costs one column and a copy routine on edit, and in-flight
requests are immune. New requests pick up the active version.

### 4.2 Request columns (per request type in scope)

```csharp
public Guid? WorkflowId          { get; set; }  // snapshot: the workflow version this request runs
public Guid? CurrentStageId      { get; set; }  // null = no workflow (legacy behaviour)
public Guid? OriginDepartmentId  { get; set; }  // where it was submitted (DepartmentId is now "where it is")
```

`TransferRequest` has **no `DepartmentId` at all** today (its department is derived from
`RequestedBy.Department`). Putting it on the workflow requires adding `DepartmentId` +
`OriginDepartmentId`, backfilling from the requester's department, and updating the transfer
visibility rules. Budget for that separately from the other two types.

### 4.3 Transitions

One generic engine, exposed on the **existing** action endpoint so clients keep one call:

```
POST /api/EngineerRequest/{id}/action
{ "actionType": "approve",  "comments": "…" }   → advance to next stage (department changes)
{ "actionType": "return",   "comments": "…", "toStageId": "…" }  → send back to an earlier stage
{ "actionType": "reject",   "comments": "…" }   → terminal
{ "actionType": "hold" | "resume" | "missing_info" }  → as today
```

Rules:

- **Sequential only.** `approve` moves to `Sequence + 1`. No skipping. `return` may only target an
  earlier stage, and must carry a comment.
- **Mandatory approval at every stage.** `approve` requires an explicit action by someone authorized
  for *that stage's* department, using the existing rules in §2.3 unchanged. Every pass writes an
  activity row.
- **`IsFinal`** stage approval sets the request to the final status, and triggers the existing
  goods-receipt loop when the owning department has `RequiresGoodsReceipt`.
- **Raw `statusId` is rejected** on a workflow-driven request (`Workflow.StatusJumpNotAllowed`), and
  still honoured when `CurrentStageId` is null. This is the **one breaking change for web and
  mobile** — see §7.
- Activity rows gain `FromStageId` / `ToStageId` (plus `FromStatusId` on `EngineerRequestActivite`,
  aligning it with the other two activity tables).

Read model, for rendering a stepper and the right buttons:

```
GET /api/EngineerRequest/{id}/workflow
{
  "workflowId": "…", "version": 2,
  "currentStageId": "…", "currentSequence": 3, "totalStages": 5,
  "canApprove": true, "canReturn": true, "canAdjustItems": false,
  "stages": [
    { "stageId": "…", "sequence": 1, "nameEn": "Site Request",        "departmentId": "…", "departmentNameEn": "Site",         "state": "Approved",
      "approvedByName": "Ahmed Ali", "approvedAt": "2026-10-20T09:00:00Z", "comments": "…" },
    { "stageId": "…", "sequence": 2, "nameEn": "Cost Control Review", "departmentId": "…", "departmentNameEn": "Cost Control", "state": "Approved", "…": "…" },
    { "stageId": "…", "sequence": 3, "nameEn": "Finance Review",      "departmentId": "…", "departmentNameEn": "Finance",      "state": "Current" },
    { "stageId": "…", "sequence": 4, "nameEn": "Procurement",         "departmentId": "…", "departmentNameEn": "Procurement",  "state": "Pending" },
    { "stageId": "…", "sequence": 5, "nameEn": "Delivery",            "departmentId": "…", "departmentNameEn": "Site",         "state": "Pending", "isFinal": true }
  ]
}
```

### 4.4 Cost Control item review

New columns on `EngineerRequestSpecialFieldItem` and `EngineerRequestSpecialFieldListItem`:

```csharp
public int?     ApprovedQuantity { get; set; }  // null = not reviewed; falls back to Quantity
public bool     IsExcluded       { get; set; }  // struck off, but kept on the record
public string?  ExclusionReason  { get; set; }
public Guid?    AdjustedById     { get; set; }
public DateTime? AdjustedAt      { get; set; }
```

**The requested quantity is never overwritten and items are never deleted.** *"Users should be able
to remove unapproved or undocumented items"* is implemented as `IsExcluded = true` with a reason, so
the original request stays auditable and the site engineer can see what was cut and why. Downstream
stages and goods receipt read `ApprovedQuantity ?? Quantity` and skip excluded rows.

```
POST /api/EngineerRequest/{id}/items/review
{
  "items": [
    { "itemId": "…", "approvedQuantity": 150, "comments": "BOQ allows 150 of 200 requested" },
    { "itemId": "…", "isExcluded": true, "exclusionReason": "No approved BOQ line" },
    { "itemId": "…", "approvedQuantity": 80 }
  ]
}
```

Allowed only when the current stage has `CanAdjustItems = true` and the caller is authorized for
that stage's department. Writes one activity row summarising the adjustments.

Supporting read, for the review screen:

```
GET /api/EngineerRequest/{id}/items/review-context
[
  {
    "itemId": "…", "constructionItemId": "…", "itemCode": "CEM-001", "nameEn": "Cement 50kg", "unit": "Bag",
    "requestedQuantity": 200,
    "previouslyPurchasedQuantity": 320,   // computed from this project's earlier closed requests
    "boqQuantity": null,                  // null until a BOQ module exists
    "boqRemainingQuantity": null,         //   "
    "approvedQuantity": null, "isExcluded": false
  }
]
```

### 4.5 Admin configuration API

```
GET    /api/RequestWorkflow/{branchId}                        list workflows for a branch
GET    /api/RequestWorkflow/{branchId}/{requestType}/active   the active version + stages
POST   /api/RequestWorkflow                                   create (branch, requestType, stages[])
PUT    /api/RequestWorkflow/{id}                              edit → creates a new version
DELETE /api/RequestWorkflow/{id}                              deactivate (in-flight requests unaffected)
GET    /api/RequestWorkflow/{id}/in-flight-count              how many requests are running this version
```

Write endpoints restricted to `SuperAdmin,IT`, matching `RequestTypeDefaultDepartmentController`.

Validation on save: `Sequence` contiguous from 1; 2–20 stages; exactly one `IsFinal`, and it must be
the last; each `DepartmentId` and `StatusId` must exist; a department may appear more than once
(a request can come back to Site at the end); `BranchId` + `RequestType` + `IsActive` unique.

### 4.6 Back-compatibility

A request with `CurrentStageId == null` behaves **exactly** as today, including raw `statusId`
updates. A workflow applies only to requests created after it was configured — no retro-migration of
in-flight requests. Branches and request types with no workflow configured are completely unaffected.

---

## 5. What stays out of the configuration, on purpose

The client asked not to over-complicate it. These are deliberately excluded:

- Conditional branching ("if amount > X go to Finance"). Sequential only.
- Per-stage SLAs / escalation / auto-advance timers.
- Assigning a stage to a *named person* — the client asked for departments, and department-level
  routing is what the existing authorization model already supports.
- Per-stage custom form fields. Special fields stay bound to the origin department's form.
- Parallel stages / multiple simultaneous approvers.
- A rules or expression language.

Each of these can be added later on top of the stage table without reshaping it.

---

## 6. Delivery phases

| Phase | Content | Depends on | Status |
|---|---|---|---|
| **0 — prerequisite** | `Status.Kind` + migration backfill; replace all keyword call sites | — | **Done** (§10) |
| **1 — configuration** | `RequestWorkflows` / `RequestWorkflowStages`, admin CRUD, versioning, validation | 0 | **Done** |
| **2 — engine (purchase requests)** | `WorkflowId`/`CurrentStageId`/`OriginDepartmentId` on `EngineerRequest`; approve/return/reject; department routing; per-stage authorization; `GET …/workflow`; activity stage columns | 1 | **Done** |
| **3 — Cost Control review** | Item columns; `items/review` + `review-context`; previous-purchases figure; goods receipt reads `ApprovedQuantity ?? Quantity` | 2 | **Done** |
| **4a — financial claims** | `FinancialClearance` — already action-based with a `DepartmentId` | 2 | **Done** |
| **4b — labor attendance** | `LaborAttendanceRequest` — also already action-based with a `DepartmentId` | 2 | **Done** |
| **4c — transfer requests** | `TransferRequest` — new `DepartmentId` + `OriginDepartmentId`, backfilled from the requester's department | 2 | **Done** |
| **5 — separate feature** | BOQ module: project BOQs, line items, contracted quantities, variations, import. Then `boqQuantity` / `boqRemainingQuantity` start returning values with no API change | 3 | Separate quote |

---

## 7. Impact on web and mobile

A full integration document will follow once this proposal is approved. The headlines:

**Breaking — the one that needs coordinating:**

- For a workflow-driven request, `POST /{id}/action` **no longer accepts a raw `statusId`**. Web and
  mobile must send `actionType: approve | return | reject` instead and let the backend decide the
  status. Today the web sends `statusId` directly (`task-details.service.ts`), so the status dropdown
  on the task-detail page has to become stage actions. Requests with no workflow keep working on
  `statusId`, so the change can be rolled out per branch.

**Additive:**

- `GET /{id}/workflow` → render a stage stepper, and show buttons from `canApprove` / `canReturn` /
  `canAdjustItems` rather than inferring from the status name.
- A Cost Control review screen on `items/review-context` + `items/review`: requested vs. approved
  quantity per item, previously-purchased figure, and an exclude-with-reason control.
- Task rows/details show stage position ("3 of 5 — Finance Review") alongside the status.
- Excluded items must render visibly struck-off with their reason, not hidden — the site engineer
  needs to see what was cut.
- Admin: a workflow configuration screen (drag-to-order stages, department + status per stage, the
  two flags), with a warning when editing a workflow that has in-flight requests.

**Cleanup:** web currently decides "is this request finished?" by matching status codes
(`task-details.helpers.ts:52-58` — `TERMINAL_STATUS_CODES`, `MISSING_INFO_CODES`). After Phase 0
those switch to the `kind` field the API returns.

---

## 8. Risks

| Risk | Mitigation |
|---|---|
| Keyword matching misfires on new stage names | Phase 0 — `Status.Kind`. Hard prerequisite |
| Admin edits a workflow with live requests | Versioning: in-flight requests keep their version; `in-flight-count` warns before saving |
| `DepartmentId` changing meaning breaks reports | `OriginDepartmentId` preserves the old meaning; both reconstructable from the activity log |
| A 20-stage workflow with a mis-set `IsFinal` traps requests | Save-time validation + an admin "force advance / reset to stage" action, fully audited |
| Request stuck because a stage's department has no team lead and nobody to act | Existing "no team lead → any department engineer may act and auto-claims" rule covers it; the config screen should warn when a stage targets a department with no members |
| `TransferRequest` has no department at all | Isolated to Phase 4; needs its own migration, backfill and visibility change |
| Goods receipt counts against the wrong number after adjustment | Phase 3 switches receipt comparison to `ApprovedQuantity ?? Quantity`, with excluded rows skipped |

---

## 9. Still open

1. **Workflow editing while requests are in flight** — version-on-edit (recommended, and what §4.1
   assumes) or block edits until the queue drains? Decide before Phase 1.
2. **BOQ source.** When BOQ is scheduled: is there existing data to import (another system,
   spreadsheets, contract documents), or is it manual entry from scratch? This is the main driver of
   the Phase 5 estimate.

Everything else is settled in §0.

---

## 10. Phase 0 — what shipped

`Status.Kind` is in place and all name-matching behaviour has been replaced. **No behaviour changes
on existing data**, verified against the real status set.

### What changed

| File | Change |
|---|---|
| `Contracting.Shared/Constants/StatusKinds.cs` | **new** — `New`, `InProgress`, `Delayed`, `Completed`, `Rejected`, `PendingInfo`, `OnHold`, `Cancelled`, `Custom`, plus `IsValid` / `IsTerminal` |
| `Contracting.Domain/Entities/master/Status.cs` | `Kind` column |
| `Contracting.Infrustructure/.../StatusConfiguration.cs` | `Kind` as `nvarchar(30)` |
| `Contracting.Infrustructure/Migrations/..._AddStatusKind.cs` | **new** — adds the column and backfills every row, reproducing the old keyword lists and priority order in SQL |
| `Contracting.Infrustructure/Extensions/Helpers/StatusKindResolver.cs` | **new** — the single answer to "does this status mean X?" |
| `EngineerRequestService.cs` | All 6 `StatusMatchesKeywords` call sites, the 2 scheduled-job resolvers, `IsPurchaseClosed` and `GetPurchaseClosedStatusAsync` now key off `Kind`. The keyword arrays and `StatusMatchesKeywords` are gone; `StatusKeywordProjection` became `StatusKindProjection` |
| `EngineerRequestAnalysisService.cs` | `GetStatusSetsAsync` keys off `Kind` — KPI numbers no longer depend on status names |
| `StatusDtos` (Create / Update / GetDropDown) | `Kind` field, documented |
| `StatueService.cs` | Create derives `Kind` when the client omits it; update only overwrites it when the client actually sends one |
| Create/Update status validators | `Kind` must be a valid value **when supplied** |
| `FinancialClearanceService` / `LaborAttendanceService` / `TransferRequestService` / `EngineerRequestService` | `MapStatus` and the four inline status projections now return `kind` to clients |

### Why nothing breaks

- The migration backfills every existing row with exactly the kind the old keyword matching
  resolved it to, computed with the same lists in the same priority order.
- `StatusKindResolver` **falls back to the old keyword matching** for any row whose `Kind` is empty,
  so a row the migration missed, or one created by a client that does not send `Kind`, behaves as it
  always did.
- `Kind` is optional on create and update. Existing admin screens keep working untouched.
- `StatusResolver.LoadRequestStatusIdsAsync` still resolves the six known statuses by `Code` —
  unchanged.

### Verified

A throwaway harness exercised `StatusKindResolver` against the real status set and the trap cases.
All passed:

```
New / In Progress / Completed / Rejected / Missing Information / On Hold / Delayed / Closed / Cancelled
                                        → correct kind in every case
"Cost Control Review", "Finance Review", "Procurement"                  → Custom (no behaviour)
"Review Completed"      with Kind=Custom → Is(Completed) = False   ← the bug this phase fixes
"Rejected Items Review" with Kind=Custom → IsTerminal    = False   ← and this one
"Review Completed"      with Kind=null   → Is(Completed) = True    ← old behaviour preserved
null status                              → Is(Rejected)   = False
```

Full solution builds with 0 errors. The migration has **not** been applied to any database.

### What web and mobile should do now (not urgent, not breaking)

`GET /api/Status/dropdown` and every request payload now return `status.kind`. Clients should move
their own status logic onto it and off hardcoded code lists:

- `sole_agent` `features/tasks/helpers/task-details.helpers.ts:52-58` — replace
  `TERMINAL_STATUS_CODES` with `kind === 'Rejected' || kind === 'Cancelled'`, and
  `MISSING_INFO_CODES` with `kind === 'PendingInfo'`. Note the current list lumps `ON_HOLD` in with
  missing-information; `kind` separates them properly (`OnHold` vs `PendingInfo`).
- Anywhere else matching on `'COMPLETED'` / `'IN_PROGRESS'` / `'ON_HOLD'` — see the files listed by
  searching the web app for those literals.
- The admin status screen should expose **Kind** as a required dropdown when creating a status. It is
  optional in the API for now so the existing screen keeps working; it becomes required in Phase 1,
  when an admin can create statuses to use as workflow stages.
