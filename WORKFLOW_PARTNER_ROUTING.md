# Partner-based stage routing

A workflow stage can now send a request to a **different department depending on which
shareholder partner the requester belongs to**.

This document is for the Angular (admin) and mobile teams. The backend is done, migrated and
tested against UAT.

---

## 1. The requirement, in one picture

Egypt is run by three partner companies that share one set of functional departments — "Site
engineer" holds people from all three. The client wanted:

```
A request raised to department A  →  its workflow is: B, then C, then D

Stage B is set to "route by partner":
      an employee of partner 1  →  partner 1's department, only
      an employee of partner 2  →  partner 2's department, only
      an employee of partner 3  →  partner 3's department, only

C and D stay ordinary — or any of them can be set to route by partner too.
```

Two things to be clear about, because they shaped the design:

* **It is a fork, not a fan-out.** One request takes one path. It does not go to all three
  partners and wait for all of them.
* **Any stage can do it** — first, second, third. The other stages are unaffected.

---

## 2. Why a partner is a new thing and not a department

Egypt's 11 departments are *functional and shared* (Planning, Purchasing, Site engineer,
Finance, …). "Site engineer" contains people from every partner. So partner identity cannot be
read off the department tree — it has to be recorded **per employee**.

Hence: a new `Partner` entity that belongs to a branch, and a nullable `PartnerId` on the
engineer.

---

## 3. What's new in the API

### 3.1 Partners — `api/Partner`

| Method | Route | Auth | Notes |
|---|---|---|---|
| `POST` | `api/Partner` | SuperAdmin, IT | create |
| `PUT` | `api/Partner` | SuperAdmin, IT | update / retire (`isActive: false`) |
| `DELETE` | `api/Partner/{id}` | SuperAdmin, IT | **409** while in use — see below |
| `GET` | `api/Partner/branch/{branchId}` | any signed-in | full list, active first, with usage counts |
| `GET` | `api/Partner/dropdown/{branchId}` | any signed-in | **active only** — use this in pickers |
| `GET` | `api/Partner/{id}` | any signed-in | one partner |

`POST` body:

```json
{ "branchId": "...", "nameEn": "Alpha Contracting", "nameAr": "ألفا للمقاولات", "code": "ALFA" }
```

`PUT` body adds `id` and `isActive`.

Response (`GetPartnerDto`):

```json
{
  "id": "...",
  "branchId": "...", "branchNameEn": "Egypt", "branchNameAr": "مصر",
  "nameEn": "Alpha Contracting", "nameAr": "ألفا للمقاولات",
  "code": "ALFA",
  "isActive": true,
  "engineerCount": 24,
  "routedStageCount": 2
}
```

* `engineerCount` — how many employees belong to this partner. **Zero is worth a warning on the
  screen**: a partner with no employees has routes that can never fire.
* `routedStageCount` — how many *active* workflow stages have a destination configured for this
  partner. Non-zero means retiring it changes where live requests go.

**Codes** are optional and unique **within a branch**. The same code in a different branch is
fine.

**Delete vs retire.** `DELETE` returns `409` while any employee or any active workflow route still
points at the partner:

| code | meaning |
|---|---|
| `Partner.InUseByEngineers` | move the people to another partner first |
| `Partner.InUseByWorkflows` | remove those stage routes first |

The intended action in almost every case is **retire** (`PUT` with `isActive: false`): existing
employees and in-flight requests keep working, but it stops being offered in pickers.

### 3.2 The engineer form — one new field

`CreateEngineerDto` and `UpdateEngineerDto` both gained:

```json
"partnerId": "..."   // optional; null or omitted = no partner
```

`GetEngineerDto` returns `partnerId`, `partnerNameEn`, `partnerNameAr`.

Validated server-side: the partner must exist, be **active**, and be a shareholder in the **same
branch as the engineer's department**. Error codes `Partner.NotFound`, `Partner.Inactive`,
`Partner.NotInBranch`.

> ⚠️ **Worth a confirmation on the edit screen.** Changing an employee's partner also moves
> their **already-open** requests to the other partner's desk, because a partner-routed stage
> resolves the partner each time it is read. That is normally what is wanted, but it should not be
> a surprise.

### 3.3 Stage configuration — two new fields on each stage

`RequestWorkflowStageInputDto` (used by `POST` and `PUT api/RequestWorkflow`):

```json
{
  "sequence": 2,
  "departmentId": "...",        // STILL REQUIRED — it is the fallback, see §4
  "statusId": "...",
  "nameEn": "Partner review",
  "nameAr": "مراجعة الشريك",
  "canAdjustItems": false,
  "isFinal": false,

  "routingMode": "ByRequesterPartner",      // or "Fixed" (default if omitted)
  "partnerRoutes": [
    { "partnerId": "<partner 1>", "departmentId": "<partner 1's department>" },
    { "partnerId": "<partner 2>", "departmentId": "<partner 2's department>" },
    { "partnerId": "<partner 3>", "departmentId": "<partner 3's department>" }
  ]
}
```

`routingMode` is `"Fixed"` or `"ByRequesterPartner"`. Omit it and you get `"Fixed"` — which is
exactly today's behaviour, so **nothing you already send needs to change**.

`partnerRoutes` is read only when the mode is `ByRequesterPartner`, and **dropped** otherwise. If
the user switches a stage back to Fixed, its routes are deleted rather than kept dormant — so
switching it on again starts from an empty table, not from forgotten rows.

`GetRequestWorkflowStageDto` returns:

```json
{
  "routingMode": "ByRequesterPartner",
  "isPartnerRouted": true,
  "partnerRoutes": [
    {
      "id": "...",
      "partnerId": "...", "partnerNameEn": "Alpha", "partnerNameAr": "ألفا",
      "departmentId": "...", "departmentNameEn": "Cost control", "departmentNameAr": "..."
    }
  ]
}
```

`isPartnerRouted` is just `routingMode === "ByRequesterPartner"` — there so the template does not
have to compare strings.

### 3.4 Validation errors on save

| code | HTTP | meaning |
|---|---|---|
| `Workflow.InvalidRoutingMode` | 400 | `routingMode` is not one of the two values |
| `Workflow.DuplicatePartnerRoute` | 400 | the same partner appears twice on one stage |
| `Workflow.PartnerRequired` | 400 | a route with an empty `partnerId` |
| `Workflow.RouteDepartmentRequired` | 400 | a route with an empty `departmentId` |
| `Workflow.PartnerNotFound` | 404 | unknown partner |
| `Workflow.PartnerNotInBranch` | 400 | the partner is a shareholder in another branch |
| `Workflow.PartnerInactive` | 400 | the partner has been retired |
| `Workflow.RouteDepartmentNotFound` | 404 | unknown department |
| `Workflow.RouteDepartmentNotInBranch` | 400 | the department belongs to another branch |

**Deliberately *not* errors:**

* a partner-routed stage with **no routes at all**;
* routes for **only some** partners.

Both are legal, so an admin can configure one partner at a time without the workflow becoming
unsavable half-way through. The screen should **warn**; the API will not refuse. Each
unconfigured partner just falls back to the stage's own department.

---

## 4. The fallback — why `departmentId` is still required

`departmentId` stays mandatory on every stage, including a partner-routed one, where it becomes
the **fallback**. It is used when:

1. the requester has **no partner** (null `partnerId` — the normal state for a branch that is not
   run by partners), or
2. the requester's partner has **no route** configured for this stage.

This is what guarantees a request can never be stranded with nowhere to go because of
half-finished configuration. On the config screen, label it something like *"Default department —
used for employees with no partner"*.

---

## 5. What the mobile app sees

**Nothing new to send.** Partner routing is entirely server-side.

The one thing to know: in `GET api/RequestWorkflow/...` state and in the workflow stepper,
`stages[].departmentId` / `departmentNameEn` / `departmentNameAr` are the **resolved** department
for *this* request — so a partner-routed stage shows the requester's partner department, not the
fallback. Two engineers from different partners looking at the same workflow will correctly see
different department names on that stage. That is intended and needs no client change.

Approve / return / reject / missing-info all behave as before. Approving into a partner-routed
stage lands the request in the resolved department; returning to one goes back to the same
department it came from.

---

## 6. Who can act on a partner-routed stage

Exactly the same rule as any other stage, applied to the **resolved** department:

* an admin, always;
* that department's team lead;
* the engineer the request is assigned to;
* any member of that department when it has no team lead.

Verified on UAT: a request from partner 1 is actionable by partner 1's department and returns
*"This request is waiting on another department."* to partner 2's department, and vice versa.

---

## 7. Database changes

Additive only. Migration `20261211124757_AddPartnerBasedStageRouting`, already applied to UAT.

* `master.Partners` — new table (`nameEn`, `nameAr`, `Code`, `BranchId`, `IsActive`)
* `master.RequestWorkflowStagePartnerRoutes` — new table (stage → partner → department), unique on
  `(stage, partner)`
* `master.Engineers.PartnerId` — new nullable column, indexed
* `master.RequestWorkflowStages.RoutingMode` — new column, `NOT NULL DEFAULT 'Fixed'`

Every existing stage was backfilled to `'Fixed'`, so **behaviour before and after the migration is
identical** until someone configures a route.

---

## 8. Screens to build

1. **Partners** (admin → master data): list / create / edit / retire, scoped to a branch. Show
   `engineerCount` and `routedStageCount`; warn on zero employees.
2. **Engineer form**: a partner picker fed by `api/Partner/dropdown/{branchId}`, where `branchId`
   is the branch of the selected department. Optional field. Confirm on change (see §3.2).
3. **Stage configuration**: a "routing" toggle per stage — *Fixed department* / *By requester's
   partner*. When the second is chosen, show the branch's partners as rows with a department
   picker each, plus the existing department field relabelled as the fallback. Warn when some
   partners are left unmapped rather than blocking save.

---

## 9. The data work the client has to do

1. Create the three Egypt partners.
2. Set the partner on each of the ~77 engineers. Until this is done, every partner-routed stage
   uses its fallback department — i.e. nothing breaks, it just does not fork yet.
3. Edit the workflows that need it and turn routing on for the right stage.

Steps 1 and 2 can be done before step 3 with no effect on the live system.

---

## 10. Edge cases, and what the backend does

| situation | behaviour |
|---|---|
| requester has no partner | stage's fallback department |
| partner has no route on this stage | stage's fallback department |
| partner retired **while a request is mid-approval** | the request keeps its original route — resolution reads past the soft-delete filter on purpose |
| requester soft-deleted (left the company) mid-approval | the request keeps its original route, same reason |
| the employee is **moved to another partner** | open requests move to the new partner's desk (resolution is live) |
| workflow edited | a new version is created with its own copy of the routes; the old version's routes are untouched, so in-flight requests are unaffected |
| stage switched back to Fixed | its routes are deleted |
