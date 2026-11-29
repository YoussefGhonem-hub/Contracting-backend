# Request Information from the Requester — `missing_info`

**Change:** new workflow action `missing_info`, plus `canRequestInfo` / `isAwaitingInfo` on the
workflow state.
**Status:** backend implemented and verified. **No frontend changes were made** — the button is
the frontend team's work (§5).
**Migration:** none. Logic only.
**Audience:** Angular + mobile developers, and QA.

---

## 1. Why this exists

A reviewer sitting at the **first** stage of a workflow had only two ways out:

| Action | Problem |
|---|---|
| **Approve** | approves something they know is wrong |
| **Reject** | terminal — the request is dead and cannot be reopened |
| ~~Return~~ | **unavailable at stage 1** — there is no earlier stage to return to |

So "you entered the wrong unit of measure" forced a choice between approving bad data and killing
the request outright. `missing_info` is the missing third option: hand it back to whoever raised
it, say what is needed, and wait — without losing the request's place in the workflow.

### `canReturn` vs `canRequestInfo`

These are different things and both are needed:

| | `return` | `missing_info` |
|---|---|---|
| Sends it to | an **earlier stage** | the **requester** |
| Available at stage 1 | ❌ nothing earlier exists | ✅ always |
| Request's stage | moves back | **stays put** |
| Resumes at | the stage you returned to | the **same** stage that asked |

`canReturn` is not configurable and never was — it is computed as "is there a stage before this
one?", which is why it is `false` at stage 1. Nothing to set in the workflow editor.

---

## 2. Asking for information

```http
POST /api/EngineerRequest/{requestId}/action
Content-Type: multipart/form-data

actionType=missing_info
comments=Unit of measure for row 1 is wrong, and no supplier quote is attached.
```

Accepted spellings of the action: `missing_info`, `missinginfo`, `needs_update`.

**`comments` is required.** Without it the requester has no idea what to fix and the request just
bounces back:

```
400  Workflow.CommentRequired
"Say what information is missing — the requester needs to know what to add."
```

### What it does

| | |
|---|---|
| Status | → **Missing Information** (`status.kind = "PendingInfo"`) |
| Stage | **unchanged** — a pause, not a move |
| Department | **unchanged** — the reviewing department keeps it in its queue |
| Assignee | unchanged |
| Notification | to the **requester**, with the reviewer's `comments` as the body |
| Activity log | `InfoRequested`, carrying the comment and who asked |

Response:

```json
{ "message": "Sent back to the requester for the missing information." }
```

### Asking twice is refused

```
400  Workflow.AlreadyAwaitingInfo
"This request is already waiting on the requester for more information."
```

---

## 3. The requester answers

No new endpoint — the existing update is used:

```http
PUT /api/EngineerRequest
Content-Type: multipart/form-data

Id={requestId}
EngineerRequestNotes[0].note=Unit corrected to Ton, quote attached.
...the corrected fields...
```

> **A note is mandatory** when the request is in Missing Information. This is a **pre-existing**
> rule and was not changed — omitting it returns `400 Request.MissingNote`.

### What happens on success

| | |
|---|---|
| Status | → back to **that stage's** status |
| Stage | the stage that asked — the reviewer who raised the question sees it again |
| Department | unchanged |
| Activity log | `InfoProvided` |
| Notification | to the stage's department (team lead, or all members when it has no lead) |

The request **resumes where it paused**. It does not restart the workflow and it does not jump
forward.

---

## 4. New fields on `GET /api/EngineerRequest/{id}/workflow`

```json
{
  "canApprove": true,
  "canReturn": false,
  "canReject": true,
  "canRequestInfo": true,
  "isAwaitingInfo": false,
  "canAdjustItems": true
}
```

| Field | Meaning |
|---|---|
| **`canRequestInfo`** | Show the "Request information" action. Available at **every** stage including the first. Goes `false` while the request is already out with the requester. |
| **`isAwaitingInfo`** | The request is sitting with the requester. Show "waiting for the requester" instead of offering the action again. |

Both are driven by the same authorization as `canApprove` — only someone who can act on the
current stage sees them.

### How the flags move through the cycle

| Moment | `canApprove` | `canRequestInfo` | `isAwaitingInfo` | status |
|---|---|---|---|---|
| At stage 1, fresh | ✅ | ✅ | ❌ | stage status |
| After `missing_info` | ✅ | ❌ | ✅ | Missing Information |
| After the requester answers | ✅ | ✅ | ❌ | stage status |

---

## 5. What the frontend needs to do

**Nothing has been changed on the frontend — this is the work to pick up.**

1. **Add a "Request information" action** to the workflow panel, shown when `canRequestInfo` is
   true. It sits alongside Approve / Return / Reject.
2. **Require a comment** in its dialog before enabling submit — the API rejects an empty one. Reuse
   the same dialog shape as Return, whose comment is already mandatory.
3. **Post** `actionType=missing_info` + `comments` to the existing
   `POST /api/EngineerRequest/{id}/action`. No new endpoint, no new service method needed beyond
   the action name.
4. **When `isAwaitingInfo` is true**, show a clear "waiting for the requester" state and hide the
   action rather than letting the user click into a 400.
5. **Do not hide the Return button based on the stage** — keep driving it from `canReturn` as the
   panel already does. At stage 1 it correctly disappears on its own.
6. **Suggested labels:**

| Key | EN | AR |
|---|---|---|
| `workflow_request_info` | Request information | طلب معلومات |
| `workflow_request_info_hint` | Say what is missing. The request goes back to the requester and returns to this stage once they answer. | وضّح الناقص. الطلب يرجع لصاحبه ويعود لنفس المرحلة بعد ما يرد. |
| `workflow_awaiting_info` | Waiting for the requester | في انتظار مُقدّم الطلب |
| `workflow_action_success_missing_info` | Sent back to the requester | تم إرجاعه لمُقدّم الطلب |

**Requester side:** a request in Missing Information is already editable in the existing edit
screen, and the note is already mandatory there. Showing the reviewer's `comments` from the
`InfoRequested` activity at the top of that screen would tell the requester exactly what to fix —
worth doing, not required.

---

## 6. Two related fixes shipped with this

### An edit can no longer move a workflow-driven request between departments

`PUT /api/EngineerRequest` applied `departmentId` from the body. So a requester answering a
question would **drag the request out of the department reviewing it** — it vanished from that
department's queue while still pointing at that department's stage.

While `currentStageId` is set, `departmentId` in the body is now **ignored**. The department the
request was addressed to is `originDepartmentId` and does not change either.

Clients can keep sending `departmentId` — it is simply not applied to a request inside a workflow.

### `POST /{id}/action` now reports what actually happened

It always returned `"Request approved successfully"`, so sending a request back for information
reported itself as an approval. It now returns the real outcome:

| Action | Message |
|---|---|
| `approve` (intermediate) | Stage approved — the request has moved to the next stage. |
| `approve` (final) | Request completed. |
| `return` | Request returned to an earlier stage. |
| `reject` | Request rejected. |
| `missing_info` | Sent back to the requester for the missing information. |

If any client was matching on the literal string `"Request approved successfully"`, it needs to
stop — show `message` as-is.

---

## 7. Error reference

| Code | Status | When |
|---|---|---|
| `Workflow.CommentRequired` | 400 | `missing_info` sent with no `comments` |
| `Workflow.AlreadyAwaitingInfo` | 400 | asked again while already waiting |
| `Workflow.MissingInfoStatusMissing` | 500 | the "Missing Information" status is not configured in the database |
| `Workflow.NotWorkflowDriven` | 400 | the request is not running a workflow |
| `Workflow.Unauthorized` / `Workflow.TeamLeadOnly` | 403 | the caller cannot act on the current stage |
| `Request.MissingNote` | 400 | the requester's update carried no note (pre-existing rule) |

---

## 8. Test checklist

Use a workflow whose **first** stage has `canAdjustItems` (so Cost Control is the reviewer).

**Asking**

- [ ] At stage 1: `canReturn: false`, `canRequestInfo: true`, `isAwaitingInfo: false`.
- [ ] `missing_info` with no comment → 400 `Workflow.CommentRequired`.
- [ ] `missing_info` with a comment → 200, message says it was sent back.
- [ ] Status becomes **Missing Information**; stage and department are **unchanged**.
- [ ] `canRequestInfo` → false, `isAwaitingInfo` → true.
- [ ] `isComplete` and `isRejected` both stay false.
- [ ] Asking again → 400 `Workflow.AlreadyAwaitingInfo`.
- [ ] The requester receives a notification containing the reviewer's comment.
- [ ] Activity log shows `InfoRequested` with the comment and the reviewer's name.
- [ ] A user from another department cannot call it → 403.

**Answering**

- [ ] Update with **no note** → 400 `Request.MissingNote`.
- [ ] Update **with** a note → 200.
- [ ] Status returns to the stage's status; the request is **still at the same stage**.
- [ ] The request is **still in the reviewing department** — the update did not move it.
- [ ] `isAwaitingInfo` → false, `canRequestInfo` → true, `canApprove` → true.
- [ ] Activity log shows `InfoProvided`.
- [ ] The reviewing department receives a notification.

**Still works afterwards**

- [ ] The reviewer can now approve, and the request advances to stage 2.
- [ ] At stage 2, `canReturn` is true.
- [ ] Approving the final stage completes it and it lands in the addressed department.
- [ ] A request with **no** workflow is unaffected throughout.
- [ ] Asking for information at stage 2 (not just stage 1) also works.

---

## 9. What was verified, and what was not

**Verified** — 31 checks against the live UAT schema over real HTTP: the flags at stage 1, refusal
without a comment, status/stage/department after asking, no double-asking, the comment on the
activity log, the mandatory note, resuming at the right stage, and the workflow still running
through to the addressed department. Test requests created for it were cleaned up afterwards.

**Not verified** — push notifications were not observed arriving on a device (the code path runs,
the delivery was not watched), and nothing was exercised through the Angular UI, since no frontend
changes were made.

---

## 10. Files changed

| File | Change |
|---|---|
| `Contracting.Shared/Constants/WorkflowActions.cs` | `MissingInfo` action + aliases; `InfoRequested` / `InfoProvided` activity types |
| `Contracting.Shared/Dtos/BusinessDtos/RequestWorkflowDtos/RequestWorkflowStateDto.cs` | `CanRequestInfo`, `IsAwaitingInfo` |
| `Contracting.Infrustructure/Inteface/business/IRequestWorkflowEngine.cs` | `IsInfoRequest` on the transition; `ResumeAfterInfoProvidedAsync` |
| `Contracting.Infrustructure/Features/business/RequestWorkflowEngine.cs` | `BuildMissingInfoAsync`, `ResumeAfterInfoProvidedAsync`, status resolution, the two new state flags |
| `Contracting.Infrustructure/Features/business/EngineerRequestService.cs` | resume-on-update branch, info-request notification routing, department no longer overwritten mid-workflow, accurate action messages |
| `Contracting.API/Controllers/EngineerRequestController.cs` | returns the service's real message instead of a hardcoded one |

Other request types (financial claims, labor attendance, transfer requests) reach the same engine,
so `missing_info` sets their status and holds their stage too — but their **resume-on-update** path
is not wired, so a workflow-driven request of those types would stay in Missing Information until
someone acts on it directly. Worth doing if those types start using workflows.
