# Fixing approved quantities after a workflow has finished

**Two mechanisms: Reopen, and Department Correction.**

**Status:** implemented on the backend, verified end to end against UAT (`db_ac60b4_uatv2`).
**Audience:** front-end (`sole_agent`) and mobile teams.
**Date:** 15 December 2026.

---

## 1. The problem

A purchase request runs its workflow. Somebody **cuts a quantity** — the site asked for 34, only 20
was approved. The workflow completes, the request lands in the department it was addressed to
(Purchasing), the goods are bought and delivered against the 20, and the site engineer records the
receipt.

Then the site says: *we accepted the 20 that arrived, but the job needs the full 34.*

Before this change there was **nothing anyone could do**:

* The site engineer's `receivedQuantity` is clamped to the approved quantity — he physically cannot
  record more than 20, so he cannot express the shortfall through the receipt screen.
* The approved quantity can only be changed through `POST /{id}/items/review`, which required the
  request to be **at a stage** with `canAdjustItems`.
* The workflow is **finished** — `currentStageId` is `null` — so there was no such stage.

The request was a dead end: complete, short, and unfixable.

Real example on UAT: request `24fcda85-bb79-4b4e-87fd-aa5cf652b242` ("Test partial not accept"),
rows `34 → approved 20 → received 20` and `343 → approved 200 → received 200`.

---

## 2. The rule: **whoever cut it, fixes it**

There are two completely different situations hiding behind "the quantity is wrong", and they need
two different answers:

| Who cut the quantity | How it gets fixed | Needs approval again? |
|---|---|---|
| **A review stage** (Cost control, technical office…) | **Reopen** — the request goes back to that stage, the reviewer changes it and re-approves | **Yes** |
| **The department holding the request** (Purchasing…) | **Department Correction** — that same person edits it directly, no reopen | **No** |

The reasoning: a review stage's cut is a decision, and a department must not be able to quietly
overturn it — otherwise cost approval means nothing. But when the **department itself** made the cut,
sending the request back through stages that approved the line untouched asks them to re-decide
something they never decided. So the department corrects its own work directly.

The backend enforces this **per row**, using the `adjustedById` already recorded on every line.

---

## 3. Which request types

The workflow engine is shared, so **both mechanisms work on all four workflow-driven request
types**, each through its own existing endpoints:

| Request type | Action endpoint | Item-review endpoint |
|---|---|---|
| Engineer / purchase requests | `POST /api/EngineerRequest/{requestId}/action` | `POST /api/EngineerRequest/{requestId}/items/review` |
| Transfer requests | `POST /api/TransferRequest/{id}/action` | `POST /api/TransferRequest/{id}/items/review` |
| Financial clearances | `POST /api/FinancialClearance/{id}/action` | `POST /api/FinancialClearance/{id}/items/review` |
| Labor attendance sheets | `POST /api/LaborAttendance/{id}/action` | `POST /api/LaborAttendance/{id}/items/review` |

Everything below is written against the engineer-request endpoints — the ones the goods-receipt case
needs. The other three take the same inputs. Only engineer requests have the goods-receipt behaviour
(§5.3, §6.3) and the confirmed-receipt guard; the other three have no receipts.

---

# PART A — Reopen

## 4. What it does

The department currently **holding** a finished request sends it back to a chosen review stage, with
a mandatory reason. The request re-enters the workflow at that stage, the reviewer there adjusts the
line items and approves again, and it runs forward exactly as the first time.

| | Before reopen | After reopen |
|---|---|---|
| `currentStageId` | `null` | the chosen stage |
| `statusId` | whatever the holding department set (e.g. *In Progress*) | the chosen stage's status |
| `departmentId` | the holding department (e.g. *Purchasing*) | the chosen stage's department |
| `needsReceiptConfirmation` | `true` | **`false`** |
| `assignToId` | whoever was handling it | `null` (back in the department's queue) |

`needsReceiptConfirmation` is cleared deliberately: the quantities the site is being asked to
receive are the very thing going back under review, so leaving the request on his receipt list while
a reviewer changes the numbers underneath him would be wrong. **Earlier receipt rows are kept** —
they are the evidence of what was delivered and the reason for reopening.

### 4.1 Who may press it

The same rule as any stage action, applied to the department **holding the request right now** (not
to a stage — the request is not at one):

1. Super Admin / Admin — always.
2. The **team lead** of the holding department.
3. The engineer the request is **assigned to**.
4. Any **member** of the holding department, *if that department has no team lead* (the existing
   "a department with no lead must not be a dead end" rule).

Everybody else — including the site engineer who raised the request — gets `canReopen: false`.

## 5. Reopen API

### 5.1 Reading the state — `GET /api/EngineerRequest/{requestId}/workflow`

(the same `workflow` object also appears on `GET /api/EngineerRequest/{id}` and on the public report)

```jsonc
{
  "hasWorkflow": true,
  "isComplete": true,
  "currentStageId": null,
  "currentSequence": 2,
  "totalStages": 2,

  "canApprove": false,
  "canReturn": false,
  "canReject": false,
  "canRequestInfo": false,

  // ── NEW ──────────────────────────────────────────────────────────
  "canReopen": true,                 // show the Reopen button
  "reopenableStageIds": [            // the stages it may target, in order
    "…stage-1-id…",
    "…stage-2-id…"                   // the LAST one is the default
  ],
  "canAdjustItems": true,            // see PART B
  "isDepartmentCorrection": true,    // see PART B

  "blockedReason": null,
  "stages": [ /* unchanged — use these for the stage names/departments */ ]
}
```

* `canReopen` is only ever `true` when `isComplete` is `true`, the workflow has at least one stage
  with `canAdjustItems`, and the caller passes the authorization in §4.1.
* A **rejected** request is terminal — `canReopen` stays `false`.
* `reopenableStageIds` contains exactly the stages whose `canAdjustItems` is `true`. Look each id up
  in the `stages` array for its name and department to build the picker.

### 5.2 Taking the action — `POST /api/EngineerRequest/{requestId}/action`

`multipart/form-data`, the **same endpoint as approve / return / reject**:

| field | required | notes |
|---|---|---|
| `actionType` | yes | `reopen` |
| `comments` | **yes** | the reason. Reopening undoes a completion people have already acted on, so the trail has to say why. |
| `toStageId` | no | which stage to reopen at. Omit it for the **last** stage with `canAdjustItems` (the shortest re-review). Pass an earlier id to send it further back. |

Nothing else is read for this action — no `statusId`, no `assignToId`.

**Success (200)**

```json
{ "success": true, "message": "Request reopened — it is back under review." }
```

Refresh the request afterwards: its stage, status, department and assignee have all changed.

**Failures**

| Message | Why |
|---|---|
| `Say why the request is being reopened.` | `comments` empty. Validate client-side too. |
| `This request is still inside its workflow. Use return to send it to an earlier stage.` | `currentStageId` is not null — use `return`, not `reopen`. |
| `This request does not follow a workflow, so there is nothing to reopen.` | `workflowId` is null. |
| `This request's delivery has already been confirmed received, so it cannot be reopened.` | A receipt with `isConfirmed: true` closed the delivery. |
| `The stage to reopen at does not belong to this request's workflow.` | Bad `toStageId`. |
| `This workflow has no stage that can adjust line items…` | Nothing to reopen at; pass `toStageId` explicitly if you still want to. |
| `This request is waiting on another department.` / `Only the team lead of this department…` | Not authorized. Mirrors `blockedReason`. |

### 5.3 Activity log

```
WorkflowReopened
```

with `fromStageId: null` (it was not at a stage), `toStageId` = the stage it went back to, and the
reason in `comments`.

---

# PART B — Department Correction

## 6. What it does

The department holding a **finished** request edits the line items **in place** — no reopen, no
stage change, no re-approval — using the normal item-review screen. Limited to rows that department
adjusted itself, or that nobody adjusted.

| | Before | After |
|---|---|---|
| `currentStageId` | `null` | **`null`** (unchanged — the request does not move) |
| `statusId` / `departmentId` / `assignToId` | — | **unchanged** |
| the row's `approvedQuantity` | 20 | 34 |
| `needsReceiptConfirmation` | `true` or `false` | **`true`** (the site is asked to receive the new figure) |

### 6.1 Who may do it

Exactly the same four rules as §4.1 — the team lead of the holding department, the assignee, any
member when there is no lead, or an admin. The site engineer who raised the request cannot.

### 6.2 Which rows

| the row's `adjustedById` | may the department change it? |
|---|---|
| `null` — nobody has adjusted it | **yes** (the department is making the first cut) |
| an engineer **in the holding department** | **yes** (correcting its own cut) |
| an engineer **outside** it — a review stage | **no** → must use Reopen |

Membership is read from both sources the system uses (the `EngineerDepartments` join table and the
legacy `Engineers.DepartmentId` column), so an engineer who predates the join table is not treated
as an outsider in their own department.

### 6.3 Goods receipt

After a correction, if the holding department has `requiresGoodsReceipt` and no receipt has been
**confirmed** yet, `needsReceiptConfirmation` is set back to `true` — the site engineer is asked to
receive against the new quantity, and the `receivedQuantity ≤ effectiveQuantity` clamp now permits
the larger number. A delivery the site already confirmed is **not** reopened by an edit.

## 7. Department Correction API

### 7.1 Reading the state

Same endpoint as §5.1. Two fields:

* **`canAdjustItems: true`** — the edit screen is available. (It was already used for a review
  stage; now it is also true for the holding department on a finished request.)
* **`isDepartmentCorrection: true`** — tells you *which* of the two it is. `false` means a normal
  stage review.

The flag says "the screen is available". The **per-row** rule in §6.2 is enforced on submit, because
the engine does not know the item tables. The client can either let the user try and surface the
refusal, or grey out rows whose `adjustedBy` sits outside the department — the review-context
endpoint already returns `adjustedBy` per row.

### 7.2 Submitting — `POST /api/EngineerRequest/{requestId}/items/review`

**No new fields.** Exactly the same body as a stage review:

```jsonc
{
  "comments": "Site rejected the cut — restoring the requested quantity.",
  "items": [
    { "itemId": "…row or cell id…", "approvedQuantity": 34 }
  ]
}
```

Still subject to the existing rules: `approvedQuantity` must be **≥ 0 and ≤ the originally requested
quantity**. A correction can therefore restore a cut up to what the site originally asked for, but
cannot inflate a request beyond it — for more than that the site raises a new request.

**New failure**

| Code | Message |
|---|---|
| `Review.AdjustedByAnotherDepartment` | `N of the item(s) sent were adjusted by a review stage, not by this department. Reopen the request to change those, or leave them out of this edit.` |

### 7.3 Activity log

One new `actionType`:

```
ItemsCorrectedByDepartment
```

with `fromStageId: null` / `toStageId: null` (the request is not at a stage) and the same
`"N item(s) reviewed, M excluded."` tally in `comments` as `ItemsAdjusted`. Render it in the
timeline like the other item entries, worded as a department correction rather than a review.

---

## 8. What the UI needs to do

1. **Completed request screen** — read `workflow`:
   * `canAdjustItems && isDepartmentCorrection` → show **Edit quantities** (opens the existing item
     review screen).
   * `canReopen` → show **Reopen**.
   * Both can be true at once — that is the normal case for the holding department. Present *Edit
     quantities* as the first choice and *Reopen* as "send back for re-approval".
2. **Edit quantities (correction mode)** — the same screen as a stage review. Rows whose
   `adjustedBy` is outside the department are not editable; if the user tries anyway, show the
   `Review.AdjustedByAnotherDepartment` message with a shortcut to Reopen.
3. **Reopen dialog** — a stage picker from `reopenableStageIds` × `stages` (default: the **last**
   id), plus a **required** reason. Submit `actionType=reopen`, `comments`, `toStageId`.
4. **After either** — reload the request.
   * After a correction it stays where it is, with the new quantities, and returns to the site
     engineer's receipt list.
   * After a reopen it is at a stage again, so the ordinary workflow UI takes over.
5. **Goods-receipt screens** — a reopened request drops **off** the site engineer's confirm-receipt
   list; a corrected request comes **back onto** it. Past receipts stay visible as history in both
   cases.
6. **Mobile** — same two flows; the stage picker can collapse to "send back to *&lt;default stage&gt;*"
   with an optional "choose a different stage".

---

## 9. The full cycle, end to end

```
site engineer raises purchase request
        │
        ▼
  stage 1 (canAdjustItems) ── reviewer approves (or cuts)
        │
        ▼
  stage 2 (final)          ── approves
        │
        ▼
  WorkflowCompleted → request lands in Purchasing (requiresGoodsReceipt)
  needsReceiptConfirmation = true
        │
        ▼
  ── Purchasing cuts a quantity itself (department correction) ──┐
  goods bought & delivered → site records receipt 20 of 20,      │
  partial, NOT confirmed: "we got what was approved,             │
  but we need the rest"                                          │
        │                                                        │
        ├──► who cut it? ────────────────────────────────────────┘
        │
        ├─ a REVIEW STAGE cut it
        │       ▼
        │   ★ REOPEN with a reason ★
        │   currentStageId = chosen stage · departmentId = that stage's (partner-resolved)
        │   statusId = that stage's · needsReceiptConfirmation = false · assignToId = null
        │   activity = WorkflowReopened
        │       ▼
        │   reviewer raises the quantity → approves → workflow completes again
        │       ▼
        │   back to Purchasing, needsReceiptConfirmation = true
        │
        └─ PURCHASING itself cut it
                ▼
            ★ EDIT QUANTITIES in place ★
            approvedQuantity 20 → 34 · stage/status/department unchanged
            needsReceiptConfirmation = true
            activity = ItemsCorrectedByDepartment
                ▼
        site engineer receives the remaining quantity
```

---

## 10. Notes and edge cases

* **Partner-routed stages are re-resolved on reopen.** If the target stage's `routingMode` is
  `ByRequesterPartner`, the request goes to the department mapped to the **requester's partner**,
  exactly as the first pass did — not to the stage's fallback department.
* **Reopen can be used more than once**, but only from a finished state. Once the request is back at
  a stage the action is refused and `return` is the right tool.
* **A confirmed receipt blocks reopen**, and stops a correction from re-triggering the receipt
  handoff. The quantities have been signed for.
* **A correction never changes the stage history.** The stepper still reads "2 of 2, complete" —
  which is accurate: no stage re-decided anything.
* **The requested quantity is never overwritten** by either mechanism. `value` / `quantity` keeps
  what the site asked for, `approvedQuantity` sits beside it, and `effectiveQuantity` is what
  downstream acts on — unchanged contract.
* **Nothing changed** for requests without a workflow, or for approve / return / reject /
  missing_info.

---

## 11. Backend changes (for reference)

| File | Change |
|---|---|
| `Contracting.Shared/Constants/WorkflowActions.cs` | `Reopen = "reopen"` added to the action list; `WorkflowActivityTypes.WorkflowReopened` and `ItemsCorrectedByDepartment` added. |
| `Contracting.Shared/Dtos/.../RequestWorkflowStateDto.cs` | `CanReopen`, `ReopenableStageIds`, `IsDepartmentCorrection`; `CanAdjustItems` documented for both modes. |
| `Contracting.Shared/Dtos/.../TakeActionRequestDto.cs` | docs for `reopen` on `actionType` / `toStageId` (no new fields). |
| `Contracting.Infrustructure/Inteface/business/IRequestWorkflowEngine.cs` | `WorkflowTransition.IsReopen`; `EnsureCanAdjustItemsAsync` now returns an `ItemAdjustmentPermit` (stage **or** department correction); new `FindAdjustmentsOutsideDepartmentAsync`. |
| `Contracting.Infrustructure/Features/business/RequestWorkflowEngine.cs` | `PrepareTransitionAsync` dispatches `reopen` **before** the "no current stage" rejection; new `BuildReopenAsync`; `EnsureCanAdjustItemsAsync` grants the department-correction permit; `GetStateAsync` fills `CanReopen` / `ReopenableStageIds` / `CanAdjustItems` / `IsDepartmentCorrection`; membership check for adjusters. |
| `Contracting.Infrustructure/Features/business/EngineerRequestService.cs` | routes `reopen` to the workflow path for a request with no current stage; blocks it when a confirmed receipt exists; clears `NeedsReceiptConfirmation` on `IsReopen`; enforces "whoever cut it, fixes it" per row; re-arms the receipt handoff after a correction; new activity type; success message. |
| `TransferRequestService.cs`, `FinancialClearanceService.cs`, `LaborAttendanceService.cs` | the same reopen routing and the same per-row correction rule, so the flags mean the same thing on every request type. |
| `Contracting.API/Controllers/EngineerRequestController.cs` | comment on `items/review` updated for the two ways in. |

**No migration.** No schema change — both mechanisms reuse the existing stage, status, department,
`adjustedById` and activity columns.

---

## 12. Verification run (UAT, request `24fcda85-…`)

Run through the real engine and the real service. The write test ran **inside a transaction that was
rolled back**, so the live row was left exactly as it was.

```
1. GetStateAsync as Mustafa Mosaad Abdelatty (holding department Purchasing)
   isComplete=True  currentStageId=null  2 of 2
   CanReopen=True   reopenableStageIds=2
      seq 1  Cost Approval  -> Eng. Ibrahim Technical office   (canAdjustItems=True, state=Approved)
      seq 2  Cost approval  -> Cost control                    (canAdjustItems=True, state=Approved)
   CanAdjustItems=True  IsDepartmentCorrection=True

2. GetStateAsync as Mohamed Abd EL-Hady (the requester, not in Purchasing)
   CanReopen=False  CanAdjustItems=False  IsDepartmentCorrection=False

3. Reopen guards
   reopen, no reason                      -> Workflow.ReopenReasonRequired
   reopen, reason, default stage          -> OK  toStage='Cost approval'  toDept='Cost control'  isReopen=True
   reopen at stage 1 (partner-routed)     -> OK  toStage='Cost Approval'  toDept='Eng. Ibrahim Technical office'
   reopen at a stage of another workflow  -> Workflow.StageNotInWorkflow
   approve (no current stage)             -> Workflow.NotWorkflowDriven

4. Reopen end to end
   success=True  "Request reopened — it is back under review."
   now at stage : Cost approval | department: Cost control | status: New
   NeedsReceiptConfirm : False | assignToId : null
   activity     : WorkflowReopened by Mustafa Mosaad Abdelatty to=191c864b-… "Site still needs the quantity that was cut…"
   reopen again : refused — "This request is still inside its workflow."

5. Department correction end to end
   rows on this request: row 0 value=34 approvedQty=20 adjustedBy=Ibrahim Mostafa (technical office)
   row cut by a review stage      -> REFUSED  Review.AdjustedByAnotherDepartment
                                     "…adjusted by a review stage, not by this department. Reopen…"
   same row, cut by Purchasing    -> OK  approvedQty 20 -> 34
                                     currentStageId still null (no reopen)
                                     needsReceiptConfirmation = True
                                     activity = ItemsCorrectedByDepartment, fromStageId = null

6. After rollback: 0 WorkflowReopened rows, 8 activity rows (unchanged), currentStageId still null,
   needsReceiptConfirmation still True, rows still 34→20 and 343→200 adjusted by Ibrahim Mostafa.
```
