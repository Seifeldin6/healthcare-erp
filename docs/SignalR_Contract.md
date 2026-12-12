# SignalR Contract

The API has two SignalR hubs. Both use the standard ASP.NET Core SignalR protocol (JSON), so any official client works: `@microsoft/signalr` for web, `signalr_netcore` for Flutter, `Microsoft.AspNetCore.SignalR.Client` for .NET. The hubs are not versioned under `/api/v1`; a breaking change to a hub would be released as a new hub path next to the old one.

| Hub | Path | Purpose |
|---|---|---|
| `ConsultationHub` | `/hubs/consultation` | Live chat, read receipts, video-call and prescription events of one consultation |
| `NotificationHub` | `/hubs/notifications` | Real-time delivery of the user's notification inbox |

REST remains the source of truth: a hub only pushes what was already stored (chat history `GET /api/v1/consultations/{id}/messages`, inbox `GET /api/v1/core/notifications`). After a reconnect, a client reloads history over REST instead of expecting replayed events.

## Connecting

1. Sign in over REST and keep the access token (15 minutes) and the refresh token.
2. Connect with the access token:
   - WebSockets and Server-Sent Events: the token travels in the query string as `access_token` (the browser cannot set headers). The server reads the query token only for paths under `/hubs`.
   - Long polling and any client that can set headers: the `Authorization: Bearer <token>` header also works.
   - With the official clients, set `accessTokenFactory` / `AccessTokenProvider`; it is called for every connection attempt, so return a fresh token (refresh first when the current one expires within a minute).
3. Allowed origins for browsers follow the REST CORS rules (`Cors:AllowedOrigins`); credentials are allowed.

Authentication is mandatory: both hubs are `[Authorize]`. An anonymous negotiate request answers `401` with the REST error envelope, see [API_Error_Catalog.md](API_Error_Catalog.md). A queue display device key (task 15b) is not an access token: sent as `access_token` or as a bearer token it is refused with `401` like any invalid token; waiting-room screens poll the REST device feed instead.

### Session lifetime and revocation

- The connection is closed by the server when the access token expires (`CloseOnAuthenticationExpiration`). The client should refresh the token over REST and reconnect with automatic reconnect plus a fresh `accessTokenFactory`.
- Every connection start and every method invocation re-checks the session: the user must exist and be active, the security stamp in the token must still match, and the tenant must be active. A failed check aborts the connection and the invocation fails with the `HubException` message `Your session is no longer valid. Please sign in again.`
- A connection also belongs to the sign-in session of its token (the `sid` claim). Ending that session (logout, remote sign-out from the session list, a revoked device, an idle expiry) closes the session's own connections only, immediately on the instance that handled it, and the same revalidation catches the others. No hub event announces it: the client learns from the closed connection and `401 SESSION_REVOKED`.
- Revocation (user or tenant deactivated, role, tenant or password change) closes the user's open connections immediately on the instance that handled the change, and within `Auth:HubRevalidationSeconds` (default 30, range 5 to 300) on other instances. A client that sees its connection closed with no network problem should call REST: `401 SESSION_REVOKED` means sign in again, `401 SESSION_EXPIRED` means refresh.
- With several API instances (`Cache:Provider` = `Redis`) hub messages go through the shared Redis backplane, so events reach clients connected to any instance.

## Errors

Hub methods do not return `ErrorResponse`. A refused invocation throws a `HubException`; the client's `invoke` promise rejects with an error whose message is the text below. Messages are English, stable, and meant for developers; clients localize their own wording and branch on the method and on the REST state, not on the text. A method that fails never closes the connection, except the session-invalid case.

## `/hubs/consultation`

The room id (`chatRoomId`) comes from `GET /api/v1/consultations/{id}` (`chatRoomId`). A room exists once the consultation is paid. SignalR groups are named by the room id.

Participant rule used by every method: the caller is the **patient** of the consultation (`patient_id` claim equals the consultation's patient) or the **consultant** (consultant, pharmacist or doctor role whose user owns the consultation's consultant profile). Everyone else, including every admin role and SuperAdmin, is refused with `Access denied.`: chat is private to the two participants.

### Methods (client to server)

| Method | Arguments | Result | Authorization and behavior |
|---|---|---|---|
| `JoinRoom` | `chatRoomId: uuid` | none | Participant only. Adds the connection to the room group, then sends `JoinedRoom` to the caller. |
| `LeaveRoom` | `chatRoomId: uuid` | none | Removes the connection from the room group. No data is returned. |
| `SendMessage` | `chatRoomId: uuid`, `messageContent: string or null`, `messageType: string`, `attachmentUrl: string or null` | none | Participant only; the room must be open and the consultation in progress (paid, not completed, cancelled, rejected or expired). Content or attachment is required (content at most 4000 characters). The sender role comes from the token; a client can never send as `System`. `messageType` is ignored except that `SystemNotice` is refused: a message without attachment is `Text`, and with an attachment the server sets `Image`, `Video`, `VoiceNote` or `File` from the file. `attachmentUrl` is the `attachmentUrl` returned by the upload endpoints (`/api/v1/consultations/{id}/attachments/{fileId}`) or the bare file id; it must be the sender's own confirmed upload to this consultation and can be attached once. A file still being scanned is accepted and shows its state in `attachment.status`; a rejected or unconfirmed file is refused. The same rules apply to `POST /api/v1/consultations/{id}/messages`, which also accepts a client-generated message id for offline queues. The stored message is broadcast to the room as `ReceiveMessage`. Messages are part of the medical record and are never edited or deleted. |
| `MarkMessagesDelivered` | `chatRoomId: uuid` | none | Participant only. Records delivery of the other participant's messages that were not delivered yet and broadcasts `MessagesDelivered`. Does nothing when there is nothing new. REST: `POST /api/v1/consultations/{id}/messages/delivered` with optional `upToMessageId`. |
| `MarkMessagesRead` | `chatRoomId: uuid` | none | Participant only. Marks the other participant's unread messages as read (and delivered) and broadcasts `MessagesRead`. Does nothing when there is nothing unread. REST: `POST /api/v1/consultations/{id}/messages/read` with optional `upToMessageId`. |
| `StartTyping` | `chatRoomId: uuid` | none | Only on a connection admitted by `JoinRoom`. Sends `UserTyping` with `isTyping: true` to the other members of the room (never back to the caller). Calls within 800 ms of the previous one are ignored. Typing is not stored and has no REST form. |
| `StopTyping` | `chatRoomId: uuid` | none | Same rules; sends `UserTyping` with `isTyping: false`. |

Refusals (`HubException` messages):

| Message | When |
|---|---|
| `Chat room not found.` | The room id does not exist. |
| `Consultation not found.` | The room's consultation does not exist. |
| `Access denied.` | The caller is not a participant of the consultation, or the role cannot take part in chat; for `StartTyping`/`StopTyping`, the connection did not join the room. |
| `A message can be at most 4000 characters.` | `SendMessage` with longer content. |
| `A message with this id already exists.` | Only through REST with a reused client message id (`409 DUPLICATE_RESOURCE`). |
| `Message content or attachment is required.` | `SendMessage` with neither content nor attachment. |
| `Chat room is closed.` | The room is read-only (the consultation ended). |
| `Chat is closed for this consultation.` | The consultation is not in the paid, in-progress state. |
| `Attachments must be files uploaded to this consultation.` | `attachmentUrl` is not the sender's own confirmed upload to this consultation, is rejected or unconfirmed, or is already attached to a message. |
| `System notices cannot be sent by participants.` | `messageType` is `SystemNotice`. |
| `Unauthorized: missing user identifier.` | The token has no user id (should not happen with a valid token). |
| `Your session is no longer valid. Please sign in again.` | The session check failed; the connection is aborted. |

### Events (server to client)

| Event | Sent to | Payload |
|---|---|---|
| `JoinedRoom` | The caller of `JoinRoom` | `{ chatRoomId: uuid, isReadOnly: bool }` |
| `ReceiveMessage` | Everyone in the room, including the sender | `{ id, chatRoomId, senderUserId, senderRole, messageType, messageContent, attachmentUrl, isRead, sentAtUtc, status, deliveredAtUtc, readAtUtc, attachmentFileId, attachment }` (`senderRole` is `Patient`, `Consultant`, `Pharmacist`, `Doctor` or `System`; `status` is `Sent`, `Delivered` or `Read`; `attachment` is null or `{ fileId, kind, fileName, contentType, sizeBytes, status, rejectionCode, durationSeconds, hasThumbnail, hasPreview }`; times are ISO 8601 UTC). The payload never carries a download link: links expire within minutes, so clients call `GET /api/v1/consultations/{id}/attachments/{fileId}` when they show the file. |
| `MessagesDelivered` | Everyone in the room | `{ chatRoomId, deliveredToUserId, markedCount, deliveredAtUtc, upToMessageId }`; the sender's messages show `Delivered`. |
| `MessagesRead` | Everyone in the room | `{ chatRoomId, readByUserId, markedCount, readAtUtc, upToMessageId }` |
| `UserTyping` | The other members of the room | `{ chatRoomId, userId, senderRole, isTyping, atUtc }`; clients hide the indicator after a few seconds without a new event. |
| `AttachmentStatusChanged` | Everyone in the room | `{ consultationId, chatRoomId, fileId, status, rejectionCode, processedAtUtc }`; sent when the media worker finished a file of this consultation (`Ready`, `Rejected` or `Failed`). Delivered through the outbox, so it can arrive a few seconds after the change; a client that missed it reads the file over REST. |
| `VideoCallStarted` | Everyone in the room | `{ videoSessionId, consultationId, provider, status, startedAtUtc }` (`provider` is `Jitsi` or `JaaS`) |
| `IncomingVideoCall` | Everyone in the room | Same payload as `VideoCallStarted`; use it to ring the patient. |
| `VideoCallEnded` | Everyone in the room | `{ consultationId, videoSessionId, status, endedAtUtc, durationSeconds }`; sent when the consultant ends the call, starts a new one (for the replaced session), cancels, or issues the prescription, and when the patient cancels. `status` is the consultation status after the change (`ActiveChat`, `InVideoCall`, `Cancelled` or `Completed`). Hang up on it. |
| `PrescriptionIssued` | Everyone in the room | `{ prescriptionId, prescriptionNumber, consultationId, issuedAtUtc, isChatClosed: true }`; the consultation is complete and the room becomes read-only. |

The video events carry neither the room nor a token. On `IncomingVideoCall` the patient app calls `POST /api/v1/consultations/{id}/join-video` and joins Jitsi with the returned `serverUrl`, `roomName` and `token` (a participant-specific Jitsi JWT, valid only for that room and for a few minutes); the consultant already received its own token from `start-video`. A client that reconnects after the token expired calls `join-video` again.

Only members of the room group receive room events, and a connection becomes a member only through a successful `JoinRoom`. A client that was never admitted receives nothing.

### Typical flow

1. Patient pays; both sides read `chatRoomId` from the consultation detail.
2. Both connect to `/hubs/consultation` and call `JoinRoom(chatRoomId)`.
3. While composing, `StartTyping`/`StopTyping`; the other side receives `UserTyping`.
4. `SendMessage` from either side; both receive `ReceiveMessage`. For a file: request an upload link, upload directly to storage, confirm, then send its `attachmentUrl`; the room later receives `AttachmentStatusChanged` (see `docs/API_Integration_Guide.md`, chat attachments).
5. The receiving app calls `MarkMessagesDelivered` when the message arrives and `MarkMessagesRead` when it is shown; the sender receives `MessagesDelivered` and `MessagesRead`.
6. Older messages: `GET /api/v1/consultations/{id}/messages/history?limit=50`, then `before=<nextBefore>` until `hasMore` is false.
7. The consultant starts video over REST; the room receives `VideoCallStarted` and `IncomingVideoCall`; the patient calls `join-video` for its token; later `VideoCallEnded`.
8. The consultant issues the prescription over REST; the room receives `PrescriptionIssued`, `SendMessage` is refused from then on, and a reconnect shows `isReadOnly: true` in `JoinedRoom`.
9. Cancellation, rejection and expiry close the room the same way (the next `SendMessage` is refused). History and files stay readable to both participants.

## `/hubs/notifications`

One group per user, `user:{userId}`; the server adds every connection to its owner's group when it connects. There are no client methods: the hub is receive-only, so there is nothing a client can invoke to read another user's notifications.

| Event | Sent to | Payload |
|---|---|---|
| `ReceiveNotification` | Only the notification's recipient (all of their connections) | `{ id, recipientUserId, type, title, message, metadataJson, isRead, readAtUtc, createdAtUtc }` |

`type` is one of: `BOOKING_CONFIRMED`, `BOOKING_RESCHEDULED`, `BOOKINGS_SWAPPED`, `BOOKING_CANCELLED`, `BOOKING_NO_SHOW`, `REFUND_PENDING`, `REFUND_APPROVED`, `PAYMENT_REQUIRES_MANUAL_REVIEW`, `CONSULTATION_REQUESTED`, `CONSULTATION_ACCEPTED`, `CONSULTATION_FEE_CHANGED`, `CONSULTATION_REJECTED`, `CONSULTATION_CONFIRMED`, `CONSULTATION_CANCELLED`, `CONSULTATION_EXPIRED`, `SUBSCRIPTION_UPDATED`, `SUBSCRIPTION_RENEWAL_DUE`, `SUBSCRIPTION_EXPIRED`, `REFUND_STUCK`, `CONSULTANT_STATUS_UPDATED`, `PAYOUT_PAID`, `PAYOUT_FAILED`, `PAYOUT_ACCOUNT_CHANGED`, `REPORT_READY`, `BOOKING_REMINDER`, `WAITLIST_SLOT_OFFERED`, `FEEDBACK_REQUESTED`, `SCHEDULE_BLOCK_CONFLICT`. `metadataJson` is a JSON string with the ids needed to open the target screen. The platform billing types (task 10) go to the tenant's admins (and, for `SUBSCRIPTION_RENEWAL_DUE` and `SUBSCRIPTION_EXPIRED`, to every SuperAdmin): `SUBSCRIPTION_UPDATED` carries `{ targetType: "Tenant", targetId, changeKind, modules: [{ module, state, paidThroughUtc }], reason }` (tenants only since task 12), `SUBSCRIPTION_RENEWAL_DUE` `{ tenantId, module, paidThroughUtc, daysBefore }`, `SUBSCRIPTION_EXPIRED` the same shape as the tenant `SUBSCRIPTION_UPDATED`. The consultant types (task 12) go to the consultant: `CONSULTANT_STATUS_UPDATED` `{ consultantProfileId, accountStatus, reason }` (replaces the consultant `SUBSCRIPTION_UPDATED`), `PAYOUT_PAID` and `PAYOUT_FAILED` `{ payoutId, amount, currency, status }`, `PAYOUT_ACCOUNT_CHANGED` `{ maskedSuffix, method }`. `REPORT_READY` (task 14) goes to the recipient of a scheduled report export with `{ exportId, reportKey }`; the client fetches a download link from `GET /api/v1/reports/exports/{exportId}/download` (no report data travels in the notification). Task 15 types: `BOOKING_REMINDER` to the patient with `{ bookingId, hospitalCenterId, scheduledStartUtc, confirmToken, cancelToken, tokensExpireAtUtc, confirmUrl, cancelUrl }` (post a token to `POST /api/v1/hospital-bookings/booking-links/confirm` or `/cancel`, or use `POST /bookings/{id}/confirm-attendance` in the app); `WAITLIST_SLOT_OFFERED` to the patient with `{ waitlistEntryId, slotId, bookingId, hospitalCenterId, slotStartUtc, offerExpiresAtUtc }` (pay with `POST /bookings/online` before the offer expires); `FEEDBACK_REQUESTED` to the patient with `{ bookingId, hospitalCenterId }`; `SCHEDULE_BLOCK_CONFLICT` to the tenant's admins and reception and to the doctor with `{ blockId, hospitalCenterId, doctorUserId, bookingIds }`. No hub method or event was added; the waiting-room queue display is a polled REST feed (`GET /api/v1/hospital-bookings/queue-display`, queue numbers only), not a hub event (decision recorded in the task 15 report). Guardian copies (task 16b, additive): every booking type sent to a patient (`BOOKING_CONFIRMED`, `BOOKING_REMINDER`, `BOOKING_RESCHEDULED`, `BOOKINGS_SWAPPED`, `BOOKING_CANCELLED`, `BOOKING_NO_SHOW`, `WAITLIST_SLOT_OFFERED`, `FEEDBACK_REQUESTED`, and `REFUND_APPROVED` of a hospital booking) is also sent to every guardian with an open family link to that patient, with the same `type`, `title` and metadata plus `dependentPatientId`; only `message` differs and names the child by first name. A client opens the target with `dependentPatientId` (for example `GET /bookings/{bookingId}` works for the guardian, `POST /bookings/online` takes `dependentPatientId`). Consultation guardian copies (task 26b, additive): for a consultation a guardian requested for a dependent child, `CONSULTATION_ACCEPTED`, `CONSULTATION_FEE_CHANGED`, `CONSULTATION_REJECTED`, `CONSULTATION_CONFIRMED`, `CONSULTATION_CANCELLED` and `CONSULTATION_EXPIRED` go to the child's inbox and to every guardian with an open link, the same way (metadata plus `dependentPatientId`, the child's first name in `message` only); only the acting guardian (the sender, `actingGuardianPatientId` on the consultation) can open, pay, chat and join the call, so another guardian's client shows the notification without the action. An adult's own consultation is never copied to a guardian. The consultation hub (`/hubs/consultation`) and its events are unchanged: the acting guardian joins and sends with its own token exactly like a patient, and other guardians, the child record and SuperAdmin are refused (`HubException` "Access denied."). Notification text is English; clients localize by `type`.

The notification is stored before it is pushed, so a missed push (offline client, failed delivery) is never lost: the inbox and `GET /api/v1/core/notifications/unread-count` are authoritative. The same notification is also delivered on the external channels the user enabled (push, email, and SMS or WhatsApp for non-sensitive types) by the delivery worker after the commit, from generic server-side templates: push carries only the title `New notification` plus `type` and `notificationId`, never the title or message above (see `docs/Architecture.md` section 7.1). No new hub event was added.

## Testing

`backend/tests/Erp.Tests/Integration/SignalRClientTests.cs` runs the real SignalR client package against the API: connect with a token, join only an own room, send and receive, read receipts, the closing of the room after the prescription, a stranger refused, anonymous clients refused, and a revoked session closing an open connection. `backend/tests/Erp.Tests/Media/ChatExperienceTests.cs` covers typing (refused for a connection outside the room), delivery receipts and `AttachmentStatusChanged`.
