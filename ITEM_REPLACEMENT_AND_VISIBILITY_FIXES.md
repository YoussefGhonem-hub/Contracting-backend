# Item replacement in review + two visibility fixes

For the **front-end (Angular)** and **mobile** teams.

Three backend changes, shipped together. Only the first needs UI work; the other two are
behavioural fixes you should know about because they change what your existing screens show.

| # | Change | Do you need to do anything? |
|---|--------|------------------------------|
| 1 | A reviewer can replace an item, not only cut its quantity | **Yes** — new request and response fields |
| 2 | The "new request" push no longer goes to the whole department | **Mobile: check your deep link**; otherwise no |
| 3 | `GET /api/Engineer?departmentId=…` returns the right people | No — it just stops returning an empty list |

One migration: `20261214181250_AddReviewItemSubstitution`. Additive, nullable columns only — existing
rows are unaffected and every field below is `null` on data created before this change.

---

## 1. Replacing an item during review

### Why

A review stage could only **cut a quantity** or **strike a line off**. Reviewers also need to say
"not this material — order that one instead": a different item code, a different description, or a
different catalogue item.

### The rule that governs the shape of the API

**What the requester submitted is never overwritten.** The substitution is recorded *beside* it, the
same way `approvedQuantity` already sits beside `requestedQuantity`. So every line can now carry
three readings of the same thing, and your screen should show the first two side by side:

| reading | meaning |
|---------|---------|
| `value` / `itemCode` / `requestedQuantity` | what the site engineer asked for |
| `approvedValue` / `approvedItemCode` / `approvedQuantity` | what the reviewer put in its place (`null` = untouched) |
| `effectiveValue` / `effectiveItemCode` | **what everything downstream acts on** — purchase, goods receipt, the printed report |

> Render `effective*` wherever you are telling the user what will actually be ordered. Render
> `value` → `approvedValue` together wherever you are showing the reviewer's decision.

### Two kinds of line

The review screen already distinguishes these by `itemSource`. They are replaced differently:

- **`"SpecialFieldListItem"`** — a repeatable list row (Procurement materials lists, QS lists…).
  One row is several cells: Item Code, Description, Unit Of Measure, Quantity. You replace the
  material by **rewriting individual cells**.
- **`"SpecialFieldItem"`** — a catalogue/picker line with a real `constructionItemId`. You replace
  the material by **naming another catalogue item**.

---

### `POST /api/EngineerRequest/{requestId}/items/review`

Three new optional fields on each entry of `items`. Everything you send today keeps working
unchanged.

```jsonc
{
  "comments": "optional, one note for the whole review",
  "items": [
    {
      "itemId": "f1fb642e-2193-4ca8-957a-982058ca29c6",   // unchanged: the line's id
      "approvedQuantity": 333,                             // unchanged
      "isExcluded": false,                                 // unchanged
      "exclusionReason": null,                             // unchanged

      // ── NEW ──────────────────────────────────────────────────────────────
      // For a list row: rewrite individual cells. Only the cells you name change.
      "cells": [
        { "cellId": "fe8094ec-6d2b-426d-b65e-794fbddc7bae", "value": "HIGH-2024" },
        { "cellId": "261a6d9e-04c4-4176-8b4a-b4d8a581cfee", "value": "Replacement material" }
      ],

      // For a catalogue line: the item to order instead. Use this OR "cells", never both.
      "replacementConstructionItemId": null,

      // Required whenever the above actually changes something.
      "substitutionReason": "LOW is out of stock; HIGH-2024 is the approved equivalent"
    }
  ]
}
```

**`cellId` comes from `cells[].cellId`** in the review-context response — the same row you are
already rendering. `itemId` is still the quantity cell's id, exactly as before.

#### Clearing a substitution

Send the **original value** back (or `null` / an empty string) and the substitution is removed — the
submitted value stands again. No reason needed for this, because nothing is being changed.

```jsonc
{ "items": [{ "itemId": "f1fb642e-…",
              "cells": [{ "cellId": "fe8094ec-…", "value": "LOW" }] }] }
// → isSubstituted becomes false, effectiveItemCode goes back to "LOW"
```

The same applies to a catalogue line: send `replacementConstructionItemId` equal to the item already
on the line.

#### Errors

All of these come back the usual way — HTTP 400 for validation, 404 for not found, with the `code`
in the problem details. Surface the message; they are written to be shown.

| `code` | HTTP | When |
|--------|------|------|
| `Review.SubstitutionReasonRequired` | 400 | A replacement changes something and `substitutionReason` is empty |
| `Review.ExcludedAndSubstituted` | 400 | `isExcluded: true` sent together with `cells` or `replacementConstructionItemId` — contradictory, pick one |
| `Review.CellNotOnRow` | 400 | A `cellId` belongs to a different row than `itemId` |
| `Review.CellsNotApplicable` | 400 | `cells` sent for a catalogue line — use `replacementConstructionItemId` |
| `Review.ReplacementItemNotFound` | 404 | `replacementConstructionItemId` is not a known construction item |
| `Review.ReasonRequired` | 400 | *(existing)* exclusion without a reason |
| `Review.AboveRequested` | 400 | *(existing)* a review may cut, never inflate |
| `Review.NegativeQuantity` | 400 | *(existing)* |
| `Review.ItemNotFound` | 404 | *(existing)* the line is not on this request |
| `Review.NoItems` | 400 | *(existing)* empty `items` |

---

### `GET /api/EngineerRequest/{requestId}/items/review-context`

Returns `RequestItemReviewSummaryDto`. New fields marked **NEW**; nothing was removed or renamed.

```jsonc
{
  "itemCount": 1,
  "adjustedCount": 1,
  "excludedCount": 0,
  "substitutedCount": 1,                       // NEW — how many lines had the material replaced
  "items": [
    {
      "itemId": "f1fb642e-…",
      "itemSource": "SpecialFieldListItem",
      "listGroupKey": "mat",
      "rowIndex": 0,

      // what was asked for (unchanged)
      "itemCode": "LOW",
      "nameEn": "er dfdf",
      "unit": "fg",
      "requestedQuantity": 3432,

      // the review's quantity decision (unchanged)
      "approvedQuantity": 333,
      "effectiveQuantity": 333,
      "isExcluded": false,
      "exclusionReason": null,
      "adjustedByName": "Ahmed Mostafa / أحمد مصطفى",
      "adjustedAt": "2026-12-14T20:03:00+02:00",

      // ── NEW: the review's material decision ────────────────────────────
      "isSubstituted": true,
      "substitutionReason": "LOW is out of stock; HIGH-2024 is the approved equivalent",

      "approvedItemCode": "HIGH-2024",
      "approvedNameEn": "Replacement material",
      "approvedNameAr": "Replacement material",
      "approvedUnit": null,                    // this cell was not rewritten

      "effectiveItemCode": "HIGH-2024",
      "effectiveNameEn": "Replacement material",
      "effectiveNameAr": "Replacement material",
      "effectiveUnit": "fg",                   // falls back to what was submitted

      // catalogue lines only; null for list rows
      "approvedConstructionItemId": null,
      "effectiveConstructionItemId": null,

      "cells": [
        { "cellId": "fe8094ec-…", "fieldName": "Item Code",       "fieldType": "text",   "order": 1,
          "value": "LOW",      "approvedValue": "HIGH-2024",            "effectiveValue": "HIGH-2024",            "isQuantity": false },
        { "cellId": "261a6d9e-…", "fieldName": "Description",     "fieldType": "text",   "order": 2,
          "value": "er dfdf",  "approvedValue": "Replacement material", "effectiveValue": "Replacement material", "isQuantity": false },
        { "cellId": "6f12877d-…", "fieldName": "Unit Of Measure", "fieldType": "text",   "order": 3,
          "value": "fg",       "approvedValue": null,                   "effectiveValue": "fg",                   "isQuantity": false },
        { "cellId": "f1fb642e-…", "fieldName": "Quantity",        "fieldType": "number", "order": 4,
          "value": "3432",     "approvedValue": null,                   "effectiveValue": "3432",                 "isQuantity": true  }
      ]
    }
  ]
}
```

**Note on the quantity cell:** its `approvedValue` stays `null` even when the quantity was cut. The
quantity has its own field (`approvedQuantity` on the line) — `approvedValue` is only for the text
cells. Do not read a cut quantity out of `cells`.

For a **catalogue line** (`itemSource: "SpecialFieldItem"`) `cells` is empty and the material lives
in the `*ConstructionItemId` / `*NameEn` / `*ItemCode` fields instead:

```jsonc
{
  "itemId": "…", "itemSource": "SpecialFieldItem",
  "constructionItemId": "1cc2da2b-…", "nameEn": "Insulation",       // requested
  "approvedConstructionItemId": "8dd2cd46-…", "approvedNameEn": "Concrete work",
  "effectiveConstructionItemId": "8dd2cd46-…", "effectiveNameEn": "Concrete work",
  "isSubstituted": true, "substitutionReason": "original not available on site",
  "cells": []
}
```

### Suggested UI

- Show the replaced value struck through or with an arrow: `LOW → HIGH-2024`, and the reason beneath.
- A line badge driven by `isSubstituted`, next to the existing "quantity cut" / "excluded" badges.
- `substitutedCount` next to `excludedCount` in the review header.
- The reason field is **required** the moment the reviewer edits a code/description — validate
  client-side so they don't lose the edit to a 400.
- To pick a replacement for a catalogue line, use the existing construction-items list; send its id
  as `replacementConstructionItemId`.

### Where to get a catalogue item id

`GET /api/ConstructionItem` (already in use by the request-creation screen). Note that
`ConstructionItem` has **`itemCode`**, `nameEn`, `nameAr` — there is no `code` property.

---

## 2. The "new request" push no longer goes to the whole department

**Nothing to change in the API calls. Mobile: verify your notification deep link.**

### What was wrong

When a request arrived in a department, the push was sometimes sent to **every member** instead of
the team lead. Tapping it opened the request detail, which correctly refuses anyone but the lead, so
the member got `404 Engineer request not found.` — an error with no explanation.

Two causes, both fixed:

1. On creation, the team lead was looked up against the department the **requester picked**, but a
   workflow's first stage then moves the request into the **stage's** department. The "is there a
   lead?" answer came from the old department while the recipient list was built from the new one.
   A lead-less origin department therefore broadcast the push to everyone in the stage department.
2. The lead was detected only through the `EngineerDepartments` role and not through the legacy
   `Engineers.DepartmentId` + identity-role path that the visibility rules use. A department whose
   lead is recorded the legacy way looked lead-less to the notification code.

### The rule now, consistently

- Department **has a team lead** → only the lead is notified.
- Department has **no team lead** → every member is notified, so someone can pick the request up.
- Applies identically on request creation, on internal requests, and on every later workflow stage.

### What this means for you

- The bell/push list for an office engineer in a led department will be **shorter**. That is correct.
- A notification whose request is no longer openable can still exist from **before this fix** (or
  because the request has since been assigned to someone else). Handle the `404` gracefully: show
  "this request is no longer available to you" rather than a raw error toast.

---

## 3. `GET /api/Engineer?departmentId=…` returns the right people

**Nothing to change. It simply stops returning an empty list.**

Department membership is stored in two places: the `EngineerDepartments` join table (current, and
the one that carries the per-department role) and the legacy `Engineers.DepartmentId` column. Both
the list and the dropdown matched **only** the legacy column, so a department whose members joined
through the join table came back **completely empty** — the assignment picker had nobody to offer,
even though assigning those people worked fine.

Fixed on both endpoints; they now match either source:

- `GET /api/Engineer?departmentId={id}&PageIndex=1&PageSize=20`
- `GET /api/Engineer/dropdown/{departmentId}`

Example — UAE / Cost control returned `0` engineers before and now returns its two real members.
Departments that were already correct are unchanged.

---

## Checklist

- [ ] Front-end: send `cells` / `replacementConstructionItemId` + `substitutionReason` from the review screen
- [ ] Front-end: render `value → approvedValue` and use `effective*` for "what will be ordered"
- [ ] Front-end: require the reason client-side when a code/description is edited
- [ ] Front-end: handle the five review error codes above
- [ ] Both: show `isSubstituted` / `substitutedCount` badges
- [ ] Mobile: handle a `404` from a notification deep link as "no longer available to you"
- [ ] Both: nothing to do for the engineer-list fix — re-test any screen that looked empty
