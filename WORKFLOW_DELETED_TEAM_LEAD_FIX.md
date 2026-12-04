# A deleted team lead made a whole department's requests disappear

**Reported:** the Planning (UAE) user sees **New: 6** on the dashboard tile, but every list opens
empty — "No Data", with "Assigned to me (0)".

**Status:** fixed, backend only. No database change, no API contract change.
Front-end and mobile need **no changes** for this.

---

## 1. What was actually wrong

Planning (UAE) has exactly one row in `EngineerDepartments` marking a team lead, and that engineer
is **soft-deleted** (`Engineers.IsDeleted = 1`).

That single fact split the system in two, because "does this department have a team lead?" was
written out **seven separate times** in the code, and the copies did not agree:

| Where | How it decided | Verdict for Planning |
|---|---|---|
| `DepartmentHasTeamLeadAsync` — used by the **badge counts** | skips soft-deleted engineers | **no lead** |
| six hand-written copies — used by **every list** | counted the deleted engineer | **has a lead** |

The rule those two feed is the same one:

- department **without** a lead → every member sees the unassigned requests, so somebody can pick one up
- department **with** a lead → only the lead sees them; members see only what is assigned to them

So the counter applied the first rule and answered **6**. Every list applied the second rule, found
nothing assigned to him, and answered **0**. The six requests were real, sitting in Planning,
unassigned — nobody in the department could see or act on any of them.

### Verified against the UAT database

```
team-lead rows in Planning : 1  → engineer a1c355f4-…  IsDeleted = True

badge-count rule → hasLead = False → every member sees unassigned → 6
list rule        → hasLead = True  → "assigned to me only"       → 0

EngineerRequests sitting in Planning, not deleted: 6
   all status = New, all unassigned
```

This is why it looked like a display bug but was not: the number was right and the list was wrong.

**After the fix, same data, same rules:**

```
LIST  before fix : 0 requests
LIST  after  fix : 6 requests
BADGE count      : 6 requests   (one rule now, so they cannot disagree)

departments with a live team lead (unaffected by the fix) : 9
```

### How widespread is it

Exactly **one** department on UAT, and it is the one reported:

| Department | Members | Unassigned work nobody could see |
|---|---|---|
| Planning (UAE) | 3 | 6 requests, 0 clearances, 0 labor sheets |

The other 9 departments have a live team lead and behave exactly as before.

---

## 2. The fix

**One definition, used everywhere.** A new `GetDepartmentsWithTeamLeadAsync(departmentIds)` helper
in `EngineerRequestService` — the bulk form of the existing `DepartmentHasTeamLeadAsync`, same rule,
soft-deleted engineers excluded. The four hand-written copies in that class and the badge-count loop
now all call it, so a count and the list it opens cannot disagree again. The two sibling services
got the same exclusion added to their own copy.

The rule itself is unchanged — only *who counts as a lead* was corrected. An `EngineerDepartments`
row outlives the engineer's deletion, so the soft-delete has to be stated explicitly on that side;
the legacy `Engineers.DepartmentId` branch already got it free from the global query filter.

### The same root cause in three more places

While confirming the fix, the identical mistake turned up where the code **picks** a lead rather
than counts one. Each had a "no lead → fall back to the whole department" branch that a deleted
lead silently defeated:

| Place | What went wrong |
|---|---|
| New request created for a department | the request was assigned to the deleted engineer |
| Department notified of a new request | the notification went to an account that cannot sign in, and the "tell everyone" fallback never ran |
| Workflow advancing to the next department's stage | same — the next stage's department was never told |

All three now skip soft-deleted engineers, so the existing fallback runs as it was always meant to.
This is why nobody in Planning was notified about those six requests either.

---

## 3. Files changed

| File | Change |
|---|---|
| `EngineerRequestService.cs` | new `GetDepartmentsWithTeamLeadAsync` helper; 4 inline copies + the badge-count loop now call it; 3 lead-selection sites skip deleted engineers |
| `FinancialClearanceService.cs` | soft-delete exclusion added to its copy |
| `LaborAttendanceService.cs` | soft-delete exclusion added to its copy |

No migration. No DTO change. No endpoint added or removed.

---

## 4. For the front-end and mobile teams

**Nothing to change.** The endpoints, their parameters and their response shapes are identical.
`appliedOrCreatedReqeust`, `byStatus`, `filter` and the dashboard counter now simply agree.

One existing behaviour worth remembering, unchanged by this fix:

- `GET /api/EngineerRequest/byStatus` **requires** `StatusId`. Without it the response is
  `400 Filter.StatusId`, not an empty list.

### Regression checklist

- [ ] Planning (UAE) user: tile says **New 6** → open the list → **6 rows**, not "No Data"
- [ ] Each row shows as unassigned and can be opened and actioned
- [ ] A department that **does** have a (live) team lead still behaves as before: members see only
      what is assigned to them, the lead sees the department's work
- [ ] A team lead still sees their own department's requests in both feeds
- [ ] A normal requester still sees the requests they created
- [ ] Creating a request in a department whose only lead is deleted notifies the **whole department**

---

## 5. One thing to know if you touch this code

`Engineers` has a global soft-delete query filter, and EF applies it **through the navigation**: for
a deleted engineer, `ed.Engineer` comes back as `null`, not as an entity with `IsDeleted = true`.

So the check that works is:

```csharp
ed.Engineer != null && !ed.Engineer.IsDeleted     // correct — excludes deleted
```

and the one that looks right but silently matches nothing is:

```csharp
ed.Engineer != null && ed.Engineer.IsDeleted      // never true; needs IgnoreQueryFilters()
```

Finding these rows for reporting or cleanup requires `IgnoreQueryFilters()` on **both**
`EngineerDepartments` and `Engineers`.

## 6. Note on data

The underlying data is still untidy: `EngineerDepartments` keeps rows after the engineer is deleted
(Planning's lead row is one of them). The code now ignores them everywhere, so nothing depends on
cleaning them up — but removing the stale rows, or giving Planning a real team lead, would make the
department configuration honest. Say the word and I'll prepare the cleanup script separately.

## 7. Deployment

This is a code change only. **It takes effect when the backend is deployed** — until then the tester
will keep seeing the count and the list disagree.
