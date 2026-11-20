# Request-Type Default Department — Integration Guide

## What this feature does

Per branch, an admin can configure a **default department** for a given request type
(e.g. `FinancialClearance` → "Cost control", `LaborAttendance` → some other department).

When an engineer opens a create-request page, the client calls a lookup endpoint for that
request type. If a default is configured, **pre-fill the department field with it** (the
engineer can still change it, unless your UX wants to lock it — that's a product decision,
not enforced by the API). If no default is configured, leave the department field for the
engineer to pick manually, exactly as today.

This is purely a **convenience pre-fill** — the API does not auto-apply a department server-side.
Whatever department value the client submits with the create-request call is what gets saved,
same as before this feature existed. Nothing about the existing create-request request/response
contracts has changed.

---

## Auth

All endpoints require a Bearer JWT (`Authorization: Bearer <token>`), same as the rest of the API.

- **Read endpoints** (`GET`): any authenticated user.
- **Write endpoints** (`POST` / `PUT` / `DELETE`): roles `SuperAdmin` or `IT` only. These are for
  the admin config page — not something the mobile app or a normal engineer-facing web page should call.

---

## Request type keys

Use exactly one of these strings (case-sensitive) as `requestType`:

| Key | Applies to |
|---|---|
| `FinancialClearance` | Financial Clearance requests |
| `LaborAttendance` | Labor Attendance requests |
| `EngineerRequest` | Normal / plain engineer requests |
| `InternalRequest` | Internal requests |

Sending any other string to the create/update config endpoints returns a validation error.

---

## 1. Lookup — call this when opening a create-request page

**This is the endpoint both mobile and web need for the actual feature.**

```
GET /api/RequestTypeDefaultDepartment/default/{branchId}/{requestType}
```

- `branchId` — the current user's/engineer's branch id (`Guid`).
- `requestType` — one of the keys above.

### Response `200 OK`

```json
{
  "hasDefault": true,
  "departmentId": "1714a979-41c7-4f8e-859a-f9e946c093e1",
  "departmentNameEn": "Cost control",
  "departmentNameAr": "اداره الكوست"
}
```

If nothing is configured for this branch/request-type combination:

```json
{
  "hasDefault": false,
  "departmentId": null,
  "departmentNameEn": null,
  "departmentNameAr": null
}
```

### Client handling

```
if hasDefault:
    preselect department dropdown = departmentId (show departmentNameEn/Ar per current locale)
    // engineer may still change it before submitting, unless your UX locks it
else:
    leave department dropdown empty, engineer must pick manually (existing behavior, unchanged)
```

No other change is required in the create-request submit call — keep sending `departmentId`
in the create-request body exactly as you do today.

---

## 2. Admin config endpoints (config management page only)

### Create a default

```
POST /api/RequestTypeDefaultDepartment
Authorization: Bearer <SuperAdmin or IT token>
Content-Type: application/json

{
  "branchId": "9966a2c6-ae49-4e76-af49-c898a5b33999",
  "requestType": "FinancialClearance",
  "departmentId": "1714a979-41c7-4f8e-859a-f9e946c093e1"
}
```

Response `200 OK` — the created config:

```json
{
  "id": "3f9a1c2e-....",
  "branchId": "9966a2c6-ae49-4e76-af49-c898a5b33999",
  "requestType": "FinancialClearance",
  "departmentId": "1714a979-41c7-4f8e-859a-f9e946c093e1",
  "departmentNameEn": "Cost control",
  "departmentNameAr": "اداره الكوست"
}
```

Fails (error response) if:
- `departmentId` doesn't exist, or belongs to a different branch than `branchId`.
- A default is **already configured** for this exact `branchId` + `requestType` (one default per
  branch per request type — update or delete the existing one instead of creating a duplicate).

### Update a default (change which department it points to)

```
PUT /api/RequestTypeDefaultDepartment
Authorization: Bearer <SuperAdmin or IT token>
Content-Type: application/json

{
  "id": "3f9a1c2e-....",
  "departmentId": "e03f70ab-9df1-49fa-b820-5f47c013eb79"
}
```

`branchId` and `requestType` cannot be changed on an existing config — delete and recreate if you
need to move a config to a different branch or request type.

### Delete a default

```
DELETE /api/RequestTypeDefaultDepartment/{id}
Authorization: Bearer <SuperAdmin or IT token>
```

### List all configured defaults for a branch (populates the admin config page)

```
GET /api/RequestTypeDefaultDepartment/{branchId}
```

Response `200 OK`:

```json
[
  {
    "id": "3f9a1c2e-....",
    "branchId": "9966a2c6-ae49-4e76-af49-c898a5b33999",
    "requestType": "FinancialClearance",
    "departmentId": "1714a979-41c7-4f8e-859a-f9e946c093e1",
    "departmentNameEn": "Cost control",
    "departmentNameAr": "اداره الكوست"
  },
  {
    "id": "a1b2c3d4-....",
    "branchId": "9966a2c6-ae49-4e76-af49-c898a5b33999",
    "requestType": "LaborAttendance",
    "departmentId": "e03f70ab-9df1-49fa-b820-5f47c013eb79",
    "departmentNameEn": "Operations",
    "departmentNameAr": "التشغيل"
  }
]
```

Use this to render the admin config page: one row per request type, each row lets the admin
pick/change/remove the department for that type, calling Create/Update/Delete above.

---

## Error responses

Standard `ProblemDetails`/validation error shape used across the rest of this API — same as any
other endpoint (`400` for validation errors, `404` for not-found, `409` for conflicts like a
duplicate branch+request-type config).

---

## Notes

- Departments are branch-scoped, so a default is always per-branch — there is no "global" default
  across branches.
- This feature does not change any existing create-request DTOs or endpoints. It only adds the
  lookup/admin endpoints above.
