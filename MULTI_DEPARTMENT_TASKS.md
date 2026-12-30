# Multi-Department Tasks — Frontend & Mobile Changes

**Status:** backend implemented and merged-ready. Web and mobile changes below are still **TODO**.
**Backend branch:** `Ikram-CommentV1`
**Audience:** Angular web developers (`sole_agent`) and mobile developers.

> **Update:** the "one role everywhere" rule below (§1.2, §2, §3.3, §5.8, §6.7, §7) has been replaced. A
> user can hold a different role in each department once `AppSettings:AllowMixedDepartmentRoles` is on.
> See `DEPARTMENT_ROLES_PER_DEPARTMENT.md`. The rest of this document still applies.

---

## 1. What the client asked for

Two requirements, one feature:

1. **No more department switching to find your work.** A user who belongs to several
   departments currently has to switch their active department to see the tasks waiting
   for them in that department. The client does not want that: **show every task assigned
   to the user, from all of their departments, in one list.** Each row must say which
   department it belongs to, so the user understands what the request is about.

2. **One role everywhere** *(replaced, see the note above)*. *"A user must have the same role across all departments: either
   Team Leader or Employee."* A user can no longer be Team Leader in one department and an
   employee in another.

The two endpoints involved are the ones the apps already use:

| Purpose | Endpoint |
|---|---|
| Unified task feed | `GET /api/EngineerRequest/appliedOrCreatedReqeust` |
| Tasks for one status | `GET /api/EngineerRequest/byStatus` |

---

## 2. Role vocabulary

The backend role names have not changed. Map the client's wording like this:

| Client term | Backend role name |
|---|---|
| Team Leader | `Teamlead-engineer` |
| Employee | `Office-engineer` **or** `Site-engineer` |

The rule enforced is: **every department row for one user must carry the same role id.**
Whether that role is Team Leader or an employee role is up to the admin.

---

## 3. Backend changes (already done)

### 3.1 The feeds now span every department

Visibility is resolved from **all** of the user's `EngineerDepartments` rows, not from the
`departmentId` claim on the token. Nothing in the two feeds depends on the active
department any more.

Per-department rules (unchanged, but now applied per department instead of per user):

- Department where the user is **Team Leader** → they see everything in that department.
- Department where the user is a **member and the department has a Team Leader** → they see
  only requests assigned to them.
- Department where the user is a **member and the department has no Team Leader** → they see
  unassigned requests plus their own.
- **Always, in any department:** requests assigned to them or created by them.

> Previously a user who led department A and was a member of department B saw only
> department A plus their own requests — department B's unassigned work was dropped.
> That is fixed. With the uniform-role rule this mix should not occur any more, but legacy
> data still behaves correctly.

### 3.2 `switch-department` no longer changes what you can see

`POST /api/Auth/switch-department/{departmentId}` still exists and still returns a new
token pair. It now only changes the **context used when creating things** — default
department, branch, currency. It does **not** change the user's role (which is the same in
every department) and it does **not** change the task feeds.

Keep the endpoint for the "create request in department X" flows. **Stop using it as a way
to see other departments' tasks.**

### 3.3 Admin validation: one role across all departments

`POST /api/Engineer` and `PUT /api/Engineer` now reject inconsistent role assignments.
New `400` validation errors (ErrorOr → ProblemDetails, same shape as the existing
`Department.ManagerExists` error):

| Code | When | Message |
|---|---|---|
| `Engineer.MixedDepartmentRoles` | `departmentRoles` contains more than one distinct `roleId` | `A user must have the same role in every department. Conflicting roles were assigned: {names}.` |
| `Engineer.DuplicateDepartment` | the same `departmentId` appears twice | `The same department is listed more than once for this user.` |
| `Engineer.InvalidDepartmentRole` | the role is not one of `Teamlead-engineer` / `Site-engineer` / `Office-engineer` | `'{role}' cannot be assigned to a department. Use Teamlead-engineer or Site-engineer or Office-engineer.` |
| `Engineer.RoleNotFound` | the `roleId` does not exist | `The selected department role does not exist.` |
| `Engineer.RoleMismatch` | the top-level `roles[]` contains a *different* department role than `departmentRoles[].roleId` | `The user's role '{a}' does not match the role assigned to their departments ('{b}'). Both must be the same.` |

Note on `Engineer.RoleMismatch`: the request body carries the role twice — once as
`roles: [guid]` (identity-level) and once per department in `departmentRoles[]`. These must
now agree. Non-department roles in `roles[]` (`Admin`, `Accounts`, `IT`, …) are ignored by
this check and can still be combined with a department role.

---

## 4. New and changed API contract

All JSON is camelCase.

### 4.1 `GET /api/EngineerRequest/my-departments` — **NEW**

Every department the signed-in user belongs to, with the role they hold. Use it to build a
department filter over the feed.

```http
GET /api/EngineerRequest/my-departments
Authorization: Bearer <token>
```

```json
[
  {
    "departmentId": "3f2a…",
    "nameEn": "Procurement",
    "nameAr": "المشتريات",
    "branchId": "9c1b…",
    "branchNameEn": "Riyadh",
    "branchNameAr": "الرياض",
    "myRole": "Office-engineer",
    "isTeamLead": false,
    "hasTeamLead": true
  },
  {
    "departmentId": "7b4e…",
    "nameEn": "Design",
    "nameAr": "التصميم",
    "branchId": "9c1b…",
    "branchNameEn": "Riyadh",
    "branchNameAr": "الرياض",
    "myRole": "Office-engineer",
    "isTeamLead": false,
    "hasTeamLead": false
  }
]
```

Returns `[]` for users with no department (including admins, who have no `Engineer` record).

### 4.2 New query parameters on both feeds

Added to `GET /api/EngineerRequest/appliedOrCreatedReqeust` **and**
`GET /api/EngineerRequest/byStatus`. All optional; omitting them keeps today's behaviour.

| Param | Type | Notes |
|---|---|---|
| `DepartmentIds` | repeated guid | Narrow to several departments at once: `?DepartmentIds=a&DepartmentIds=b`. Empty = all departments the user belongs to. |
| `Scope` | string | `All` (default) · `AssignedToMe` · `CreatedByMe` · `AssignedToOrCreatedByMe` · `MyTeam`. Invalid values return `400`. |

`byStatus` additionally gained the filters `appliedOrCreatedReqeust` already had, so the two
endpoints now take the same set: `DepartmentId`, `BranchId`, `ProjectId`, `AssignToId`,
`RequestType`.

`Scope` and `DepartmentIds` only **narrow** what the user can already see — they can never
widen access.

### 4.3 New fields on every request row

Added to `GetUnifiedRequestDto`, so they appear in the `items[]` of **both** feeds, for
**all** request types (`EngineerRequest`, `InternalRequest`, `TransferRequest`,
`LaborAttendance`, `FinancialClearance`).

```json
{
  "id": "…",
  "requestType": "EngineerRequest",
  "requestTitle": "Cement order",

  "departmentId": "3f2a…",
  "departmentNameEn": "Procurement",
  "departmentNameAr": "المشتريات",
  "branchId": "9c1b…",
  "branchNameEn": "Riyadh",
  "branchNameAr": "الرياض",

  "isAssignedToMe": true,
  "isCreatedByMe": false,
  "isMyDepartment": true,
  "myRoleInDepartment": "Office-engineer",
  "visibilityReason": "AssignedToMe"
}
```

| Field | Meaning |
|---|---|
| `departmentNameEn` / `departmentNameAr` | Flattened department name. Use these for the row label — the nested `department` object is only partly filled for some request types. |
| `branchId`, `branchNameEn`, `branchNameAr` | Branch of that department. |
| `isAssignedToMe` | Assigned to the user (covers `assignedToId` and, for labor attendance, `supervisorId`). |
| `isCreatedByMe` | The user created it. |
| `isMyDepartment` | The request's department is one the user belongs to. |
| `myRoleInDepartment` | Role the user holds in that department. `null` when they are not a member (admins). |
| `isRaisedByMyTeam` | **New.** Raised by someone in a department the caller leads — see §4.6. |
| `raisedByTeamMemberName` | **New.** Who on the team raised it, when `isRaisedByMyTeam` is true. |
| `visibilityReason` | Why this row is in the feed: `AssignedToMe` · `CreatedByMe` · `TeamLeadOfDepartment` · `RaisedByMyTeam` · `DepartmentMember` · `Administrator`. |

`department.branchId` / `department.branch` are now also filled in on the nested object, so
either shape works.

### 4.4 New fields on the `byStatus` response envelope

```json
{
  "items": [ … ],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 37,

  "engineerRequestCount": 30,
  "transferCount": 4,
  "laborCount": 2,
  "financialClearanceCount": 1,

  "assignedToMeCount": 12,
  "createdByMeCount": 5,

  "departmentSummaries": [
    {
      "departmentId": "3f2a…",
      "departmentNameEn": "Procurement",
      "departmentNameAr": "المشتريات",
      "branchId": "9c1b…",
      "branchNameEn": "Riyadh",
      "branchNameAr": "الرياض",
      "myRoleInDepartment": "Office-engineer",
      "isMyDepartment": true,
      "count": 24,
      "assignedToMeCount": 9,
      "createdByMeCount": 3
    }
  ]
}
```

`departmentSummaries` counts cover the **whole result set**, not just the current page —
render them as department chips/tabs. An entry with `departmentId: null` is possible
(requests with no department, e.g. a transfer request whose creator has no department);
label it "No department" or hide it.

**Behaviour change to be aware of:** `engineerRequestCount` / `transferCount` /
`laborCount` / `financialClearanceCount` are now counted **after** `RequestType`,
`DepartmentIds` and `Scope` are applied, so the summary always matches `items`. With none of
those params passed, the numbers are the same as before.

---

### 4.6 Team Leaders now see their own team's requests

**This fixes a real gap, confirmed against UAT data.** A request's `departmentId` is the department
it was raised **to**, not the one it came **from**. For most team leads the two coincide, so their
department's work lands in their queue naturally. **For a Site team lead it never does** — their
site engineers raise requests to Procurement, Finance and so on, so the lead could not see any of
their own team's work.

The numbers before the fix, on UAT:

| | |
|---|---|
| requests raised by site engineers | 199 |
| ... that landed in the raiser's own department | **0** |
| team leads who could not see some of their own team's requests | 2 of 11 |
| team-member requests hidden from their lead | **37** |

One lead (Operations, 5 members) had **36 of his team's 37 requests invisible to him**.

The team-lead visibility rule now also matches on the raiser:

> request is in a department I lead · **OR raised by a member of a department I lead** · OR
> assigned to me · OR created by me

Applied consistently to purchase requests, financial claims, labor attendance and the status
counts, so badge numbers and the lists they open agree. A lead who leads no department is
unaffected, and so is every non-lead.

**Two consequences for the clients:**

1. A team lead's feed, calendar and counts will now include requests **sitting inside other
   departments** — with their notes and activity history. That is the intent, but it is more than
   they used to see.
2. `Scope=MyTeam` returns only those rows, so the UI can offer a **"My team"** tab or filter
   alongside "Assigned to me". Each row carries `isRaisedByMyTeam` and
   `raisedByTeamMemberName`, and `visibilityReason: "RaisedByMyTeam"` is what explains a row whose
   department is not one of the lead's own.

**Schedules are the same fix.** There is no separate schedule or availability entity in this
system — the calendar is built from the `startDate` / `endDate` on requests (237 of 285 carry
them). So schedule visibility *is* request visibility: the calendar page now shows a team lead
their team members' scheduled work for free, with no extra endpoint.

### 4.7 Internal requests can be routed to a department

`AssignToEngineerId` on `POST /api/EngineerRequest/internal` is now **optional** (`Guid?`).

| Sent | Behaviour |
|---|---|
| An engineer id | Unchanged — validated to be a member of the chosen department, assigned to them, they are notified |
| `null` or `Guid.Empty` | Routed to the department: the request arrives **unassigned**, the department's Team Leader is notified and either handles it or delegates it with the existing assign / reassign actions. With no team lead, every member of the department is notified |

Nothing else changed: the engine already supported unassigned department work — an unassigned
request in a department with a lead is visible to that lead, who can assign it. This field being
mandatory was the only thing forcing a named person onto internal requests.

`Guid.Empty` is treated as "omitted" deliberately, so an existing client that sends an empty Guid
gets department-level routing instead of a validation error.

---

## 5. Web changes required (`sole_agent`)

### 5.1 Stop locking the department filter to the token — **the main fix**

Three components read `departmentId` out of the JWT and force it onto the feed request.
That is exactly what makes a multi-department user switch department to find their work.

| File | What to change |
|---|---|
| [tasks-list.component.ts:215-241](../sole_agent/src/app/features/tasks/tasks-list/tasks-list.component.ts#L215-L241) | In `applyRoleBasedFilterDefaults()`, drop `lockedDepartmentId = tokenDepartmentId` for both the Team Lead and the Office Engineer branch. Leave `selectedFilterDepartmentId` as `null` so the feed returns all departments. |
| [tasks-calendar-page.component.ts:163-198](../sole_agent/src/app/features/tasks/tasks-calendar-page/tasks-calendar-page.component.ts#L163-L198) | Same: remove the two `lockedDepartmentId = tokenDepartmentId` assignments. |
| [archived-requests.component.ts:88-120](../sole_agent/src/app/features/tasks/archived-requests/archived-requests.component.ts#L88-L120) | Stop patching + `disable()`-ing the `departmentId` control from the token. Populate the dropdown from `my-departments` and leave it enabled with an "All departments" option. |

Keep `lockedBranchId` as it is — branch scoping is unrelated to this change.

### 5.2 Department filter from `my-departments`

- Add `getMyDepartments()` to [task.service.ts](../sole_agent/src/app/features/tasks/services/task.service.ts)
  calling `GET /api/EngineerRequest/my-departments`.
- Use it to fill the department dropdown on the task list, calendar and archived pages, with
  **"All departments" selected by default**.
- Hide the control entirely when the user has only one department — nothing to choose.

### 5.3 Pass the new params

In `task.service.ts` `getTasks(...)`, add `departmentIds?: string[]` and `scope?: string` to
the `filters` object and append them:

```ts
if (filters?.departmentIds?.length) {
  filters.departmentIds.forEach(id => { params = params.append('DepartmentIds', id); });
}
if (filters?.scope) {
  params = params.set('Scope', filters.scope);
}
```

Note `params.append` (repeatable), not `params.set`.

### 5.4 Show the department on each row

Every task row/card must display which department the request belongs to. Use
`departmentNameEn` / `departmentNameAr` (per the active language), with
`branchNameEn` / `branchNameAr` as a secondary line when the user spans more than one branch.

Add the new fields to the `Task` interface in
[task.model.ts](../sole_agent/src/app/features/tasks/models/task.model.ts) (around the
existing `departmentId` at line 45).

### 5.5 Explain why a row is there

Render a small badge from `visibilityReason`, and add translation keys for the five values:

| `visibilityReason` | Suggested label (EN) | Suggested label (AR) |
|---|---|---|
| `AssignedToMe` | Assigned to me | مُسند إليّ |
| `CreatedByMe` | Created by me | أنشأته |
| `TeamLeadOfDepartment` | My department | قسمي |
| `DepartmentMember` | Department request | طلب القسم |
| `Administrator` | All requests | كل الطلبات |

A simpler option that covers the client's intent: show the badge only when
`isAssignedToMe` is true.

### 5.5b "My team" filter for Team Leaders (§4.6)

- Add a **"My team"** tab or toggle next to "Assigned to me", sending `Scope=MyTeam`. Show it only
  when the signed-in user leads a department — `GET /api/EngineerRequest/my-departments` returns
  `isTeamLead: true` for at least one entry.
- On a row where `isRaisedByMyTeam` is true, show `raisedByTeamMemberName` ("raised by Ahmed Ali")
  next to the department name. Without it, a lead sees a request in Procurement with no clue why
  it is on their list.
- The **calendar page** needs no new call — the same feed now returns the team's scheduled work.
  Worth colouring or badging the team's rows differently from the lead's own so the two are
  distinguishable at a glance.
- Expect a team lead's task counts to go up after this ships. That is the fix, not a bug.

### 5.5c Internal request form: assign to a department (§4.7)

[internal-request-form.component.ts](../sole_agent/src/app/features/tasks/internal-request/internal-request-form.component.ts)
currently requires an engineer (`Validators.required` on the engineer control, line ~109).

- Make the engineer control **optional**, and add a choice above it — "Assign to the whole
  department" vs "Assign to a specific person". Picking the department option clears and disables
  the engineer select.
- Submit with `AssignToEngineerId` omitted for department-level. Do **not** send `Guid.Empty`
  explicitly; omitting the field is clearer, though both work.
- Tell the user what happens: *"The department's Team Leader will receive this and assign it."*
- Task rows and details must handle `assignedTo: null` on an internal request — today every
  internal request has an assignee, so any code assuming it is present needs a null check.

### 5.6 "My tasks" quick filter

With `Scope=AssignedToMe` there is now a cheap way to give the user exactly what the client
described — every task assigned to them, across all departments, with no switching. Add it
as a toggle or a tab next to the status filters, and use `assignedToMeCount` from the
`byStatus` envelope for its badge.

### 5.7 Department chips on the status view

Wherever `byStatus` drives the UI, use `departmentSummaries` to render per-department
counts, and on click send `DepartmentIds=<that id>`.

### 5.8 Engineer dialog: enforce one role for all departments

> Replaced: the dialog must accept a role per department. See `DEPARTMENT_ROLES_PER_DEPARTMENT.md`.

[engineer-dialog.component.ts](../sole_agent/src/app/features/lookups/engineers/engineer-dialog/engineer-dialog.component.ts)
currently lets the admin pick a role **per department row**
(`departmentRoles: FormArray` of `{ departmentId, roleId }`, validator at line 665).
The backend now rejects mixed roles, so the form must not allow them.

Recommended UI change:

1. Move the role out of the repeating rows: **one role select for the whole user**, then a
   repeating list of departments only.
2. On submit, expand it back into the existing payload shape — the API contract has not
   changed:
   ```ts
   departmentRoles: selectedDepartmentIds.map(departmentId => ({ departmentId, roleId: selectedRoleId })),
   roles: [selectedRoleId]   // must be the same role id
   ```
3. Keep `roles[]` and `departmentRoles[].roleId` in sync, or the backend returns
   `Engineer.RoleMismatch`.

If you prefer the smaller change, keep the per-row role select but extend
`departmentRolesValidator` (line 665) with a `mixedRoles` check — every row's `roleId` must
match the first row's — and add an `engineer_validation_department_role_mixed` translation
key. Either way, surface the backend error message when a `400` comes back.

Also update the `departmentRoles` type in
[labor-attendance.model.ts:86](../sole_agent/src/app/features/labor-attendance/models/labor-attendance.model.ts#L86)
if it is used for this payload.

### 5.9 Department switcher

Keep [auth.service.ts `switchDepartment()`](../sole_agent/src/app/auth/services/auth.service.ts#L421)
for the create-request flows, but reword the UI: it now sets the department a new request
defaults to, not what the user can see. If the switcher exists purely so users can find
their tasks, remove it from the tasks area once 5.1–5.3 are in.

---

## 6. Mobile changes required

Same work, same order of priority:

1. **Remove any department filter derived from the `departmentId` JWT claim** when calling
   `appliedOrCreatedReqeust` or `byStatus`. Send no department and the feed covers every
   department the user belongs to.
2. **Remove "switch department to see other tasks"** from the UI. If a switcher is needed
   for creating requests, label it as such.
3. **Call `GET /api/EngineerRequest/my-departments`** on login (or when the tasks screen
   opens) and cache it. Use it for a department filter chip row, defaulting to "All".
4. **Show the department on every task card** from `departmentNameEn` / `departmentNameAr`,
   plus the branch name when the user spans more than one branch. This is the part that
   makes a mixed feed readable.
5. **Add the "Assigned to me" filter** using `Scope=AssignedToMe`, and show
   `assignedToMeCount` as its badge.
6. **Parse the new row fields** into the task model: `departmentNameEn`, `departmentNameAr`,
   `branchId`, `branchNameEn`, `branchNameAr`, `isAssignedToMe`, `isCreatedByMe`,
   `isMyDepartment`, `myRoleInDepartment`, `visibilityReason`. All are additive and nullable;
   old clients keep working untouched.
7. **Role display:** *(replaced)* the role belongs to the department. See
   `DEPARTMENT_ROLES_PER_DEPARTMENT.md`.
8. **Team Leaders (§4.6):** add a "My team" filter using `Scope=MyTeam`, and on rows where
   `isRaisedByMyTeam` is true show `raisedByTeamMemberName`. The task calendar picks up the team's
   scheduled work automatically — no new call.
9. **Internal requests (§4.7):** make the assignee optional on the create form and add an "assign
   to the whole department" option. Handle `assignedTo: null` on internal request rows and details.
8. If the app keeps a push-notification or badge count per department, switch it to the
   totals from `byStatus` (`assignedToMeCount`) so it no longer depends on the active
   department.

---

## 7. Existing data — run this before release

The uniform-role rule is enforced on **new** saves only. Existing users may already have
mixed roles. Find them:

```sql
SELECT  ed.EngineerId,
        e.nameEn,
        COUNT(DISTINCT ed.RoleId)               AS DistinctRoles,
        STRING_AGG(r.Name, ', ')                AS Roles
FROM        master.EngineerDepartments ed
JOIN        master.Engineers           e ON e.Id      = ed.EngineerId
LEFT JOIN   security.Roles             r ON r.Id      = ed.RoleId
GROUP BY ed.EngineerId, e.nameEn
HAVING COUNT(DISTINCT ed.RoleId) > 1;
```

Schemas as configured in this project: `master.EngineerDepartments`, `master.Engineers`,
`security.Roles`.

Each row returned has to be fixed by an admin (pick one role for the user) before they can
be saved again, because the update will otherwise be rejected with
`Engineer.MixedDepartmentRoles`. The feeds already handle these users correctly in the
meantime — they simply see both their lead-department and their member-department work.

---

## 8. Test checklist

Set up a user who is in **two departments with the same role**, with tasks in both.

- [ ] Log in, open the task list without touching any filter → tasks from **both**
      departments appear.
- [ ] Each row shows its department name.
- [ ] No department switch is needed at any point to reach a task.
- [ ] Switching department (if the control is still there) does **not** change the list.
- [ ] `Scope=AssignedToMe` returns only the user's own assigned tasks, from both departments.
- [ ] `DepartmentIds=<one dept>` narrows to that department; counts in
      `departmentSummaries` match the rows.
- [ ] `byStatus`: `assignedToMeCount` and `departmentSummaries[].count` add up to
      `totalCount`.
- [ ] Repeat as a **Team Leader** of two departments → sees everything in both.
- [ ] Repeat with the legacy mix (Team Leader in A, employee in B) → sees everything in A
      **and** their own work plus unassigned work in B.
- [ ] Admin / SuperAdmin still see all requests, with department labels filled in.
- [ ] Engineer dialog, while the setting is off: two departments with **different** roles → blocked with a clear
      message (client-side, and the backend message if it slips through).
- [ ] Engineer dialog: two departments with the **same** role → saves.
- [ ] The same department twice → blocked.
- [ ] Mobile: all of the above on the task list and task detail screens.

Team Leader visibility (§4.6) — use a **Site** team lead whose engineers raise requests to other
departments:

- [ ] The lead's feed now contains requests their team raised to **other** departments.
- [ ] Those rows carry `isRaisedByMyTeam: true`, `raisedByTeamMemberName`, and
      `visibilityReason: "RaisedByMyTeam"`.
- [ ] `Scope=MyTeam` returns exactly those rows and nothing else.
- [ ] The lead's **calendar** shows their team members' scheduled (start/end dated) work.
- [ ] Status counts match the lists they open.
- [ ] A non-lead engineer sees no change at all.
- [ ] A lead who leads no department sees no change, and `Scope=MyTeam` returns empty for them.

Internal requests (§4.7):

- [ ] Creating one with no assignee succeeds and the request is unassigned.
- [ ] The target department's Team Leader is notified; with no lead, all members are.
- [ ] The Team Leader can assign it to a member with the existing assign / reassign.
- [ ] Creating one with a named assignee still works exactly as before.
- [ ] A named assignee who is not in the chosen department is still rejected.

---

## 9. Backend files changed (for review)

| File | Change |
|---|---|
| `src/Contracting.Infrustructure/Features/business/EngineerRequestService.cs` | Per-department visibility for engineer requests, labor attendance, financial clearances and the status counts; team-lead visibility of their own team's requests (`GetTeamMemberEngineerIdsAsync`, 6 call sites); optional assignee on internal requests + `NotifyDepartmentOfNewRequestAsync`; new `GetCurrentUserDepartmentContextAsync`, `EnrichWithUserContextAsync`, `ApplyParticipationScope`, `ApplyDepartmentIdsFilter`, `BuildDepartmentSummaries`, `GetMyDepartmentsAsync` |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/CreateInternalRequestDto.cs` | `AssignToEngineerId` is now `Guid?` |
| `src/Contracting.Infrustructure/Inteface/business/IEngineerRequestService.cs` | `GetMyDepartmentsAsync` |
| `src/Contracting.Shared/Dtos/BusinessDtos/UnifiedRequestDto/GetUnifiedRequestDto.cs` | Department/branch + participation fields |
| `src/Contracting.Shared/Dtos/BusinessDtos/UnifiedRequestDto/RequestDepartmentSummaryDto.cs` | **new** |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/GetRequestsByStatusResponseDto.cs` | `assignedToMeCount`, `createdByMeCount`, `departmentSummaries` |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/GetRequestsByStatusFilterDto.cs` | Department/branch/project/assignee/type/scope filters |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/EngineerRequestParticipationFilterDto.cs` | `DepartmentIds`, `Scope` |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/RequestParticipationScope.cs` | **new** |
| `src/Contracting.Shared/Dtos/BusinessDtos/EngineerRequestDto/MyDepartmentDto.cs` | **new** |
| `src/Contracting.Shared/Constants/RoleNames.cs` | `DepartmentRoles`, `IsDepartmentRole` |
| `src/Contracting.Application/Features/Master/Engineer/EngineerDepartmentRoleRules.cs` | **new** — uniform-role validation |
| `src/Contracting.Application/Features/Master/Engineer/Command/CreateEngineer/CreateEngineerCommandHandler.cs` | Calls the rule |
| `src/Contracting.Application/Features/Master/Engineer/Command/UpdateEngineer/UpdateEngineerCommandHandler.cs` | Calls the rule |
| `src/Contracting.Application/Features/Users/Commands/LoginUserCommand/LoginUserCommand.cs` | Role sync no longer depends on the selected department |
| `src/Contracting.Application/Features/Users/Commands/SwitchDepartmentCommand/SwitchDepartmentCommand.cs` | Switching no longer rewrites the user's role |
| `src/Contracting.Application/Features/Business/EngineerRequest/Query/GetMyDepartments/*` | **new** query + handler |
| `src/Contracting.Application/.../GetRequestsByStatusForEngineer/GetRequestsByStatusForEngineerValidator.cs` | `Scope` validation |
| `src/Contracting.Application/.../GetRequestCreatedOrApplyToEngineer/GetRequestCreatedOrApplyToEngineerValidator.cs` | `Scope` validation |
| `src/Contracting.API/Controllers/EngineerRequestController.cs` | `GET my-departments` |

No database migration is needed — no schema change.
