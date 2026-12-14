# Public request report — workflow state + item changes

**For the front-end (Angular) and mobile teams.**

`GET /api/EngineerRequest/public/{requestId}` now returns two things it did not return before:

| # | Addition | Where | What you do |
|---|---|---|---|
| 1 | `workflow` — the full review-stage state of the request | top level of the response, next to `creator` / `approver` | Render the stage trail on the printable report |
| 2 | Item **replacement** fields (`approvedValue` / `effectiveValue`, `approvedConstructionItem`, `isSubstituted`, `substitutionReason`) | inside `request.specialFieldItems[]` and `request.specialFieldListItems[]` | Print what the review approved, not only what was requested |

No request change. No new endpoint. Same URL, same auth posture (anonymous — the unguessable GUID is the access control). **Purely additive**: every field that was there before is still there, unchanged. A client that ignores the new fields keeps working exactly as today.

The quantity/exclusion review fields (`approvedQuantity`, `isExcluded`, `exclusionReason`, `effectiveQuantity`) were already in this response — they are listed below only so the whole item shape reads in one place.

---

## 1. `workflow`

Identical shape to what the authenticated `GET /api/EngineerRequest/{id}/workflow-state` returns, so if you already render a stepper anywhere, the same component works here.

```jsonc
{
  "request": { /* ... unchanged ... */ },
  "createdDate": "2026-12-14T19:41:11+02:00",
  "creator":  { "nameEn": "Ahmed Erfan",  "decision": "Created",  "signatureUrl": "https://..." },
  "approver": { "nameEn": "Ahmed Mostafa Abdel Hamid", "decision": "Rejected", "signatureUrl": "https://..." },

  "workflow": {
    "hasWorkflow": true,                 // false => this request runs no workflow; render as before
    "workflowId": "47cfff17-9ee5-445a-a1d2-75e43161fff1",
    "version": 4,
    "workflowNameEn": "Purchase cycle",
    "workflowNameAr": null,

    "currentStageId": "18012200-7985-4e31-b9f0-c73ed97db319",
    "currentSequence": 2,                // "2 of 2" in the header
    "totalStages": 2,

    // Where the request lands once the review stages are done — the department it was
    // originally addressed to. The stages are a gate in front of it, not a replacement.
    "destinationDepartmentId": "983c289d-5e58-456b-96fe-2fd9bb9c9cf0",
    "destinationDepartmentNameEn": "Purchasing",
    "destinationDepartmentNameAr": "مشتريات",

    "isComplete": false,                 // passed its final stage
    "isRejected": true,                  // turned down — terminal
    "isAwaitingInfo": false,             // sitting with the requester, waiting for missing info

    // Always false / null on this endpoint — see the note below.
    "canApprove": false,
    "canReject": false,
    "canReturn": false,
    "canRequestInfo": false,
    "canAdjustItems": false,
    "blockedReason": null,

    "stages": [
      {
        "stageId": "b4f0ede3-f4b2-4647-9534-5ed6fae89395",
        "sequence": 1,
        "nameEn": "Cost Approval",
        "nameAr": "موافقه الكوست",
        "departmentId": "c2f33926-9c6b-4a3c-9292-b094a91fc058",
        "departmentNameEn": "technical office ",
        "departmentNameAr": "مكتب فني",
        "statusId": "3b347bd9-70cf-481d-b32a-1f9ff09b0af4",
        "canAdjustItems": true,
        "isFinal": false,
        "state": "Approved",
        "actionedById": "e83bfe6c-d1f3-4ce9-9a7f-077795b3709e",
        "actionedByName": "Ibrahim Mostafa  / إبراهيم مصطفى إبراهيم محمد",
        "actionedAt": "2026-12-14T21:10:22.92+02:00",
        "comments": null
      },
      {
        "stageId": "18012200-7985-4e31-b9f0-c73ed97db319",
        "sequence": 2,
        "nameEn": "Qs review",
        "nameAr": "مرجعه كميات الشراء",
        "departmentId": "8155b3e7-f0c8-4fa7-a4b8-530b967c5108",
        "departmentNameEn": "QS-Survey",
        "departmentNameAr": "مساحه",
        "statusId": "3b347bd9-70cf-481d-b32a-1f9ff09b0af4",
        "canAdjustItems": true,
        "isFinal": true,
        "state": "Rejected",
        "actionedById": "a5bb1353-f370-42f8-8bdd-8eae089fd9cc",
        "actionedByName": "Ahmed Mostafa Abdel Hamid / أحمد مصطفى عبد الحميد",
        "actionedAt": "2026-12-14T21:15:56.18+02:00",
        "comments": "sdasdasd"
      }
    ]
  }
}
```

### `stages[].state` — the five values

| State | Meaning | Suggested rendering |
|---|---|---|
| `Approved` | Passed — someone approved it | green / filled, with `actionedByName` + `actionedAt` |
| `Current` | Where the request is sitting right now | highlighted, no signature yet |
| `Pending` | Not reached yet | grey / outline |
| `Returned` | Was approved once, then the request was sent back behind it | amber — the earlier approval no longer stands |
| `Rejected` | The request was turned down at this stage | red, with `comments` as the rejection reason |

### Rules you can rely on

- **`hasWorkflow: false`** — the request has no workflow (most older requests). `stages` is empty, `totalStages` is `0`. Hide the whole stage block and print the report as you do today from `request.status`.
- A **completed** workflow has `isComplete: true`, `currentStageId: null`, and `currentSequence == totalStages`, so a "3 of 3" header still reads correctly. Every stage reads `Approved`.
- A **rejected** request keeps its stage so you can show where it was turned down: `isRejected: true`, the stage in question reads `Rejected`, and its `comments` carries the reason the reviewer typed.
- `stages[].departmentNameEn/Ar` is the department this request **actually travels through**, already resolved — for a partner-routed stage it is the requester's partner department, not the fallback in the workflow definition. Print it as-is.
- `actionedByName` is `"English / Arabic"` in one string, matching the activity log on the same response.

### Why the `can*` flags are always false here

`canApprove`, `canReject`, `canReturn`, `canRequestInfo`, `canAdjustItems` and `blockedReason` answer *"what may the signed-in user do right now"*. This endpoint is **anonymous** — there is no signed-in user to grant anything to, and nobody acts on a request from a printed report. The backend forces them off deliberately so the report cannot imply a reader may approve something.

**Do not render action buttons from this response.** If you need the actionable state, call the authenticated `GET /api/EngineerRequest/{id}/workflow-state`, which still answers them per caller as before.

> Note: the front-end currently sends its `Authorization` header to this endpoint. That is harmless and still works, but it does **not** turn the flags on — the answer is the same for every reader, signed in or not. That is intentional: a printable report must not read differently depending on who opened the link.

---

## 2. Item changes on the report

A reviewer can now change the **item itself**, not only its quantity (this went in with the review endpoint change — see `ITEM_REPLACEMENT_AND_VISIBILITY_FIXES.md`). The public report now carries that decision, so the printed sheet shows what will actually be delivered.

The contract, everywhere: **what was submitted is never overwritten.** The review's decision sits beside it, and `effective*` is what downstream acts on.

### `request.specialFieldItems[]` — catalogue picker lines

```jsonc
{
  "id": "f1fb642e-...",
  "constructionItemId": "a1...",              // what was REQUESTED — never rewritten
  "constructionItem": { "itemCode": "LOW", "nameEn": "Insulation", "nameAr": "...", "units": [...] },

  "quantity": 3432,                            // as submitted
  "approvedQuantity": 333,                     // null = quantity not reviewed
  "isExcluded": false,
  "exclusionReason": null,
  "effectiveQuantity": 333,                    // approvedQuantity ?? quantity, and 0 once excluded

  // ── NEW: the material the review put in its place ──
  "isSubstituted": true,                       // shorthand for approvedConstructionItemId != null
  "approvedConstructionItemId": "b2...",
  "approvedConstructionItem": {                // fully populated — no second call needed
    "itemCode": "HIGH-2024", "nameEn": "Concrete work", "nameAr": "...", "units": [...]
  },
  "substitutionReason": "Requested grade unavailable; equivalent approved",
  "effectiveConstructionItemId": "b2..."       // approvedConstructionItemId ?? constructionItemId
}
```

### `request.specialFieldListItems[]` — list-group rows (one object per **cell**)

Rows are grouped by `rowIndex`; each cell is a separate object (`Item Code`, `Description`, `Unit Of Measure`, `Quantity`, …). A replacement rewrites the cells that changed.

```jsonc
[
  { "rowIndex": 0, "fieldName": "Item Code",       "value": "Ajd",
    "approvedValue": "AKN", "effectiveValue": "AKN", "isSubstituted": true,
    "substitutionReason": "asd" },

  { "rowIndex": 0, "fieldName": "Description",     "value": "ddd",
    "approvedValue": null,  "effectiveValue": "ddd", "isSubstituted": false,
    "substitutionReason": "asd" },

  { "rowIndex": 0, "fieldName": "Unit Of Measure", "value": "KG",
    "approvedValue": null,  "effectiveValue": "KG",  "isSubstituted": false,
    "substitutionReason": "asd" },

  { "rowIndex": 0, "fieldName": "Quantity",        "value": "222",
    "approvedValue": null,  "effectiveValue": "222", "isSubstituted": false,
    "approvedQuantity": 222, "effectiveQuantity": 222,
    "substitutionReason": "asd" }
]
```

Three things to get right here:

1. **`substitutionReason` is stamped on every cell of the row**, not only the changed one — exactly like `exclusionReason`. Group by `rowIndex` and show the reason **once** per row, or the report repeats it four times.
2. **`isSubstituted` is per cell**, not per row. In the example only `Item Code` changed, so only that cell is `true`. "Was this row replaced?" = *any* cell of the row has `isSubstituted: true`.
3. **The quantity lives in its own field.** A quantity cut shows up in `approvedQuantity` / `effectiveQuantity`; its `approvedValue` stays `null`. Do not expect a changed quantity to appear in `approvedValue`.

### What to print

| Use case | Read |
|---|---|
| "What will be delivered / ordered" (the body of the report) | `effectiveValue` and `effectiveQuantity`, and `approvedConstructionItem ?? constructionItem` |
| "What the requester asked for" (audit column, if you show one) | `value` / `quantity` / `constructionItem` |
| "What the review changed" | show `value → approvedValue` (or requested item → approved item) with the reason |

Suggested print treatment: strike through the original and show the approved value beside it, with the reason as a footnote per row. An excluded row stays on the sheet (visibly struck off) — it is **not** removed, by design, so the printed report matches what was submitted.

---

## 3. Checklist

**Front-end (Angular)**
- [ ] Add `workflow: RequestWorkflowStateDto` to the public-report response model (reuse the existing `workflow-state` interface if you have one).
- [ ] Render the stage trail on the printable report; hide it when `hasWorkflow === false`.
- [ ] Do not bind any button to the `can*` flags on this response.
- [ ] Print `effectiveValue` / `effectiveQuantity` / `approvedConstructionItem` as the operative values, with the original shown as the audit trail.
- [ ] Show `substitutionReason` once per `rowIndex`.

**Mobile**
- [ ] Same model additions if the app opens the public report. If it does not use this endpoint, **nothing to do** — all other endpoints are unchanged.

**Both**
- [ ] Nothing to un-deploy or migrate; the change is additive and already applied on UAT.

---

## 4. Verified on UAT

Run against `db_ac60b4_uatv2` through the real handler, anonymously (no token at all):

| Case | Result |
|---|---|
| `9f9d4983-62bc-44df-aa95-78bf5cf5ef0c` ("Test v4 akram patener", rejected at stage 2) | `hasWorkflow: true`, 2 stages, `Approved` → `Rejected`, item code `Ajd → AKN` carried through as `effectiveValue` |
| `466f5662-...` ("Test v1 no partener", in flight at stage 2) | `Approved` → `Current`, approved quantity `3432 → 333` on the report |
| Three completed workflows | `isComplete: true`, `currentStageId: null`, `2 of 2`, all stages `Approved` |
| Three requests with no workflow | `hasWorkflow: false`, empty `stages`, rest of the report unchanged |
| Unknown GUID | still `404 EngineerRequest.NotFound` |
| `can*` flags on every case above | all `false`, `blockedReason: null` |

The other three public report endpoints (`FinancialClearance`, `LaborAttendance`, `TransferRequest`) were **not** changed — tell us if you want the same `workflow` block on those and we will add it.
