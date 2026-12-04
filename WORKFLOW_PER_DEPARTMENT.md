# Per-department workflows

**Request:** the same request type should be able to follow a different approval path depending on
the department — e.g. an Engineer Request addressed to Purchasing takes one route, the same type
addressed to Engineering & QS takes another.

**Status:** implemented backend-side, schema applied to UAT, behaviour verified.
Nothing the front-end or mobile app sends today changes meaning.

---

## 1. How it works

A workflow now carries an optional department:

| `DepartmentId` | Meaning |
|---|---|
| `null` | **Branch default** — used by every department that has no workflow of its own. Every workflow configured before this change is one of these. |
| set | **Override** — used only for requests addressed to that department. |

Selection, when a request is created:

```
the addressed department's own workflow
   └─ none? → the branch default
        └─ none? → no workflow at all (unchanged pre-workflow behaviour)
```

### Which department decides

The department the request is **submitted to** — what becomes `OriginDepartmentId` — not the
requester's own department.

> "Requests that **go to** Purchasing take this path", not "requests **raised by** Site take this
> path."

This was confirmed before implementing, because the two readings give different results for the
same request.

---

## 2. What happens to the request itself

Configuring a workflow is only half the picture. This is what the request does at runtime.

### At creation — the workflow is chosen once and recorded

The moment a request is saved, the engine resolves the workflow for the department it was addressed
to and stamps the request with it:

| Field | Set to |
|---|---|
| `originDepartmentId` | the department the request was **addressed to** — remembered, never changes |
| `workflowId` | the resolved workflow — **frozen for this request's whole life** |
| `currentStageId` | the first stage |
| `departmentId` | the **first stage's** department — i.e. where the request is *now* |
| `workflowStatusId` | the first stage's status |

The important pair is `originDepartmentId` vs `departmentId`: the first is where it is *going*, the
second is where it is *sitting*. They are only the same when the first stage happens to be the
addressed department.

If no workflow resolves (no override and no branch default), none of this happens and the request
behaves exactly as it did before workflows existed — it simply goes to the department it was
addressed to.

### Through the stages

| Action | What happens |
|---|---|
| **approve** (not last stage) | moves to the next stage — `currentStageId`, `departmentId` and the status all become the next stage's. This is what puts it in the next department's queue. |
| **approve** (final stage) | the workflow ends: `currentStageId` is cleared and the request lands in **`originDepartmentId`** — the department it was addressed to all along — which then handles it as an ordinary request |
| **return** | goes back to an earlier stage (one back by default, or a named earlier stage). Comment required. |
| **reject** | terminal. Comment required. |
| **missing_info** | a **pause, not a move**: stage and department stay put, only the status changes. When the requester updates the request it resumes at the same stage. Comment required. |

The completion rule is the one worth repeating to anyone reviewing this: **the stages are a review
gate, not a destination.** A request raised to Purchasing with a Cost Control review stage finishes
*in Purchasing*, not in Cost Control.

### Who can act at a stage

The team lead of the stage's department — or the engineer that lead assigns it to. If the
department has no team lead, any member of it can act.

### Worked example

Branch default for `EngineerRequest`: `Cost Control → Finance`.
Override for Engineering & QS: `Technical Office` only.

**Request A — addressed to Purchasing** (no override, follows the default):

```
created   → origin = Purchasing   sitting in Cost Control      (stage 1)
approve   → origin = Purchasing   sitting in Finance           (stage 2)
approve   → origin = Purchasing   sitting in Purchasing        workflow complete
```

**Request B — addressed to Engineering & QS** (has an override):

```
created   → origin = Engineering & QS   sitting in Technical Office   (stage 1, the override)
approve   → origin = Engineering & QS   sitting in Engineering & QS   workflow complete
```

Same request type, same branch, same day — two different routes, decided purely by which department
the request was addressed to.

### Changing the configuration later

This is the part that most often goes wrong in systems like this, so it is worth being explicit:

- **Requests already in flight are never re-routed.** Each one holds its own `workflowId` and keeps
  running the exact version it started on. Adding an override, editing a workflow, or deactivating
  one has no effect on anything already moving.
- **Editing a workflow creates a new version** rather than mutating stages in place — precisely so
  the point above holds. In-flight requests stay on the old version; only new requests pick up the
  new one.
- **Adding an override** changes where *new* requests to that department go. Nothing else.
- **Deactivating an override** sends that department's new requests back to the branch default, on
  its own, with no reconfiguration.

---

## 3. Why this shape

The alternatives were worse in specific ways:

**Make the department mandatory on every workflow.** The admin would have to configure one workflow
per department even where they are all identical, and re-edit every one of them whenever the common
path changes. It also invalidates all existing configuration.

**A separate table for department workflows.** This duplicates stages, versioning, activation, the
admin API and the engine's lookups — two parallel systems that drift apart. That is exactly the bug
class we just spent a day fixing, where one rule written out seven times disagreed with itself and a
dashboard counter said 6 while every list said 0.

**What was built instead changes only the lookup key.** Stages, versioning, activation, the engine,
the workflow-state endpoint and every in-flight request are untouched.

### What this gives you

- **Existing configuration keeps working unchanged** — every current row is `DepartmentId = null`,
  which is the branch default, which is what it already was.
- **Requests mid-approval are unaffected** — they hold a `WorkflowId` and never re-resolve.
- **Each workflow versions independently.** A department override and the branch default have
  separate version histories.
- **Turning an override off restores the default by itself** — deactivate it and that department
  goes back to the common path. No reconfiguration.

---

## 4. API changes

All additive. No field was removed, renamed, or changed meaning.

### `POST /api/RequestWorkflow` — one new optional field

```jsonc
{
  "branchId": "…",
  "requestType": "EngineerRequest",
  "departmentId": null,   // NEW — omit or null = the branch default (what you send today)
  "nameEn": "…",
  "stages": [ /* unchanged */ ]
}
```

Set `departmentId` to give that one department its own path. It must belong to `branchId`.

### `GET` responses — three new fields on a workflow

```jsonc
{
  "departmentId": null,
  "departmentNameEn": null,
  "departmentNameAr": null,
  "isBranchDefault": true,   // convenience: departmentId === null
  /* … everything else unchanged … */
}
```

`GET /api/RequestWorkflow/branch/{branchId}` returns the branch default first for each request
type, then that type's per-department overrides.

### `GET /api/RequestWorkflow/resolve/{departmentId}/{requestType}` — new

Answers "what will this department actually run?". With a default plus overrides, that can no longer
be read off a list: a department with no row of its own still runs something.

```jsonc
{
  "departmentId": "…",
  "departmentNameEn": "Purchasing",
  "requestType": "EngineerRequest",
  "source": "BranchDefault",   // "Department" | "BranchDefault" | "None"
  "hasOwnWorkflow": false,
  "hasDefault": true,
  "workflow": { /* the full workflow, or null when source is "None" */ }
}
```

Always `200` when the department and request type are valid — `"source": "None"` is the answer for
"no workflow configured", rather than a 404 the screen would have to special-case. It resolves with
the same rule the engine uses, so the screen and the real behaviour cannot disagree.

### `GET /api/RequestWorkflow/active/{branchId}/{requestType}` — narrowed

Still returns the **branch default** only, as it always did. It no longer answers "what does
department X run" — use `resolve` for that. Its 404 message now says "default".

---

## 5. For the front-end (admin config screen)

Nothing breaks if you change nothing: omitting `departmentId` keeps creating branch defaults
exactly as today.

To expose the feature:

1. On the workflow list, group by request type and show the default first, with its overrides
   under it — `isBranchDefault` tells them apart.
2. On create, add an optional **"Applies to department"** picker (departments of the selected
   branch only). Empty = default for the whole branch.
3. Editing never re-scopes a workflow — `departmentId` is fixed once created. Moving a workflow to
   a different department would silently change which requests it governs, so it is deliberately a
   separate action rather than a side effect of editing stages.
4. Worth showing per department: call `resolve` and display "follows the branch default" vs "has
   its own workflow". This is the single thing that will prevent confusion once a few overrides
   exist.

**Mobile:** no change at all. It reads a request's workflow state, never the configuration.

---

## 6. Verified on UAT

The schema is applied to UAT. Behaviour checked against real data, with every test row removed
afterwards:

| Check | Result |
|---|---|
| Existing config still resolves as before | 5 workflows, all branch defaults, unchanged ✓ |
| Department with an override | resolves to the override ✓ |
| Other departments in the same branch | still the branch default ✓ |
| A second active override for the same department | rejected by the unique index ✓ |
| Override deactivated | falls back to the branch default on its own ✓ |
| After cleanup | original state restored, 5 workflows as before ✓ |

### Migration

`20261204151216_AddDepartmentScopedWorkflows` — additive only:

- `master.RequestWorkflows.DepartmentId` — nullable, so every existing row becomes a branch default
- unique index widened to `(BranchId, RequestType, DepartmentId)` filtered on active + not deleted.
  SQL Server treats NULLs as equal in a unique index, so the single branch default is still
  enforced exactly as before. Widening a unique key can only relax it, so existing rows cannot
  conflict.
- FK to `Departments` with `NO ACTION`, so a department cannot be deleted while a workflow is
  scoped to it

No data was modified. No column was dropped or made stricter.

---

## 7. Deployment

The UAT **database** is ready. The **code** is not deployed yet — until it is, the new column simply
sits unused and everything behaves exactly as before.
