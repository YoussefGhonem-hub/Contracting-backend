# 2D Rendering — Integration Guide

## What this feature is

Per project, you can create **folders**. Each folder has a **cover image** and holds
**multiple files** (images, PDFs, or any other file type). This is the exact same shape as
the existing **3D Rendering** feature — same behavior, same rules, just a separate set of
tables/endpoints so 2D and 3D content never mix.

If you've already integrated 3D Rendering, 2D is a drop-in copy: swap `3d-folders` for
`2d-folders` in the URL and you're done — every field, every error case, every auth rule is identical.

---

## Auth

All endpoints require a Bearer JWT (`Authorization: Bearer <token>`).

- **Read endpoints** (`GET`): any authenticated user.
- **Write endpoints** (create/update/delete folder, add/delete files): only the **project's
  manager** (the engineer flagged `IsProjectManager` on that project) or a `SuperAdmin`/`Admin`.
  Anyone else gets `403 Forbidden`.

---

## Base route

```
/api/projects/{projectId}/2d-folders
```

---

## 1. List folders in a project

```
GET /api/projects/{projectId}/2d-folders
```

**Response `200 OK`:**
```json
[
  {
    "id": "3f9a1c2e-....",
    "title": "Ground Floor Plans",
    "coverUrl": "https://sole-system.s3.eu-north-1.amazonaws.com/...&X-Amz-Signature=...",
    "imageCount": 4,
    "updatedAt": "2026-08-20T10:15:00Z"
  }
]
```

`coverUrl` is a time-limited pre-signed S3 URL, generated fresh on every call — don't cache it
long-term. `imageCount` is the number of files currently in the folder (soft-deleted files excluded).

---

## 2. Get one folder with all its files

```
GET /api/projects/{projectId}/2d-folders/{folderId}
```

**Response `200 OK`:**
```json
{
  "id": "3f9a1c2e-....",
  "title": "Ground Floor Plans",
  "coverUrl": "https://....",
  "imageCount": 2,
  "updatedAt": "2026-08-20T10:15:00Z",
  "images": [
    {
      "id": "a1b2c3d4-....",
      "fileName": "plan-v1.pdf",
      "extension": ".pdf",
      "fileSize": 245678,
      "url": "https://....",
      "uploadedAt": "2026-08-20T09:00:00Z"
    },
    {
      "id": "e5f6a7b8-....",
      "fileName": "render.jpg",
      "extension": ".jpg",
      "fileSize": 88231,
      "url": "https://....",
      "uploadedAt": "2026-08-20T09:05:00Z"
    }
  ]
}
```

Despite the field name `images`, this list holds **any file type** you upload — PDFs, docs,
whatever — there's no extension/content-type restriction.

`404` if the folder doesn't exist (or belongs to a different project).

---

## 3. Create a folder

```
POST /api/projects/{projectId}/2d-folders
Content-Type: multipart/form-data

Title: "Ground Floor Plans"
CoverImage: <file>   (optional)
```

**Response `200 OK`:** same shape as a list item (see §1), `imageCount: 0`.

**Errors:** `403` if you're not the project manager/admin, `404` if the project doesn't exist.

---

## 4. Update a folder (rename and/or replace cover)

```
PUT /api/projects/{projectId}/2d-folders/{folderId}
Content-Type: multipart/form-data

Title: "New name"     (optional — omit to keep the current title)
CoverImage: <file>    (optional — omit to keep the current cover)
```

Uploading a new `CoverImage` deletes the old one from storage. **Response `200 OK`:** updated folder (§1 shape).

---

## 5. Delete a folder

```
DELETE /api/projects/{projectId}/2d-folders/{folderId}
```

Deletes the folder **and all its files** (S3 objects removed too). **Response `204 No Content`.**

---

## 6. Add files to a folder (supports multiple files in one call)

```
POST /api/projects/{projectId}/2d-folders/{folderId}/images
Content-Type: multipart/form-data

files: <file1>
files: <file2>
files: <file3>
```

Send the `files` field multiple times (standard multipart repeated-field convention) to upload
several files at once — images, PDFs, anything.

**Response `200 OK`:** array of the newly added files, same shape as `images` items in §2.

**Errors:** `400` if no files were sent, `404` if the folder doesn't exist.

---

## 7. Delete one file from a folder

```
DELETE /api/projects/{projectId}/2d-folders/{folderId}/images/{imageId}
```

**Response `204 No Content`.**

---

## Error responses

Standard shape used across the rest of this API:

| Status | Meaning |
|---|---|
| `400` | Validation error (e.g. no files sent to §6) |
| `401` | Not authenticated |
| `403` | Authenticated, but not the project manager/admin (write endpoints only) |
| `404` | Project / folder / file not found |

---

## Notes

- A folder's cover and every file inside it are stored in S3; all URLs returned by the API are
  **pre-signed and expire** — always fetch fresh URLs from these endpoints rather than persisting
  them client-side.
- Deleting a folder or a file is a soft-delete in the database (recoverable by support if needed)
  but a **hard delete** in S3 — the underlying file is gone for good.
- This is a brand-new feature (separate tables from 3D) — no existing data or endpoints were changed.
