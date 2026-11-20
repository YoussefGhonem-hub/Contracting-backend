# Public Printable Request Reports — Mobile Integration Guide

> **Audience:** mobile developer.
> Every request type in the system has a **public printable report** that shows the full
> request details plus **two signatures**: the creator (who submitted the request) and the
> engineer who approved / rejected it. These reports work **without login** — access is by
> the unguessable request GUID (same approach as the existing public daily site reports).

---

## 1. Base URLs

| | URL |
|---|---|
| API base | `http://solefineworks-001-site3.ltempurl.com` *(same as the main app — replace when the host changes)* |
| Web app base | wherever the Angular app is hosted (same origin the dashboard runs on) |

No `Authorization` header is required for anything in this document.

---

## 2. Two ways to integrate

### Option A — open the public web page (recommended, zero work)

Each request has a mobile-friendly web report page. Just open it in the phone browser or an
in-app WebView / Custom Tab:

| Request type | Web page URL |
|---|---|
| Engineer Request / Internal Request | `{webBase}/request/{requestId}` |
| Labor Attendance | `{webBase}/labor/{requestId}` |
| Financial Clearance | `{webBase}/financial/{requestId}` |
| Transfer Request | `{webBase}/transfer/{requestId}` |

The page already includes:
- A4 print layout + **Print / PDF** button (works with the phone's "Save as PDF")
- **Copy Link** button
- A **QR code** that opens the same page (also printed on paper copies)
- Bilingual labels (English | العربية)
- Zoom controls on small screens
- The two signature blocks (creator + approver) with decision badge
  (Approved | معتمد / Rejected | مرفوض / Received | تم الاستلام / Pending | قيد الانتظار)

### Option B — call the JSON API and render natively

One anonymous `GET` endpoint per request type. All four return the **same envelope**:

| Request type | Endpoint |
|---|---|
| Engineer / Internal Request | `GET {apiBase}/api/EngineerRequest/public/{requestId}` |
| Labor Attendance | `GET {apiBase}/api/LaborAttendance/public/{requestId}` |
| Financial Clearance | `GET {apiBase}/api/FinancialClearance/public/{requestId}` |
| Transfer Request | `GET {apiBase}/api/TransferRequest/public/{requestId}` |

---

## 3. Response envelope (all four endpoints)

```jsonc
{
  "request":     { /* full request DTO — same shape as the authenticated GET-by-id, see §5 */ },
  "createdDate": "2026-07-14T00:13:00+00:00",   // when the request was created
  "creator":     { /* signatory — see below, never null unless data is broken */ },
  "approver":    { /* signatory — null while the request is still pending a decision */ }
}
```

### Signatory object

```jsonc
{
  "engineerId":   "guid",
  "nameEn":       "Ahmed Nabil",
  "nameAr":       "احمد نبيل",
  "position":     "Construction Manager",     // may be null
  "signatureUrl": "https://s3...X-Amz-...",    // pre-signed URL, may be NULL — see §4
  "signedDate":   "2026-07-14T00:13:00+00:00", // creation date for creator, decision date for approver
  "decision":     "Created"                    // see table below
}
```

### `decision` values

| Value | Meaning | Applies to | Suggested badge |
|---|---|---|---|
| `Created` | The creator's block — always this value | all types | (no badge) |
| `Approved` | Approved / validated / completed | Engineer, Labor, Financial | green — "Approved \| معتمد" |
| `Rejected` | Rejected | Engineer, Labor, Financial | red — "Rejected \| مرفوض" |
| `Received` | Goods receipt confirmed (transfer closed) | Transfer only | green — "Received \| تم الاستلام" |
| `Cancelled` | Transfer cancelled | Transfer only | red — "Cancelled \| ملغي" |
| *(approver is `null`)* | No decision yet | all types | amber — "Pending \| قيد الانتظار" |

---

## 4. Signature image rules (important)

1. `signatureUrl` is a **pre-signed S3 URL that expires**. Do **not** cache or store it —
   re-fetch the report every time you display it.
2. `signatureUrl` can be **null**: the user simply never drew a signature in their
   Profile → Signature screen. In this case render an **empty signing line** (for pen
   signing on paper), never a broken-image placeholder.
3. If the image URL fails to load (expired link, deleted file), fall back to the same empty
   signing line. Never show a broken-image icon.

Suggested signature block layout (matches the web report):

```
┌───────────────────────────────┐
│ REQUESTED BY · مقدم الطلب      │
│                               │
│        [signature image]      │   ← or blank space if null/failed
│  ─────────────────────────    │
│  Ahmed Nabil — احمد نبيل       │
│  Construction Manager         │
│  Date: 14 Jul 2026, 00:13     │
└───────────────────────────────┘
```

---

## 5. `request` payload per type (key fields)

The `request` object is the same DTO the authenticated `GET /api/{X}/{id}` returns.
Names below are camelCase exactly as serialized. All `nameEn`/`nameAr` pairs may
individually be null — display `nameEn || nameAr`.

### 5.1 Engineer / Internal Request (`/api/EngineerRequest/public/{id}`)

| Field | Notes |
|---|---|
| `requestTitle`, `descreption` | title + description (note the backend spelling `descreption`) |
| `requestType` | `"EngineerRequest"` or `"InternalRequest"` |
| `project`, `department`, `priority`, `status` | objects with `nameEn` / `nameAr` (+ `code` on status) |
| `engineer` | creator object (same person as envelope `creator`) |
| `assignTo` | assigned engineer or null |
| `startDate`, `endDate`, `timeDuration` | schedule |
| `specialFieldValues[]` | `{ fieldName, fieldType, value }` — dynamic form fields |
| `specialFieldItems[]` | `{ constructionItem{nameEn,nameAr}, quantity, receivedQuantity }` |
| `specialFieldListItems[]` | flat cells `{ departmentSpecialFieldId, fieldName, fieldType, rowIndex, value, listGroupKey, receivedQuantity }` — group by `listGroupKey`, column per field, row per `rowIndex` |
| `engineerRequestNotes[]` | `{ note, engineer, createdDate, attachments[] }` |
| `engineerRequestActivites[]` | `{ actionType, statusName, engineerName, createdDate }` — audit trail |
| `engineerRequestAttachments[]` | `{ fileName, fileSize, url }` |
| `receipts[]` | goods receipts `{ receiptDate, isPartialReceipt, isConfirmed, notes, receivedBy }` |

### 5.2 Labor Attendance (`/api/LaborAttendance/public/{id}`)

| Field | Notes |
|---|---|
| `requestNumber`, `siteName`, `attendanceDate`, `notes` | header info |
| `project`, `department`, `status` | lookup objects |
| `supervisor` | creator (= envelope `creator`) |
| `assignedTo` | assigned engineer or null |
| `totalAmount` | total pay for the sheet |
| `records[]` | `{ name, jobTitle, attendanceStatus, dailyRate, overtimeHours, totalAmount, notes }` |
| `attendanceStatus` values | `Present` (حاضر), `Absent` (غائب), `HalfDay` (نصف يوم), `Overtime` (إضافي) |
| `activities[]` | `{ actionType, fromStatus, toStatus, comments, engineer, createdDate }` |
| `attachments[]` | `{ fileName, url }` |

### 5.3 Financial Clearance (`/api/FinancialClearance/public/{id}`)

| Field | Notes |
|---|---|
| `clearanceNumber`, `employeeName`, `requestDate`, `notes` | header info |
| `project`, `department`, `status` | lookup objects |
| `requestedBy` | creator (= envelope `creator`) |
| `assignedTo` | assigned engineer or null |
| `advanceAmount` | العهدة |
| `total` | total spent (إجمالي المصروف) |
| `remainingAmount` | المتبقي = advance − spent |
| `items[]` | `{ code, itemName, description, value }` |
| `attachments[]` | `{ fileName, url, attachmentType }` — type ∈ Invoice / Receipt / Supporting |
| `activities[]` | same shape as labor |

### 5.4 Transfer Request (`/api/TransferRequest/public/{id}`)

| Field | Notes |
|---|---|
| `requestNumber`, `requestDate`, `notes` | header info |
| `sourceProject`, `sourceWarehouse` | from |
| `destinationProject`, `destinationWarehouse` | to |
| `requestedBy` | creator (= envelope `creator`) |
| `status` | lookup object |
| `items[]` | `{ itemCode, itemName, unit, quantity, receivedQuantity, notes }` — `receivedQuantity` is null until receipt |
| `attachments[]`, `activities[]` | same shapes as above |

---

## 6. Status display

`status` is a lookup row: `{ nameEn, nameAr, code }`. Color by keywords in `code`/`nameEn`:

| Keyword match | Color |
|---|---|
| `REJECTED`, reject / cancel | red |
| `COMPLETED`, complete / done / closed | green |
| `IN_PROGRESS`, progress / processing | blue |
| anything else (`NEW`, pending, missing information) | amber |

---

## 7. Errors

| Case | Response |
|---|---|
| Unknown / deleted request id | `404` with a ProblemDetails body (`title` = "Engineer request not found." etc.) |
| Malformed id (not a GUID) | `404` (route constraint) |
| Server issue | `500` ProblemDetails |

Show a friendly bilingual message, e.g. *"Failed to load the request report. | تعذر تحميل تقرير الطلب."*

---

## 8. Security notes

- These endpoints are `[AllowAnonymous]` **by design** — anyone holding the link can view
  the report. The GUID is unguessable, which is the same protection the existing public
  daily site reports use.
- Treat report links as sensitive: share them only with people who should see the request
  (e.g. via WhatsApp to site staff). Do not post them publicly or index them.
- Signature URLs expire on their own; nothing to clean up on the client.

---

## 9. Quick test (no auth)

```bash
curl "http://solefineworks-001-site3.ltempurl.com/api/EngineerRequest/public/<REQUEST_GUID>"
curl "http://solefineworks-001-site3.ltempurl.com/api/LaborAttendance/public/<REQUEST_GUID>"
curl "http://solefineworks-001-site3.ltempurl.com/api/FinancialClearance/public/<REQUEST_GUID>"
curl "http://solefineworks-001-site3.ltempurl.com/api/TransferRequest/public/<REQUEST_GUID>"
```

Grab any request id from the dashboard lists (each row's **Print Request** button opens
`{webBase}/{type}/{id}` — the GUID in that URL is the one to use).
