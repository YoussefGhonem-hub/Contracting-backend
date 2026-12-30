# Internal request — special fields

**For the front-end (Angular) and mobile teams.**

An internal request can now carry the **special fields of the department it is raised to**. Before this, `POST /api/EngineerRequest/internal` had no special-field properties at all: there was nothing to send, and anything a department had configured was silently lost.

| Endpoint | Change |
|---|---|
| `POST /api/EngineerRequest/internal` | **Accepts** `SpecialFieldValues`, `SpecialFieldItems`, `SpecialFieldListItems` — identical shape to the site-engineer create. Saves them, and returns them in the create response. |
| `GET /api/EngineerRequest/internal` (list) | Now **returns** them. They were never included before, so rows came back with empty arrays. |
| `GET /api/EngineerRequest/{id}` | Already returned them — no change needed. |
| `GET /api/EngineerRequest/internal/my-branch/departments` | Each department now carries **`hasSpecialFields`**. |

No migration. No breaking change — all three collections are optional, and an internal request sent without them behaves exactly as today.

> Workflow and item review are **not** part of this change. Internal requests still run no workflow, so `POST /{id}/items/review` does not apply to them.

---

## 1. The flow

1. `GET /api/EngineerRequest/internal/my-branch/departments` → the user picks a department. Each entry now tells you whether to expect a form:

```jsonc
[
  { "id": "9a16f015-8a35-4f3c-8b82-eeb35af87851", "nameEn": "HR", "nameAr": "...", "hasSpecialFields": true  },
  { "id": "c2f33926-9c6b-4a3c-9292-b094a91fc058", "nameEn": "technical office ", "nameAr": "...", "hasSpecialFields": false }
]
```

2. When `hasSpecialFields` is `true`, fetch the definitions with the existing endpoint — it is generic and already works for any department:

```
GET /api/Department/{departmentId}/special-fields
```

```jsonc
[
  { "id": "…", "specialFieldId": "…", "name": "Job title for request Employee", "fieldType": "text",   "order": 1, "colSpan": 1, "listGroupKey": "mmm" },
  { "id": "…", "specialFieldId": "…", "name": "Experience Years",               "fieldType": "number", "order": 3, "colSpan": 1, "listGroupKey": "mmm" }
]
```

3. Render and submit — same rules you already use on the site-engineer request screen:
   - `listGroupKey` **set** → the field is one column of a repeatable table. All fields sharing a key form one row group → send as `SpecialFieldListItems`, one entry **per cell**, grouped by `RowIndex`.
   - `listGroupKey` **null/empty** → a single plain field → send as `SpecialFieldValues`.
   - `fieldType === "ConstructionItem"` → the catalogue picker → send as `SpecialFieldItems` (item id + quantity), or as a `SpecialFieldValues` entry whose `value` is the item GUID.

**All five departments configured today use list groups**, so in practice `SpecialFieldListItems` is the one you need:

| Branch | Department | Fields | Group |
|---|---|---|---|
| Egypt | HR | Job title for request Employee, For Which Project/Department, Experience Years, Job Description, Skills/Requirements | `mmm` |
| Egypt | Purchasing | Item Code, Description, Unit Of Measure, Quantity | `mat` |
| Egypt | Tendering | Item, Code In Quotation, Proposed Contractor | `m` |
| UAE | Procurment | Description, Quantity, Proposed contractor, Item Start date (+ Item Code, **not** a list field) | `m` |
| UAE | Purchasing | Item code, Description, unit of measure, Quantity | `B` |

## 2. Sending it

The endpoint is `multipart/form-data` (it takes attachments), so the collections go as **indexed form keys** — exactly as on the site-engineer create:

```
POST /api/EngineerRequest/internal
Content-Type: multipart/form-data

DepartmentId=9a16f015-8a35-4f3c-8b82-eeb35af87851
RequestTitle=Hire a site supervisor
Descreption=Two openings for the Ruya Bank project
AssignToEngineerId=                                  # optional — omit to route to the department

SpecialFieldListItems[0].DepartmentSpecialFieldId=<Job title field id>
SpecialFieldListItems[0].RowIndex=0
SpecialFieldListItems[0].value=Site Supervisor
SpecialFieldListItems[1].DepartmentSpecialFieldId=<Experience Years field id>
SpecialFieldListItems[1].RowIndex=0
SpecialFieldListItems[1].value=5
SpecialFieldListItems[2].DepartmentSpecialFieldId=<Job title field id>
SpecialFieldListItems[2].RowIndex=1
SpecialFieldListItems[2].value=QS Engineer
...

SpecialFieldValues[0].DepartmentSpecialFieldId=<plain field id>
SpecialFieldValues[0].value=Some answer

SpecialFieldItems[0].DepartmentSpecialFieldId=<picker field id>
SpecialFieldItems[0].ConstructionItemId=<catalogue item id>
SpecialFieldItems[0].Quantity=7

Attachments=<file>
```

In Angular, `FormData` with those exact key names; the index must be contiguous from 0.

## 3. What comes back

The create response, `GET /{id}` and the internal list all return the same three collections as on a normal engineer request:

```jsonc
{
  "requestType": "InternalRequest",
  "id": "91db1173-431f-46e5-a4f8-ec21e0422568",
  "department": { "nameEn": "HR" },
  "status": { "nameEn": "New" },

  "specialFieldListItems": [
    { "id": "…", "departmentSpecialFieldId": "…", "fieldName": "Job title for request Employee",
      "fieldType": "text", "rowIndex": 0, "order": 1, "listGroupKey": "mmm", "value": "Site Supervisor",
      "approvedQuantity": null, "isExcluded": false, "effectiveQuantity": null,
      "approvedValue": null, "effectiveValue": "Site Supervisor", "isSubstituted": false },
    { "…": "one object per cell, grouped by rowIndex" }
  ],
  "specialFieldValues": [
    { "id": "…", "departmentSpecialFieldId": "…", "fieldName": "…", "fieldType": "text", "value": "…", "order": 1, "colSpan": 1 }
  ],
  "specialFieldItems": [
    { "id": "…", "constructionItemId": "…", "quantity": 7, "effectiveQuantity": 7,
      "constructionItem": { "itemCode": "…", "nameEn": "Insulation", "units": [ … ] } }
  ]
}
```

Rows come back **unordered** in `specialFieldListItems` — sort by `rowIndex`, then `order`, before rendering the table.

The review fields (`approvedQuantity`, `isExcluded`, `approvedValue`, `effectiveValue`, …) are present because it is the same DTO as an engineer request. On an internal request they stay null/false — nothing reviews them today.

## 4. Errors

| HTTP | Code | When |
|---|---|---|
| 404 | `DepartmentSpecialField.NotFound` | A `DepartmentSpecialFieldId` does not exist |
| 400 | `DepartmentSpecialField.WrongDepartment` | A field belongs to a **different** department than `DepartmentId`. Re-read the fields after the user changes the department — do not keep rows from the previous one. |
| 400 | `SpecialField.NotList` | A field with no `listGroupKey` was sent inside `SpecialFieldListItems` |
| 404 | `ConstructionItem.NotFound` | A `ConstructionItemId` does not exist |
| 400 | `SpecialField.InvalidConstructionItem` | A picker field's `value` is not a GUID |
| 403 | `Auth.Forbidden` | Caller is not an Office Engineer / Team Lead / SuperAdmin (unchanged) |
| 400 | `Department.WrongBranch` | Selected department is outside the caller's branch (unchanged) |

Nothing is written when any of these fire — the whole submission is validated first, so a rejected request leaves no partial rows.

## 5. Verified on UAT

Run against `db_ac60b4_uatv2` through the real service, signed in as an Egypt Office Engineer, raising to **HR**:

| Case | Result |
|---|---|
| 2 rows × HR's 5 fields | saved; create response returned all 10 cells with `fieldName`, `fieldType`, `listGroupKey` |
| `GET /api/EngineerRequest/{id}` | 10 cells |
| `GET /api/EngineerRequest/internal` (list) | the request appears with its 10 cells — previously would have been `[]` |
| plain value + catalogue item line | saved and returned (`Insulation`, qty 7) |
| field of another department | `DepartmentSpecialField.WrongDepartment` |
| unknown field id | `DepartmentSpecialField.NotFound` |
| unknown catalogue item | `ConstructionItem.NotFound` |
| non-list field as a repeatable row (UAE Procurment "Item Code") | `SpecialField.NotList` |

All test requests were hard-deleted afterwards; UAT holds no leftover rows.

## 6. Start date, duration and end date

`POST /api/EngineerRequest/internal` accepts two more optional form keys:

| Key | Type | Notes |
|---|---|---|
| `startDate` | date | e.g. `2026-05-18` |
| `timeDuration` | int | calendar days, 1 to 3650 |

Send both or neither; anything else is a 400. **Do not send an end date**: the server calculates `endDate = startDate + timeDuration` (18 May + 5 days = 23 May) and returns `startDate`, `timeDuration` and `endDate` in the create response, the details and the internal list. To preview it on the form, use the same formula.

Status: the dates alone do not start the request. It stays New until it is assigned **and** its start day has arrived, then moves to In Progress automatically. An In Progress request becomes Delayed the day after `endDate`.

No migration: the columns already existed.

## 7. Checklist

**Front-end**
- [ ] Read `hasSpecialFields` on the department dropdown and load `GET /api/Department/{id}/special-fields` when true.
- [ ] Reuse the site-engineer special-field form; submit via the indexed `FormData` keys above.
- [ ] Clear collected rows when the user switches department (otherwise `DepartmentSpecialField.WrongDepartment`).
- [ ] Add start date and duration inputs, with a read-only calculated end date.
- [ ] Render the fields on the internal-request details and list screens; sort by `rowIndex` then `order`.

**Mobile**
- [ ] Same, if the app creates or lists internal requests.
