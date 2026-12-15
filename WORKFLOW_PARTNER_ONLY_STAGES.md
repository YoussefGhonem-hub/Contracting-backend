# Partner-only workflow stages — what the web and mobile clients need to change

**Audience:** front-end (Angular) and mobile developers.
**Status:** backend is done, built and verified against UAT. Nothing is live on your side yet.
**Backwards compatible:** every change is additive. If you ship nothing, today's screens keep
working exactly as they do now.

---

## 1. The problem this solves

A workflow stage can be routed **by the requester's partner**: a request from an Akram engineer
goes to Eng. Ibrahim's technical office, one from a Magdy engineer goes to Eng. Magdy's office.

Until now every such stage also needed a **default department**, used for a requester who belongs
to no partner at all. That meant a partnerless site engineer was always sent through a review step
that was never meant for them — usually the same department that reviews the *next* stage anyway,
so the request was reviewed twice by the same people.

**Now the default department is optional.** A partner-routed stage with no default department is
*partner-only*: it reviews only the partners listed on it, and **anyone else skips it entirely**
and goes straight to the next stage that applies to them.

| Requester | What happens |
|---|---|
| Has a partner that the stage routes | Goes to that partner's department — **unchanged** |
| Has no partner | **Skips the stage** |
| Has a partner the stage does not route | **Skips the stage** |

If the stage still has a default department set, nothing at all changes — the old fallback
behaviour is intact. Skipping only happens when an admin deliberately clears it.

---

## 2. Reading a request's workflow state

Same endpoint as before, one per request type:

```
GET /api/EngineerRequest/{requestId}/workflow
GET /api/LaborAttendance/{id}/workflow
GET /api/TransferRequest/{id}/workflow
GET /api/FinancialClearance/{id}/workflow
```

### New fields

On the **response root**:

| Field | Type | Meaning |
|---|---|---|
| `applicableStages` | `int` | How many stages **this** request actually passes through. Equals `totalStages` on an ordinary request. |
| `skippedStageIds` | `Guid[]` | The stages this request skips, in order. Empty on an ordinary request. |

`totalStages` is **unchanged** — it still counts every configured stage — so an existing
"`currentSequence` of `totalStages`" header keeps working untouched.

On **each entry of `stages[]`**:

| Field | Type | Meaning |
|---|---|---|
| `isSkipped` | `bool` | This request does not pass through this stage. |
| `skipReasonEn` | `string?` | Why, in English. Null unless `isSkipped`. |
| `skipReasonAr` | `string?` | Why, in Arabic. Null unless `isSkipped`. |
| `state` | `string` | Can now also be **`"Skipped"`** — see below. |
| `departmentId` | `Guid?` | **Now nullable.** Null exactly when `isSkipped` is true. |

### `state` values

`Approved` · `Current` · `Pending` · `Returned` · `Rejected` · **`Skipped`** ← new

Treat an unknown `state` as `Pending` so a future value never breaks the stepper.

### ⚠️ One breaking-ish detail

`stages[].departmentId` used to always be a GUID; it is now **nullable**. If your model types it
as a non-optional string/UUID, make it optional. `departmentNameEn` / `departmentNameAr` were
already nullable and stay null for a skipped stage.

### Sample response

A purchase request raised by a site engineer with no partner, on a workflow whose first stage is
partner-only:

```json
{
  "hasWorkflow": true,
  "workflowNameEn": "Purchase cycle",
  "version": 11,
  "currentStageId": "2f0f...",
  "currentSequence": 2,
  "totalStages": 2,
  "applicableStages": 1,
  "skippedStageIds": ["191c864b-2f1b-43ff-b9c8-5e1629ec6de0"],
  "destinationDepartmentId": "983c289d-...",
  "isComplete": false,
  "isRejected": false,
  "canApprove": false,
  "canReturn": false,
  "canReject": false,
  "canRequestInfo": false,
  "canAdjustItems": false,
  "canReopen": false,
  "reopenableStageIds": [],
  "blockedReason": "This request is waiting on another department.",
  "stages": [
    {
      "stageId": "191c864b-2f1b-43ff-b9c8-5e1629ec6de0",
      "sequence": 1,
      "nameEn": "Tech Approval",
      "nameAr": "الموافقة الفنية",
      "departmentId": null,
      "departmentNameEn": null,
      "departmentNameAr": null,
      "isSkipped": true,
      "skipReasonEn": "Skipped — the requester has no partner, and this step is only for requesters whose partner is routed to a department here.",
      "skipReasonAr": "تم تخطّيها — مقدّم الطلب مش تابع لأى partner، والمرحلة دى مخصصة فقط لمقدّمى الطلبات اللى الـ partner بتاعهم متوجّه لإدارة فى المرحلة دى.",
      "state": "Skipped",
      "canAdjustItems": true,
      "isFinal": false,
      "actionedById": null,
      "actionedByName": null,
      "actionedAt": null,
      "comments": null
    },
    {
      "stageId": "2f0f...",
      "sequence": 2,
      "nameEn": "Cost approval",
      "nameAr": "موافقة التكاليف",
      "departmentId": "1714a979-...",
      "departmentNameEn": "Cost control",
      "departmentNameAr": "مراقبة التكاليف",
      "isSkipped": false,
      "skipReasonEn": null,
      "skipReasonAr": null,
      "state": "Current",
      "canAdjustItems": true,
      "isFinal": true
    }
  ]
}
```

When the requester *does* have a routed partner, the same request comes back with
`applicableStages == totalStages`, `skippedStageIds: []`, and no stage carrying `isSkipped: true`.
Nothing to render differently.

---

## 3. What to render

1. **Keep the skipped stage in the stepper, in its real position.** Do not filter it out. The
   whole point of the change is that a reviewer can see *why* the request jumped from step 1 to
   step 3, instead of wondering where a step went.
2. **Grey it out** — dimmed label, dashed connector, a "skipped" / "تم تخطّيها" chip. It is never
   a success and never a failure; it is "not applicable".
3. **Show the reason**, from `skipReasonAr` or `skipReasonEn` by the current locale — as a tooltip,
   a caption under the stage name, or an info icon. It is a full sentence, ready to display.
4. **Never offer an action on it.** No approve, no return, no reopen, no assignee. It has no
   department, so there is nobody to act.
5. **Progress counters** should use `applicableStages`, not `totalStages`, if you show "step x of
   y" — otherwise a request that skips a step looks stuck at "2 of 3" for ever. If you keep
   `totalStages`, nothing breaks; the count is just less meaningful.
6. **Department label:** `departmentNameEn/Ar` is null on a skipped stage. Show a dash or
   "—", not "undefined".

Suggested layout:

```
①  Tech Approval                     ⟨skipped⟩        ← dimmed, dashed line to ②
    تم تخطّيها — مقدّم الطلب مش تابع لأى partner…
②  Cost approval        Cost control  ⟨current⟩
```

---

## 4. Reopen

A finished request can be sent back to a review stage (`canReopen` / `reopenableStageIds` on the
workflow state, then `POST .../action` with `actionType: "reopen"`). This now **takes skipped
stages into account**:

- **`reopenableStageIds` never contains a skipped stage.** Render your stage picker from that
  array exactly as you do today and you are already correct — there is nothing to change.
- The **default target** (sending `toStageId: null`) picks the last adjustable stage *that applies
  to this request*, so it can never land on a skipped one.
- If a client sends a skipped stage explicitly, the API refuses:

  ```json
  { "code": "Workflow.StageNotApplicable",
    "description": "That stage was skipped for this request — the requester's partner is not routed to it and the stage has no default department — so there is nobody there to reopen it at." }
  ```

  Show the description as-is.

**Action required from you: none**, as long as your reopen picker is built from
`reopenableStageIds` and not from `stages[]`. If you build it from `stages[]`, filter out
`isSkipped === true`.

---

## 5. Return to an earlier stage

Same rule. `canReturn` is only true when there is an earlier stage that actually applies, and
returning to a skipped stage is refused with the same `Workflow.StageNotApplicable` code. If your
"return to…" picker is built from `stages[]`, filter out `isSkipped === true` (and, as before,
anything at or after the current sequence).

---

## 6. Activity log / timeline

A new `actionType` value appears in the activity list of all four request types:

| `actionType` | When | `toStageId` | `comments` |
|---|---|---|---|
| `StageSkipped` | Written alongside the approval that passed over the stage | the **skipped** stage | `"<stage name>: <reason EN> / <reason AR>"` |

Render it as a neutral/informational entry, not as an action somebody took — even though it
carries the engineer id of whoever approved the step before it. If your timeline switches on a
known list of action types, add this one; an unknown type should already fall through to a generic
row.

---

## 7. Admin — the workflow configuration screen

Only the workflow config screen is affected; the request screens are not.

**`POST /api/RequestWorkflow` and `PUT /api/RequestWorkflow`**

`stages[].departmentId` is now **`Guid?`**:

- `routingMode: "Fixed"` → **still required**.
- `routingMode: "ByRequesterPartner"` → **optional**. Leave it null to make the stage partner-only.

**`GET`** responses add one field per stage:

| Field | Type | Meaning |
|---|---|---|
| `isPartnerOnly` | `bool` | True when the stage has no department of its own. |

`departmentId` / `department` on a stage are null in that case, and `departmentHasNoMembers` is
always `false` for such a stage (it has no department to check).

**New validation errors to surface:**

Note there are **two shapes**. A per-field failure comes back as an ASP.NET validation problem
keyed by the field path:

```json
{ "status": 400,
  "title": "One or more validation errors occurred.",
  "errors": { "Workflow.Stages[0].DepartmentId": ["Each stage needs a department. Only a stage routed by the requester's partner may leave it empty."] } }
```

The cross-stage rules come back as a single coded error instead:

| Code | Message | When |
|---|---|---|
| `Workflow.DepartmentRequired` | "Stage N needs a department. Only a stage routed by the requester's partner may leave it empty…" | A `Fixed` stage with no department |
| `Workflow.AllStagesSkippable` | "Every stage in this workflow is partner-only, so a requester with no partner would have no stage at all…" | No stage has a department of its own |
| `Workflow.PartnerOnlyStageNeedsRoutes` | "Stage N has no department and no partner routed to it, so every request would skip it…" | Partner-only stage with an empty partner table |

UI suggestion: on a partner-routed stage, make the department field optional with a hint like
*"اسيبها فاضية عشان المرحلة دى تبقا للـ partners المحددين بس، وأى حد تانى يتخطاها"*, and warn
(client-side) when clearing it would leave no partner routes configured.

---

## 8. Appendix — two smaller API changes shipped at the same time

### 8.1 Item code per worker on a labor attendance sheet

`POST /api/LaborAttendance` and `PUT /api/LaborAttendance` — each entry of `records[]` accepts a
new **optional** field:

```json
{ "name": "محمد على", "itemCode": "BOQ-03-110", "jobTitle": "Mason",
  "attendanceStatus": "Present", "dailyRate": 350, "overtimeHours": 2 }
```

- Optional, up to **100 characters**. Omit it and the row behaves exactly as before.
- Returned as `itemCode` wherever a worker is read: `GET /{id}`, the public report, and the
  finance view's `laborRecords[]`.
- The line-item review screen's `code` field — previously always null for labor sheets — now
  carries it.
- Whitespace is trimmed; an empty string is stored as `null`.
- Over 100 characters → `400` with `LaborAttendance.ItemCodeTooLong`.

### 8.2 Long descriptions no longer fail

Creating an engineer request with a description longer than 500 characters used to return a
**500** with no usable message. The column was 500 while validation allowed 10,000.

- `descreption` now accepts up to **10,000 characters** on create **and** update (update used to
  cap at 1,000 — a description accepted on create could not be saved again on edit).
- Request **notes**, **activity comments** and **special-field values** are likewise no longer
  length-capped.
- `requestTitle` is still capped at **500** characters, but now returns a clean `400`
  (*"Title cannot exceed 500 characters"* / *"عنوان الطلب لا يمكن أن يتجاوز 500 حرف"*) instead of
  a 500.

If your form has a client-side character counter on the description, raise it to 10,000.

---

## 9. What did **not** change

- Every existing field, route, status and action behaves exactly as before.
- A workflow whose partner-routed stages still have a default department behaves exactly as
  before — no stage is ever skipped.
- `totalStages`, `currentSequence`, `canApprove`, `canReject`, `canRequestInfo`, `canAdjustItems`,
  `isDepartmentCorrection`, `canReopen`, `reopenableStageIds`: unchanged semantics.
- No new endpoint, no renamed field, no removed field.
