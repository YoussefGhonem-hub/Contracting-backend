# Internal request: start date and duration

**For the web (Angular) and mobile developers.**

The user creating an internal request can now set a start date and a duration in days. The server calculates the end date.

**This does not break existing clients.** Both fields are optional. A client that does not send them gets the same behaviour as before. No URL changed, and no response field was renamed or removed.

## 1. The request

`POST /api/EngineerRequest/internal` (`multipart/form-data`, as before) accepts two new form keys:

| Key | Type | Rules |
|---|---|---|
| `startDate` | date | Send `YYYY-MM-DD`, for example `2026-05-18` |
| `timeDuration` | integer | Calendar days, from 1 to 3650 |

- Send both keys, or leave both out.
- If the user leaves them empty, do not append the keys. Do not send `0` for the duration.
- Do not send an end date. The server ignores it on this endpoint.
- Send the start date as a plain date, without a time or `Z`. This avoids the day shifting between time zones.

```
DepartmentId=<department id>
RequestTitle=Hire a site supervisor
Descreption=Two openings
startDate=2026-05-18
timeDuration=5
```

`Descreption` is the existing spelling of that key.

## 2. The response

The create response, `GET /api/EngineerRequest/{id}` and `GET /api/EngineerRequest/internal` use the fields they already had:

```json
{
  "startDate": "2026-05-18T00:00:00",
  "timeDuration": 5,
  "endDate": "2026-05-23T00:00:00"
}
```

For a request created without a schedule, `startDate` and `endDate` are `null` and `timeDuration` is `0`. Treat `0` as "not set".

## 3. Calculating the end date

`endDate = startDate + timeDuration`, in calendar days. Fridays and Saturdays count.

18 May + 5 days = 23 May.

To preview the end date on the create form, use this same formula and show it as read-only.

## 4. Errors

Invalid values return HTTP 400 and nothing is saved:

```json
{
  "status": 400,
  "errors": {
    "Request.timeDuration": ["Start date and duration must be provided together."]
  }
}
```

| Case | Key in `errors` | Message |
|---|---|---|
| Start date without duration | `Request.timeDuration` | Start date and duration must be provided together. |
| Duration without start date | `Request.startDate` | Start date and duration must be provided together. |
| Duration below 1 or above 3650 | `Request.timeDuration` | Duration must be between 1 and 3650 days. |

Messages come back in Arabic or English according to `Accept-Language`.

The server accepts a start date in the past. If the user should not be able to pick one, block it in the date picker.

## 5. What happens to the status

Setting dates does not start the request. It is created as **New**.

| Event | Result |
|---|---|
| Created with an assignee | Stays New until the start day, then moves to In Progress |
| Created for a department, not yet assigned | Stays New, even after the start day |
| Assigned with `reassign` or `assign-to-me` | Stays New until the start day, then moves to In Progress |
| Team lead assigns it through take-action | Moves to In Progress **immediately**, even if the start day is in the future |
| Anyone allowed to act sends a non-zero `timeDuration` through take-action on a New request | Moves to In Progress **immediately** |
| In Progress, and the end date has passed | Moves to Delayed the day after `endDate` |

The date-based changes run in an hourly job, so they can appear up to an hour late. Always show the status the server returns. Do not work it out from the dates in the client.

## 6. Take-action can now overwrite these dates

Before this change, a New internal request normally had no dates when the assignee opened it. Now it may already have a schedule set by the requester.

When take-action receives a non-zero `timeDuration`, it replaces the duration **and** the end date. If `endDate` is missing from that call, the saved end date is cleared.

- To keep the schedule, send `timeDuration` as `0` or leave it out, or send back all three existing values.
- To change the schedule, send `startDate`, `timeDuration` and `endDate` together.

`PUT` (update request) does not change the schedule.

## 7. Web checklist

- [ ] Add start date and duration to `internal-request-form.component.ts` (form group, template, and `submit()`).
- [ ] Make each field required when the other one is filled.
- [ ] Show a read-only end date.
- [ ] Do not use `calculateEndDateFromDuration(..., true)` for that preview. With `true` it skips Friday and Saturday and counts the start day, so it will not match the server. Pass `false`.
- [ ] In the task details page, fill the assignee's schedule fields (`internalRequestForm`) from the task. They start empty today, so an assignee who enters only a duration would clear the requester's end date.
- [ ] Decide with the backend whether that assignee form should count working days or calendar days. Today it counts working days, while create counts calendar days.

The internal request list and the details page already display `startDate` and `endDate`, so they need no change.

## 8. Mobile checklist

- [ ] If the app creates internal requests, add both fields, using the rules in sections 1 and 3.
- [ ] Handle `null` dates, and `timeDuration` equal to `0`.
- [ ] Handle a request that is **New** and already has dates. Check any screen that treats "has an end date" as "already started".
- [ ] If the app calls take-action, follow section 6 so that it does not clear the end date.
- [ ] Send the `X-Timezone` header (for example `Africa/Cairo`) if you ever send a date with a time zone instead of `YYYY-MM-DD`.
