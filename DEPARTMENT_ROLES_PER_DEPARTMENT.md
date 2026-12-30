# A Different Role in Each Department — Web & Mobile Changes

**Audience:** Angular web developers (`sole_agent`) and mobile developers.
**Status:** backend done. Web and mobile: **to do**.
**Replaces:** the "one role everywhere" rule in `MULTI_DEPARTMENT_TASKS.md`.

## 1. What the client wants

An engineer can be, for example, a **Site engineer in department A** and the **Team Lead of
department B**. They work from one account, see the requests of both departments in one list, and
never switch department to do so.

The role belongs to the **department**, not to the person. For every request, the backend checks the
role the user holds in **that request's department**.

> **The feature is off for now.** While `AppSettings:AllowMixedDepartmentRoles` is `false`, the backend
> refuses to save an engineer with different roles (`Engineer.MixedDepartmentRoles`), so the current web
> and mobile versions keep working as they are. It is switched on after both releases are live.

## 2. The one rule to follow

| Question | Decide from |
|---|---|
| Which menus, pages and **create** buttons to show? | The **token's roles** (any of them is enough) |
| What can the user do on **this request** (assign, reassign, approve, …)? | **`myRoleInDepartment`** on the request |

The token carries every role the user holds in any department, e.g.
`["Site-engineer", "Teamlead-engineer"]`. So this is wrong for request actions:

```js
// Wrong: also shows Assign on requests of the department where they are a Site engineer.
if (token.roles.includes('Teamlead-engineer')) showAssign();

// Right
if (request.myRoleInDepartment === 'Teamlead-engineer') showAssign();
```

A Site engineer in A who leads B therefore keeps all the Site engineer's create buttons.

## 3. API changes (already done)

All fields are additions. Nothing was renamed or removed, and no request body changed shape.

### Request details

For all types: engineer, internal, labor attendance, financial clearance and transfer requests.

| Field | Meaning |
|---|---|
| `myRoleInDepartment` | `Teamlead-engineer`, `Site-engineer`, `Office-engineer`, or `null` when the user is not in the request's department |
| `departmentHasTeamLead` | Whether the request's department has a team lead |

```json
{
  "departmentId": "…",
  "myRoleInDepartment": "Teamlead-engineer",
  "departmentHasTeamLead": true
}
```

- **Use `departmentHasTeamLead`, not the token's `departmentHaveTeamLeadOrNot`.** The token only
  describes the user's active department.
- **Compare role names ignoring case** (`office-engineer` / `Office-engineer`).
- **Action responses** (assign, approve, …) do not carry these two fields. Reload the details after an
  action, or keep the values you already have.

### Request lists

Rows of `appliedOrCreatedReqeust` and `byStatus` already had `myRoleInDepartment`. They do not have
`departmentHasTeamLead`.

### Engineers of a department

The by-department engineer list (used by assignee pickers) now has `roleInDepartment` per engineer.
Their `roles` array covers all their departments, so use `roleInDepartment` to know who is a lead *here*.
When it is `null` (old accounts), fall back to `roles`.

### Create / update engineer

Once the setting is on, `departmentRoles[]` may hold a different `roleId` per department. Send in
`roles[]` every role used in `departmentRoles[]`, plus any non-department role (Admin, IT, …).

### Login, refresh and switch-department

They return a token with all the user's department roles. Switching department still works; it only sets
the default department for new requests.

## 4. What to build (web and mobile)

**Apply the new logic only when the token holds more than one of** `Teamlead-engineer`, `Site-engineer`
and `Office-engineer`. With one role, keep today's code path, so nothing changes for existing users.

### 4.1 Who is the user on this request?

Check from top to bottom and stop at the first match:

| # | Situation | Treat the user as |
|---|---|---|
| 1 | They created it and it is waiting for **missing information** | Its creator: show the update form, even if they lead the department |
| 2 | `myRoleInDepartment` has a value | That role only |
| 3 | `null`, and they created it or it is assigned to them | An ordinary engineer |
| 4 | `null`, otherwise | A team lead viewing a request raised by their team, as today |

**Confirm Receipt is separate:** show it to the creator who holds the Site role in *any* department, even
if they lead the request's department.

The same rules as code:

```ts
function roleOnRequest(tokenRoles: string[], myId: string, r: {
  myRoleInDepartment?: string | null; departmentHasTeamLead?: boolean | null;
  creatorId?: string | null; assigneeId?: string | null; isMissingInformation?: boolean;
}) {
  const has = (name: string) => tokenRoles.some(x => x.toLowerCase() === name);
  const several = ['teamlead-engineer', 'site-engineer', 'office-engineer'].filter(has).length > 1;
  if (!several) return null;                                   // keep today's token-based flags

  const role = (r.myRoleInDepartment ?? '').toLowerCase();
  const created = r.creatorId === myId;
  const assigned = r.assigneeId === myId;

  if ((created && r.isMissingInformation) || (!role && (created || assigned))) {
    return { isTeamLead: false, isSite: has('site-engineer'), isOffice: has('office-engineer') };
  }
  return {
    isTeamLead: role === 'teamlead-engineer' || (!role && has('teamlead-engineer')),
    isSite: role === 'site-engineer',
    isOffice: role === 'office-engineer'
  };
}
```

### 4.2 Screens

1. **Request details, all types.** Compute the role after the request loads, not when the screen opens.
2. **"No team lead" cases** (an engineer picks up an unassigned request): use `departmentHasTeamLead`.
3. **Lists.** Decide Assign / Re-assign for each row, from that row's `myRoleInDepartment`.
4. **Do not filter lists by role on the client** for these users. Today a Site engineer's list may send
   `supervisorId` / `requestedById` = me, and an Office engineer's `assignedToId` = me. That would hide
   the department they lead. The backend already returns only what they may see.
5. **Assignee picker.** Use `roleInDepartment` to recognise team leads.
6. **Menus and create buttons.** Show an item if the token has *any* role that allows it. Avoid
   "if lead … else if site …", which hides the second role's items.

### 4.3 Two things to know

- **After an admin changes someone's roles,** that person must log out and in (or refresh the token) to
  see new menus and create buttons. What they may do on requests changes immediately.
- **Always send `DepartmentId` when updating an engineer request** (`PUT /api/EngineerRequest`). Omitting
  it clears the request's department. This is existing behaviour.

## 5. Web: where to change (`sole_agent/src/app/features`)

| File | Today | Change |
|---|---|---|
| `tasks/services/task-details.service.ts` (`buildUserContext`, 1129) | Role flags and "has team lead" read once from the token | Recompute with §4.1 in `loadTask` (659) and `reloadCurrentTask` (689). Receipt getters (626, 636, 648): use the token's Site role |
| `tasks/task-details-dialog/task-details-dialog.component.ts` (125–129) | Flags set in the constructor | Recompute when the task loads; use `departmentHasTeamLead` |
| `labor-attendance/labor-attendance-details/labor-attendance-details.component.ts` (100–102, 216–221, 620, 654) | Flags and "has team lead" from the token | Recompute whenever `this.request` is set. The creator is `supervisorId` |
| `tasks/financial-clearance/financial-clearance-detail.component.ts` (197–203, 294, 423) | Same | Same. The creator is `requestedById` |
| `transfer-requests/transfer-request-details/transfer-request-details.component.ts` (144–145) | Same | Same |
| The three `canAssignInWorkflow` getters in the files above | `userDepartmentId` is the token's active department | Pass the request's `departmentId` when `myRoleInDepartment` has a value; otherwise do not offer Assign |
| `tasks/tasks-list/tasks-list.component.ts` (753, 768) and `.html` (282) | Global `isManager` / `!isSiteEngineer` | Decide per row. `canViewTask` (824): always allow for users with several roles |
| `tasks/tasks-list/tasks-list.component.ts` (886) | A Site engineer always opens a transfer on the `/action` page | With several roles, only for transfers they created; otherwise open the details page |
| `labor-attendance/labor-attendance-list/labor-attendance-list.component.ts` (120–121) | `supervisorId` / `assignedToId` = me | Skip for users with several roles |
| `tasks/financial-clearance/financial-clearance-list.component.ts` (105–106) | `requestedById` / `assignedToId` = me | Skip for users with several roles |
| `tasks/archived-requests/archived-requests.component.ts` (107), `tasks/tasks-calendar-page/tasks-calendar-page.component.ts` (203) | An Office engineer is locked to their own requests | No lock for users with several roles |
| `tasks/services/assignee-picker.service.ts` (`hasTeamLeadRole`, 19) | Reads `roles` | Prefer `roleInDepartment` |
| `lookups/engineers/engineer-dialog/engineer-dialog.component.ts` (354, 798, 869) | Blocks different roles; sends one role in `roles[]` | Remove the `mixedRoles` check; send every role the rows use |
| `reports/components/site-analytics/site-analytics.component.ts` (152) | A lead's report opens on their first department | Open on a department they lead (`my-departments`, `isTeamLead`) |

Sidebar, route guards and create buttons already accept any matching role. They need no change.

## 6. Mobile: where to look

1. Every place that reads the role from the token to show or hide a **request action**: apply §4.1.
2. Every list call that sends `supervisorId`, `requestedById` or `assignedToId` because of the user's
   role: apply §4.2, point 4.
3. Any home screen or tab layout chosen from a **single** role: it must show both roles' items.
4. Models: add `myRoleInDepartment`, `departmentHasTeamLead` and `roleInDepartment`, all nullable.

An older mobile version would show such a user team-lead buttons on both departments. The backend refuses
the action, but the user would see an error, so wait until most users have updated before switching on.

## 7. Test checklist

Use an engineer who is **Site in A** and **Team Lead in B**, both in the same branch. The setting must be
on in the test environment.

- [ ] The list shows requests of both departments without switching.
- [ ] A request in B, unassigned: Assign is available and works.
- [ ] A request in A: no Assign or Re-assign.
- [ ] Creating every request type a Site engineer can create still works.
- [ ] They create a request to B, and it is returned for missing information: they can update it.
- [ ] They create a request to B, and it is delivered: they can confirm receipt.
- [ ] Labor attendance and financial clearance lists show B's requests too.
- [ ] In A's assignee picker they appear as an ordinary engineer; in B's they are the lead.
- [ ] Repeat with **Office in A** and **Team Lead in B**.
- [ ] An engineer with one role sees exactly what they saw before.

## 8. Release order

1. Deploy the backend with the setting `false`.
2. Run `DEPARTMENT_ROLES_AUDIT.sql` (read-only) on the target database and review the rows.
3. Release the web and mobile versions.
4. Set `AppSettings:AllowMixedDepartmentRoles` to `true` and restart the API.
5. Give the engineer their roles from the engineer dialog, and ask them to log in again.
