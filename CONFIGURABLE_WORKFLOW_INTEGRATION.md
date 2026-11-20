# Configurable Request Workflow — Web & Mobile Integration Guide

**Backend status:** implemented, Phases 0–4. Migrations applied to **UAT** (`db_ac60b4_uat`).
**Branch:** `Ikram-CommentV1`
**Audience:** Angular web developers (`sole_agent`) and mobile developers.
**Design background:** [CONFIGURABLE_WORKFLOW_PROPOSAL.md](CONFIGURABLE_WORKFLOW_PROPOSAL.md)

---

## 0. Who owns what

> ### Workflows are configured from the Angular project. Only from Angular.
>
> Creating, editing, versioning and deactivating a workflow — the ordered stages, each stage's
> department, status, "can adjust items" and "is final" flags — is an **Angular admin screen**.
> The endpoints that write a workflow (`POST`/`PUT`/`DELETE /api/RequestWorkflow`) are restricted to
> `SuperAdmin` and `IT`, and the mobile app must never call them.
>
> **Mobile is read-and-act only:** it reads a request's position in its workflow
> (`GET /api/EngineerRequest/{id}/workflow`) and sends stage actions
> (`approve` / `return` / `reject`). It never defines a workflow.

| Capability | Angular | Mobile |
|---|---|---|
| Create / edit / version / deactivate a workflow | **Yes — sole owner** | No |
| View workflow configuration | Yes | No |
| Read a request's stage position and allowed actions | Yes | Yes |
| Approve / return / reject a stage | Yes | Yes |
| Cost Control line-item review | Yes | Optional |

---

## 1. What this feature does

An admin defines, per branch and per request type, an ordered list of stages. Each stage belongs to
a **department**, not a person. A request moves through them in sequence, and every stage requires
an explicit approval before the request can advance. This is what lets an intermediate review —
Cost Control or Finance — sit between the site request and Procurement.

Applies to all four request types: purchase requests (`EngineerRequest` / `InternalRequest`),
movement settlements (`TransferRequest`, `LaborAttendance`) and financial claims
(`FinancialClearance`). Up to **20** stages.

**Nothing changes until a workflow is configured.** A branch with no workflow for a request type
behaves exactly as it does today. This is the rollout switch: configure one branch, verify, then
the next.

### Two worlds, side by side

The dividing line is one column: `CurrentStageId`.

| | `CurrentStageId` is null | `CurrentStageId` is set |
|---|---|---|
| Which requests | Everything that existed before a workflow was configured, **and** anything created in a branch/type that still has none | Only requests created **after** a workflow was configured for their branch and type |
| Status changes | Client sends `statusId`, exactly as today | Only `approve` / `return` / `reject`; `statusId` is rejected |
| Automatic status moves (nightly New→InProgress, InProgress→Delayed) | Still apply | **Skipped** — the stage owns the status |
| Missing-information auto-reset to New | Still applies | **Skipped** — the workflow's `return` is the way back |
| Assign-engineer auto-advance to InProgress | Still applies | **Skipped** — assigning within a stage must not move the status |
| Goods receipt | Sets In Progress / closed status as today | Leaves the stage's status alone; only the receipt flag moves |
| `GET …/workflow` | `hasWorkflow: false` | `hasWorkflow: true` |

**An open request never switches worlds.** Configuring a workflow today does not retro-fit the 285
requests already in flight — they finish on the old behaviour. Only new ones pick it up. That is
deliberate: moving a half-approved request onto a stage ladder it never started on would invent
approvals nobody gave.

### How a request moves

`DepartmentId` now means **"the department that owns this request right now"**. Approving a stage
reassigns it to the next stage's department, which is what makes the request appear in that
department's queue and disappear from the previous one's. A new `OriginDepartmentId` keeps the
department it was originally submitted to, for historical reporting.

---

## 1.5 Fixes from the first test round (2026-11-20)

Two bugs the tester found on `site3`. **Neither needs a frontend change** — the web client's
existing models already carry the right fields.

### Fix A — `items/review-context` returned no values for free-text material lists

A list-group field stores **one database row per cell**. A 4-column materials list with 2
materials is 8 rows, grouped by `(listGroupKey, rowIndex)`. The endpoint was returning one item
per *cell*, with the **column name** in `nameEn` ("Item code", "Description"…), `itemCode` always
null, `requestedQuantity` parsed from whatever that cell held, and the cell's actual value never
returned at all.

Now the cells of a row are folded into **one review line per material**:

| Field | Filled from |
|---|---|
| `itemCode` | the code column |
| `nameEn` / `nameAr` | the description column |
| `unit` | the unit-of-measure column |
| `requestedQuantity` | the quantity column |
| `itemId` | the quantity cell — what `items/review` writes against |
| `listGroupKey`, `rowIndex` | which row of which group |
| **`cells[]`** *(new)* | **every cell verbatim** — see below |

Columns are matched by field type first (numeric ⇒ quantity) then by name, in **English and
Arabic** (`code`/`كود`, `unit`/`وحدة`, `description`/`وصف`/`بيان`/`الصنف`, `quantity`/`كمية`).

**`cells[]` is the complete answer.** A department configures its own columns, so the mapping
above is a best-effort read of the usual layout. Each entry gives `cellId`, `fieldName`,
`fieldType`, `order`, `value`, `isQuantity`. A client that wants to show exactly the columns the
department configured should render from `cells[]` and treat `itemCode`/`nameEn`/`unit` as
convenience.

Applying a review now marks **every cell of the row**, so excluding a material strikes off the
whole line rather than one cell, and any cell id of the row is accepted (not just the quantity
cell's).

Verified on the tester's own request: 2 lines instead of 8, `#001 / رمل / متر / 500` and
`#002 / حديد / طن / 1000`.

### Fix B — a completed request did not reach the department it was sent to

The tester's request was addressed to **Purchasing**, ran a workflow of
`Cost Review (Cost control) → Engineering Review (Engineering & QS, final)`, and after completion
sat in **Engineering & QS**. Purchasing never saw it.

Cause: attaching the workflow overwrote the request's own target department with stage 1's, and
completion left it in the final stage's department. The stages had no notion of the department the
request was actually addressed to.

**Now: completing the final stage lands the request in the department it was originally addressed
to** (`originDepartmentId`), falling back to the final stage's department when there is no
recorded origin. Intermediate approvals are unchanged — they still move the request into the next
stage's department.

That matches the requirement as written — *"an intermediate review stage … **before requests reach
Procurement**"*. The stages are a review gate in front of the destination, not a replacement for
it.

`GET /{id}/workflow` now also returns `destinationDepartmentId` / `destinationDepartmentNameEn` /
`destinationDepartmentNameAr`, so the UI can show "will go to Purchasing" while the request is
still under review. Optional — ignoring it changes nothing.

**No migration.** Both fixes are logic only.

> ⚠️ The one request already completed on UAT (`a0b6efd4-…`) is still parked in Engineering & QS —
> the fix applies to completions from here on, it does not retro-move requests. It needs either a
> one-row correction or a fresh test request.

> ⚠️ Also worth correcting in the workflow configuration: that workflow's final stage uses the
> **In Progress** status, so a completed request displays as "In Progress". A final stage should
> point at a `Completed`-kind status.

---

## 2. Breaking change — read this first

**For a request running a workflow, the action endpoint no longer accepts a target `statusId`.**

Today the web sends `statusId` directly (`task-details.service.ts`), which lets a user jump to any
status. That is exactly what "requests must pass through the stages sequentially" forbids, so the
backend now rejects it:

```
HTTP 400
"This request follows a configured workflow. Send actionType 'approve', 'return' or 'reject'
 instead of a status."
```

Send an action instead and let the stage decide the status:

```http
POST /api/EngineerRequest/{requestId}/action
Content-Type: multipart/form-data

actionType=approve
comments=Quantities verified against BOQ
```

| `actionType` | Effect | `comments` |
|---|---|---|
| `approve` | Advance to the next stage. On the final stage, completes the request | Optional |
| `return` | Send back to an earlier stage. `toStageId` picks which; omit it to go back one | **Required** |
| `reject` | Terminal — the request accepts no further action | **Required** |

**Requests with no workflow keep working on `statusId`, unchanged.** So the client must branch on
`hasWorkflow` from §3, not switch over wholesale. The same applies to the other three types'
action endpoints (`/api/TransferRequest/{id}/action`, `/api/LaborAttendance/{id}/action`,
`/api/FinancialClearance/{id}/action`) — they take `actionType`, `comments` and `toStageId` too.

---

## 3. `GET /api/EngineerRequest/{requestId}/workflow`

The one call that drives the whole UI: where the request stands, and what this user may do.
**Build buttons from these booleans — never from the status name.**

```json
{
  "hasWorkflow": true,
  "workflowId": "…", "version": 2,
  "workflowNameEn": "Purchase approval", "workflowNameAr": "…",
  "currentStageId": "…", "currentSequence": 2, "totalStages": 3,
  "isComplete": false, "isRejected": false,

  "canApprove": true,
  "canReturn": true,
  "canReject": true,
  "canAdjustItems": true,
  "blockedReason": null,

  "stages": [
    { "stageId": "…", "sequence": 1, "nameEn": "Site Request",
      "departmentId": "…", "departmentNameEn": "Site", "departmentNameAr": "…",
      "statusId": "…", "canAdjustItems": false, "isFinal": false,
      "state": "Approved",
      "actionedById": "…", "actionedByName": "Ahmed Ali / أحمد علي",
      "actionedAt": "2026-10-20T09:00:00+00:00", "comments": "Submitted" },

    { "stageId": "…", "sequence": 2, "nameEn": "Cost Control Review",
      "departmentNameEn": "Cost Control", "canAdjustItems": true,
      "state": "Current" },

    { "stageId": "…", "sequence": 3, "nameEn": "Procurement",
      "departmentNameEn": "Procurement", "isFinal": true,
      "state": "Pending" }
  ]
}
```

### `hasWorkflow: false`

No workflow is configured for this request's branch and type. **Keep the existing status-based
UI** for it — status dropdown and all. Do not show a stepper.

### `stages[].state`

| State | Meaning | Suggested rendering |
|---|---|---|
| `Approved` | Passed | filled / tick |
| `Current` | Where the request sits now | highlighted |
| `Pending` | Not reached | muted |
| `Returned` | Was approved, then the request was sent back behind it | warning |
| `Rejected` | The request was rejected at this stage | error |

### Permission booleans

`canApprove` / `canReturn` / `canReject` / `canAdjustItems` already account for the current stage's
department and the same team-lead / assignee rules the rest of the system uses. When the user
cannot act, `blockedReason` says why in a sentence you can show directly, e.g.
*"This request is waiting on another department."* or *"Only the team lead of this department can
action this stage."*

Do not re-derive any of this on the client.

---

## 4. Cost Control / Finance line-item review

Available while a request sits at a stage configured with `canAdjustItems: true`.

### `GET /api/EngineerRequest/{requestId}/items/review-context`

```json
{
  "itemCount": 3, "adjustedCount": 1, "excludedCount": 1,
  "items": [
    {
      "itemId": "…", "itemSource": "SpecialFieldItem",
      "constructionItemId": "…", "itemCode": "CEM-001",
      "nameEn": "Cement 50kg", "nameAr": "…", "unit": "Bag",
      "rowIndex": null,

      "requestedQuantity": 200,
      "previouslyPurchasedQuantity": 320,
      "boqQuantity": null,
      "boqRemainingQuantity": null,

      "approvedQuantity": 150,
      "isExcluded": false, "exclusionReason": null,
      "adjustedByName": "Sara Nabil / سارة نبيل",
      "adjustedAt": "2026-10-26T11:00:00+00:00",
      "effectiveQuantity": 150
    }
  ]
}
```

| Field | Notes |
|---|---|
| `requestedQuantity` | What the site asked for. **Never changes.** |
| `previouslyPurchasedQuantity` | How much of this item the project already received on earlier requests. Computed from existing data. `0` for free-text list rows, which have no catalogue item to total against |
| `boqQuantity`, `boqRemainingQuantity` | **Always `null` today — there is no BOQ module in the system yet.** The fields exist so the screen can be built against its final shape and start showing numbers with no API change once BOQ is delivered. Render them as "—" / "not available", **never as 0** |
| `approvedQuantity` | What the review approved. `null` = not reviewed yet |
| `effectiveQuantity` | `approvedQuantity ?? requestedQuantity` — what Procurement and goods receipt work from |
| `itemSource` | `SpecialFieldItem` (catalogue picker) or `SpecialFieldListItem` (repeatable free-text row) |

### `POST /api/EngineerRequest/{requestId}/items/review`

```json
{
  "comments": "Checked against last month's deliveries",
  "items": [
    { "itemId": "…", "approvedQuantity": 150 },
    { "itemId": "…", "isExcluded": true, "exclusionReason": "No approved BOQ line" },
    { "itemId": "…", "approvedQuantity": 80 }
  ]
}
```

Returns the same shape as `review-context`, so the screen can re-render from the response.

Rules the backend enforces:

- `approvedQuantity` must be ≥ 0 and **not above** `requestedQuantity`. A review exists to cut a
  request down to what is approved, not to inflate it (`Review.AboveRequested`).
- `exclusionReason` is **required** whenever `isExcluded` is true (`Review.ReasonRequired`).
- Only allowed at a `canAdjustItems` stage, by someone authorized for that stage's department
  (`Workflow.StageCannotAdjustItems`, `Workflow.Unauthorized`).

### Excluded items must stay visible

The requested quantity is never overwritten and **no row is ever deleted** — an excluded item is
flagged, not removed. Render it struck through with its reason, so the site engineer can see what
was cut and why. Hiding it defeats the point.

Downstream stages and goods receipt work from `effectiveQuantity` and ignore excluded rows. A
goods receipt against an excluded item is clamped to 0.

---

## 5. Admin configuration API — Angular only

Write endpoints require `SuperAdmin` or `IT`.

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/RequestWorkflow` | Create the workflow for a branch + request type |
| `PUT` | `/api/RequestWorkflow` | Edit — **saves as a new version** |
| `DELETE` | `/api/RequestWorkflow/{id}` | Deactivate |
| `GET` | `/api/RequestWorkflow/branch/{branchId}` | Every version for a branch |
| `GET` | `/api/RequestWorkflow/active/{branchId}/{requestType}` | The active version (404 = none configured) |
| `GET` | `/api/RequestWorkflow/{id}` | One version, with `inFlightCount` |

`requestType` is one of: `EngineerRequest`, `InternalRequest`, `TransferRequest`,
`LaborAttendance`, `FinancialClearance`.

### Create / edit payload

```json
{
  "branchId": "…",
  "requestType": "EngineerRequest",
  "nameEn": "Purchase approval", "nameAr": "…",
  "stages": [
    { "sequence": 1, "departmentId": "…", "statusId": "…", "nameEn": "Site Request",
      "nameAr": "…", "canAdjustItems": false, "isFinal": false },
    { "sequence": 2, "departmentId": "…", "statusId": "…", "nameEn": "Cost Control Review",
      "nameAr": "…", "canAdjustItems": true,  "isFinal": false },
    { "sequence": 3, "departmentId": "…", "statusId": "…", "nameEn": "Procurement",
      "nameAr": "…", "canAdjustItems": false, "isFinal": true }
  ]
}
```

`PUT` takes `id` instead of `branchId`/`requestType` and **replaces the stage list wholesale**.

### Validation the screen should mirror

| Error code | Rule |
|---|---|
| `Workflow.TooFewStages` / `Workflow.TooManyStages` | Between 2 and 20 stages |
| `Workflow.NonContiguousSequence` | `sequence` must run 1..N with no gaps or duplicates |
| `Workflow.FinalStageRequired` | Exactly one stage with `isFinal: true` |
| `Workflow.FinalStageMustBeLast` | The final stage must be last in the sequence |
| `Workflow.TerminalStatusOnStage` | A stage cannot use a Rejected or Cancelled status — a request there could never advance |
| `Workflow.AlreadyConfigured` | That branch + request type already has an active workflow. Edit it instead |
| `Workflow.DepartmentNotFound` / `Workflow.StatusNotFound` | Referenced rows must exist |

A department may appear more than once — a request legitimately comes back to Site at the end.

### Versioning — surface this in the UI

Editing a workflow **creates a new version** and retires the old one. Requests already
mid-approval keep running the version they started on, so an edit can never move or orphan them.

`inFlightCount` on the GET tells you how many requests are currently running that version. When
it is non-zero, warn before saving:

> *"12 requests are currently running this workflow. Saving creates version 3 — those 12 will
> finish on version 2."*

### `stages[].departmentHasNoMembers`

`true` means that stage's department has no engineers at all, so a request arriving there would
have nobody able to action it. Show a warning on the config screen; the backend allows it (the
department may be staffed later) but it is almost always a mistake.

---

## 6. Angular work items (`sole_agent`)

### 6.1 Task detail page — stage actions instead of a status dropdown

[task-details.service.ts](../sole_agent/src/app/features/tasks/services/task-details.service.ts)

1. On load, call `GET /api/EngineerRequest/{id}/workflow`.
2. `hasWorkflow: false` → leave the page exactly as it is today.
3. `hasWorkflow: true` →
   - replace the status dropdown with **Approve / Return / Reject** buttons, shown from
     `canApprove` / `canReturn` / `canReject`;
   - show `blockedReason` when none are available;
   - `Return` opens a dialog with a **required** comment and an optional earlier-stage picker
     (the `stages` entries with `sequence < currentSequence`);
   - `Reject` opens a dialog with a **required** comment and a confirmation;
   - post `actionType` + `comments` (+ `toStageId`) to `/action`, and **stop sending `statusId`**.

### 6.2 Stage stepper

A horizontal stepper from `stages[]`, coloured by `state`, labelled with the stage name and its
department. Each passed stage shows `actionedByName`, `actionedAt` and `comments` — that is the
mandatory-approval audit trail the client asked for.

Task rows and the detail header should also show the short form: **"3 of 5 — Finance Review"**
from `currentSequence` / `totalStages` / the current stage's name.

### 6.3 Cost Control review screen

New page, reachable when `canAdjustItems` is true. A table of `review-context` items:

| Item | Unit | Requested | Already purchased | BOQ | BOQ remaining | Approved | Exclude |
|---|---|---|---|---|---|---|---|

- `Approved` is an editable number, defaulting to `approvedQuantity ?? requestedQuantity`, capped
  at `requestedQuantity`.
- `Exclude` is a checkbox that reveals a **required** reason field.
- BOQ columns show "—" while `boqQuantity` is null. Do not hide the columns; they are the reason
  the screen exists and they will start filling in.
- Submit to `items/review`, then re-render from the response.

### 6.4 Admin workflow configuration screen

New screen under the lookups / settings area. Per branch and request type:

- drag-to-order stage list, each row: department select, status select, name EN/AR,
  `canAdjustItems` toggle, `isFinal` toggle;
- client-side mirror of the §5 validation so the user is not round-tripping for obvious mistakes;
- the `inFlightCount` warning from §5 before saving an edit;
- a `departmentHasNoMembers` warning per stage;
- a version history list from `GET /api/RequestWorkflow/branch/{branchId}` (versions are
  read-only once retired).

The status select should show each status's `kind` — a plain intermediate stage wants a `Custom`
status, and the screen should steer admins there rather than reusing `COMPLETED` for a mid-flow
stage.

### 6.5 Status `kind` cleanup (carried over from Phase 0)

[task-details.helpers.ts:52-58](../sole_agent/src/app/features/tasks/helpers/task-details.helpers.ts#L52-L58)
still decides "is this request finished?" by matching status codes. Every status payload now
returns `kind`. Replace:

- `TERMINAL_STATUS_CODES` → `kind === 'Rejected' || kind === 'Cancelled'`
- `MISSING_INFO_CODES` → `kind === 'PendingInfo'` (note: the current list lumps `ON_HOLD` in with
  missing-information; `kind` separates them properly — `OnHold` vs `PendingInfo`)

This matters more now than it did before: once admins create their own stage statuses, code
matching will be wrong.

---

## 7. Mobile work items

1. **Read the workflow state** on the request detail screen:
   `GET /api/EngineerRequest/{id}/workflow`. `hasWorkflow: false` → keep the current UI.
2. **Replace the status picker with stage actions** for workflow-driven requests — Approve /
   Return / Reject, from `canApprove` / `canReturn` / `canReject`. Show `blockedReason` when the
   user cannot act. Require a comment for return and reject.
3. **Stop sending `statusId`** on `/action` for those requests; it is rejected with a 400.
4. **Show the stage position** on list rows and the detail header: "3 of 5 — Finance Review".
5. **Show the stepper** from `stages[]` with who approved each stage and when.
6. **Show the department** each request currently sits in — with stages routing between
   departments this is what tells the user why it is on their list.
7. **Excluded items must render struck through with their reason** wherever request items are
   shown, and quantities should display `effectiveQuantity`, not the requested figure, once
   `approvedQuantity` is set.
8. **Do not call any `/api/RequestWorkflow` write endpoint.** Configuration is Angular-only.
9. Optional: the Cost Control review screen (§6.3) if reviewers work on mobile.

---

## 8. Test checklist

Configure a 3-stage workflow on one branch: Site → Cost Control (`canAdjustItems`) → Procurement
(`isFinal`).

- [ ] A branch with **no** workflow configured behaves exactly as before — status dropdown works,
      no stepper.
- [ ] A new request in the configured branch lands at stage 1, owned by stage 1's department.
- [ ] Approve → the request appears in Cost Control's queue and leaves Site's.
- [ ] Sending a raw `statusId` on a workflow-driven request returns 400 with the message in §2.
- [ ] A user from a department that is not the current stage sees `canApprove: false` and a
      `blockedReason`.
- [ ] Return without a comment → 400 `Workflow.CommentRequired`.
- [ ] Return to a later stage → 400 `Workflow.NotAnEarlierStage`.
- [ ] Return from stage 1 → 400 `Workflow.AtFirstStage`.
- [ ] Reject → terminal; any further action returns 400 `Workflow.AlreadyTerminal`.
- [ ] Approving the final stage completes the request; in a `requiresGoodsReceipt` department it
      still triggers the site engineer's receipt confirmation.
- [ ] Cost Control cuts 200 → 150 and excludes one line; the site engineer sees the original 200,
      the approved 150, and the excluded line struck through with its reason.
- [ ] `approvedQuantity` above `requestedQuantity` → 400 `Review.AboveRequested`.
- [ ] Exclude without a reason → 400 `Review.ReasonRequired`.
- [ ] Goods receipt cannot record more than the **approved** quantity, and records 0 against an
      excluded item.
- [ ] Editing the workflow while a request is at stage 2 creates version 2; the in-flight request
      stays on version 1 at stage 2, and a new request starts on version 2.
- [ ] Repeat for financial claims, transfer requests and labor attendance.
- [ ] Up to 20 stages saves; 21 is rejected.

---

## 9. What the backend verified

Before hand-off, the engine was exercised end-to-end against the real UAT schema inside a
rolled-back transaction — **57 checks, all passing**:

- **back-compat (the table in §1):** with no workflow configured, attach is a no-op and
  `hasWorkflow` is false; a request that predates a workflow still reports `hasWorkflow: false`
  after one exists, cannot be driven by the engine, cannot have items adjusted, and is not counted
  as in-flight; a request created after configuration does pick it up; another request type and
  another branch are unaffected;
- configuration validation (contiguity, single final stage, final-must-be-last, terminal status
  rejection, min/max stages, duplicate active workflow, unknown request type);
- attach on create, and sequential approve through to completion;
- return (comment required, earlier-stage only, first-stage boundary);
- reject (comment required, terminal afterwards);
- item-adjustment gating by stage;
- versioning (new version created, old deactivated, in-flight request untouched, active lookup
  returns the new version);
- the state read, including a rejected request reporting `isRejected` with actions blocked.

Four status-desync bugs were found and fixed during that pass: the nightly New→InProgress and
InProgress→Delayed job, the assign-engineer auto-advance, the missing-information auto-reset, and
the goods-receipt status moves all used to rewrite the status directly. On a workflow-driven
request each would have left it showing a status its stage does not map to — in effect faking an
approval. All four are now skipped when `CurrentStageId` is set, and unchanged otherwise.

Migration backfills verified on UAT: `OriginDepartmentId` set on all 313 existing requests with
zero mismatches, and `TransferRequests.DepartmentId` matching the requester's department on all 8
rows — the same value the old queries derived.

**Not yet verified:** the HTTP layer end-to-end (no running API was exercised), notifications, and
anything involving a real signed-in engineer rather than an admin identity. Those need a
deployed UAT build and the §8 checklist.
