# Bilingual Notifications: Required Web & Mobile Changes

## Why

Notifications used to arrive in the **sender's** language, or in hard-coded English. For example, an
Arabic-speaking engineer got English pushes whenever an English-speaking team lead acted on their
request.

The backend now stores every notification in **both English and Arabic** and chooses the language
**for the recipient**:

| Where the user sees it | Language used | Decided by |
|---|---|---|
| Push notification (FCM) on a device | Language the device registered its FCM token with | `Accept-Language` sent with `POST /api/Auth/fcm-token` |
| Notification list / bell / details (API) | Language of the request that reads the list | `Accept-Language` sent with `GET /api/Notification/...` |

The backend does this only if the clients send their current language. **Neither the web app nor
the mobile app sends it today**, so every user still gets English until the changes below are made.

---

## Backend contract (already implemented)

### 1. `Accept-Language` header

- Values: `ar` or `en`. Region variants such as `ar-EG` or `en-US` also work. Anything else, or no
  header, falls back to **English**.
- Send it on **every** API request. Besides notifications, the backend's own messages (validation
  and error messages) will then also come back in the user's language.

### 2. `POST /api/Auth/fcm-token` (body: the token as a JSON string, unchanged)

- The backend saves the request's `Accept-Language` **with the token**. Every push to that device
  then uses that language.
- **Calling it again with the same token is now a success (`200`)** and updates the saved language.
  Before, it returned an error (`"Could not generate token request."`). Re-registering is how a
  client reports a language switch.
- Each device has its own language. A user with an Arabic phone and an English browser gets each
  push in the right language.

### 3. Notification read endpoints

The `title` and `body` fields are returned in the request's `Accept-Language`. The response shape is
**unchanged**: no new fields, no client-side mapping needed.

- `GET /api/Notification/me`
- `GET /api/Notification/{notificationId}`
- `GET /api/Notification/engineer/{engineerId}`

> Notifications created **before** this release were stored in one language only. They keep showing
> in the language they were written in. Only new notifications switch language.

### 4. Push payload (FCM)

The `notification.title` and `notification.body` fields are already in the device's language. The
`data` keys (`RequestId`, `DepartmentId`, `ChatGroupId`, `EngineerId`, `Type`) are unchanged.

---

## Required changes: Web (Angular, `sole_agent`)

### W1. Send `Accept-Language` on every request

**File:** `src/app/auth/interceptors/auth.interceptor.ts` → `buildRequest(...)`

- Add `Accept-Language: <current app language>` to the headers. The language is stored in
  `localStorage['app_language']` (`'ar' | 'en'`, default `'en'`).
- Read the language **each time a request is built**, not once at startup, so a language switch
  applies to the very next request.
- Read it straight from `localStorage`, or from a small exported helper function. **Do not
  `inject(TranslationService)` in the interceptor**: its constructor makes HTTP calls, which can
  cause a circular-injection error (NG0200).
- `buildRequest` currently returns the request unchanged when there are no headers. With this header
  there is always at least one, so always clone the request.
- `Accept-Language` is a CORS-safelisted header, so it does not trigger extra preflight requests.

### W2. Re-register the FCM token when the language changes

**File:** `src/app/auth/services/auth.service.ts` (`syncFCMToken` / `doSyncFCMToken` / `saveFCMToken`)

- In `saveFCMToken`, on success, also save the language the token was sent with, for example in
  `localStorage['fcm_token_language']`.
- In `doSyncFCMToken`, treat the token as **unchanged** only if it is the same token **and**
  `fcm_token_language` equals the current app language. Otherwise send it again.
- In `clearAuth()`, also remove `fcm_token_language`.

### W3. React to the language switch

When `TranslationService.language$` emits a **new** value (skip the first emission and use
`distinctUntilChanged()`):

| File | Action |
|---|---|
| `src/app/shared/components/navbar/navbar.component.ts` | Call `authService.syncFCMToken()` **and** `loadNotifications()` so the bell shows the new language at once |
| `src/app/features/notifications/notifications-page/notifications-page.component.ts` | Call `refresh()` |
| `src/app/client/layout/client-layout.component.ts` | Call `authService.syncFCMToken()` |

Do this in the components, **not** inside `AuthService`. Injecting `TranslationService` into
`AuthService` risks the same circular dependency as in W1.

### W4. Nothing to change in

- `firebase.service.ts` (foreground and service-worker display): the payload is already in the
  right language.
- The notification models and templates: same fields, same shape.

---

## Required changes: Mobile app

### M1. Send `Accept-Language` on every request

Add the header in the app's central HTTP client or interceptor (Dio interceptor, OkHttp/Alamofire
interceptor, axios interceptor, and so on).

- The value is the language the user picked **in the app** (`ar` / `en`), **not** the phone's system
  language, unless the app simply follows the system language.
- Read it per request so a switch applies immediately.

### M2. Register the FCM token with the language

1. **After login** and **on every app start** (already done today), call
   `POST /api/Auth/fcm-token` with the `Accept-Language` header from M1.
2. **When the user changes the app language**, call `POST /api/Auth/fcm-token` **again with the same
   token**. The `200` response confirms the new language is saved.
3. **When FCM rotates the token** (`onTokenRefresh`), register the new token as today. It must also
   carry the header.
4. Optional: save locally the language the token was last registered with. On app start, register
   again if it differs from the current language. This covers a switch made while offline or a
   failed call.
5. On **logout**, keep calling `DELETE /api/Auth/fcm-token` as today.

> Until a device registers again, the backend has no saved language for it and sends pushes in
> **English**. Existing installs therefore switch to Arabic pushes once the updated app is opened
> and registers.

### M3. Reload the notification list after a language switch

Reload `GET /api/Notification/me` (and the unread count if it is on screen) so existing notifications
show in the new language.

### M4. Nothing to change in

- Displaying pushes: `notification.title` and `notification.body` are already translated.
- Handling taps on pushes: the `data` keys are unchanged.

---

## Test checklist (web and mobile)

1. User A sets the app to **Arabic**. User B (English) assigns a request to User A.
   - A's push arrives in **Arabic**, and A's notification list shows it in **Arabic**.
2. User A switches to **English** and reloads the list.
   - The same notification now shows in **English**.
3. User B acts again.
   - A's push now arrives in **English**: the device registered again after the switch.
4. The same user is logged in on two devices, one Arabic and one English.
   - Each device gets the push in its own language. The list shows **one** entry, not two.
5. Check every request type: Engineer Request, Internal Request, Financial Clearance, Labor
   Attendance, plus Chat ("added to group", "sent an image") and Variation Order approve/reject.
6. Pushes about requests that include a request number, comments or a project name show those
   values unchanged inside the translated sentence.
7. A notification created **before** the release still shows, in its original language.

---

## Backend reference (for reviewers)

- `NotificationLog`: new `TitleAr` and `BodyAr` columns. `Title` and `Body` hold English.
- `UserDeviceToken`: new `Language` column (`ar` / `en`).
- Migration: `20261215094139_AddBilingualNotifications`. It adds three nullable columns only, with
  no data changes.
- Messages that were hard-coded English (Financial Clearance, Labor Attendance, Transfer, Chat,
  Variation Orders) are now resource keys in `SharedResources.En.resx` and `SharedResources.Ar.resx`.
