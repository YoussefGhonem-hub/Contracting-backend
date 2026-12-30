# Internal request: start date and duration

**For the web (Angular) and mobile developers. This version replaces the earlier one.**

The person who creates an internal request does **not** choose the dates. The start date and duration are set **after** the request is created, by whoever handles it.

> **If you already built the earlier version:** remove Start Date, Duration and End Date from the create form. The create endpoint no longer saves them.

## 1. Who sets the dates

| How the request reaches someone | Who sets the start date and duration |
|---|---|
| Created and assigned to a specific person | That person |
| Created for a department, then the team lead assigns it | The assigned person, or the team lead while assigning |
| The team lead uses "Assign to me" | The team lead |
| Created for a department that has no team lead | The department member who takes it |

The requester cannot set them. Take-action refuses a requester who is not also handling the request.

## 2. Create

`POST /api/EngineerRequest/internal`

Do not send `startDate`, `timeDuration` or `endDate`. An old client that still sends them does not get an error, but the values are ignored.

A new request always comes back as **New**, with `startDate: null`, `endDate: null` and `timeDuration: 0`. Treat `0` as "not set".

## 3. Setting the dates

`POST /api/EngineerRequest/{id}/action` (`multipart/form-data`). This is the existing take-action endpoint and its keys have not changed.

| Key | Type | Rules |
|---|---|---|
| `startDate` | date | Send `YYYY-MM-DD`, without a time or `Z` |
| `timeDuration` | integer | Days, from 1 to 3650. `0` or missing means "do not change the dates" |
| `endDate` | date | Optional, see section 4 |
| `assignToId` | id | Only when the team lead is assigning |

The assigned person sets the dates:

```
startDate=2027-01-10
timeDuration=5
```

The team lead assigns and sets the dates in one step:

```
assignToId=<engineer id>
startDate=2027-01-10
timeDuration=5
```

The team lead assigns only, and the engineer sets the dates later:

```
assignToId=<engineer id>
```

**`startDate` without `timeDuration` is not saved, and the server does not return an error.** Make the duration required in the form when a start date is filled.

## 4. The end date

- If you send `endDate`, the server saves it as it is.
- If you leave it out, the server calculates `startDate + timeDuration` in calendar days. 10 January + 5 days = 15 January.

The web form counts working days (it skips Friday and Saturday) and sends its own `endDate`, so its result is kept. Mobile should send the same working-day `endDate`, otherwise the same duration gives different end dates in the two apps.

Leaving out `endDate` no longer clears the saved end date.

## 5. Status

| Event | Status |
|---|---|
| Created, with or without an assignee | New |
| Team lead assigns it, without dates | **Stays New** (it used to move to In Progress) |
| `reassign` or `assign-to-me` | Does not change |
| Start date and duration are set on a New request | In Progress immediately, even if the start date is in the future |
| The handler chooses a status themselves | The chosen status. If they also set dates and leave it New, it moves to In Progress |
| In Progress, and the end date has passed | Delayed, the day after `endDate` |

The second row is the behaviour change. An assigned request now waits as New until dates are set, so the assigned person can fill them in. It applies to internal requests only. Other request types still move to In Progress when the team lead assigns them.

The move to Delayed runs in an hourly job, so it can appear up to an hour late. Always show the status the server returns.

Requests in a configured workflow are different: the workflow stage controls their status.

## 6. Errors

Take-action returns HTTP 400 and saves nothing, including the assignment, in these cases:

| Case | Message |
|---|---|
| Duration sent, but there is no start date in the call or on the request | Start date and duration must be provided together. |
| Duration below 0 or above 3650 | Duration must be between 1 and 3650 days. |

Messages come back in Arabic or English according to `Accept-Language`.

Sending back the dates that are already saved never causes an error and never changes them.

## 7. Web checklist

- [ ] **Create form:** remove Start Date, Duration (days) and End Date.
- [ ] **Details page, assigned person:** the three fields already appear while the request is New (`isInternalRequestAssigneeNew`). After this backend change they also appear for someone the team lead assigned. Check that case.
- [ ] Make start date and duration required together in that form. Today the user can fill only one.
- [ ] If the assigned person moves the request to In Progress without dates, the fields disappear. Keep showing them while `timeDuration` is `0`, and send the form values instead of the task's values in that case (`buildInternalRequestSubmit`).
- [ ] **Assign Task card, team lead (optional):** add start date and duration next to "Assign To". Today the card shows only the engineer, and `buildActionPayload` sends the task's own dates for a team lead, so it must send the form values. Without this, the assigned engineer sets the dates.

## 8. Mobile checklist

- [ ] **Create screen:** do not show or send dates.
- [ ] **Details screen:** let the person handling the request set the start date and duration, using section 3.
- [ ] **Team lead assign:** optionally allow dates in the same step.
- [ ] Handle `null` dates, and `timeDuration` equal to `0`.
- [ ] Handle a request that is **New** and already has an assignee. It is waiting for its dates.
- [ ] Send the `X-Timezone` header (for example `Africa/Cairo`) if you ever send a date with a time zone instead of `YYYY-MM-DD`.
