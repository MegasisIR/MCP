# Talk wire format and endpoints

Everything here was verified against live traffic from `talk.pod.ir` (SPA v3.51.3.2)
and the `podchat-browser` SDK source.

## Authentication

| Step | Call | Notes |
| --- | --- | --- |
| Sign in | browser SSO at `accounts.pod.ir/oauth2/authorize?client_id=…&response_type=code&scope=social:write` | done by the user in `dotnet run --project src/Talk.Server -- login`; sets an `access` cookie on `talk.pod.ir` |
| Exchange code | `POST /api/talk/auth/login` `{code, withCredential:true}` → `{access_token,…}` | what the web app does; not needed by this server |
| Mint a token | `GET /api/talk/auth/access?forceRefresh=true` with the `access` cookie → `{access_token, uniqueId}` | what this server uses; no password involved |
| Server config | `GET talkback2.pod.ir/api/talk/auth/configs?platform=WEB` (`Authorization: Bearer`) → `{result:{socketAddress, podSpaceUrl, platformHost, ssoUrl}}` | the socket address is read from here, not hardcoded |

`forceRefresh=true` is required. Without it the endpoint answers 200 with the token
already baked into the `access` cookie — a once-valid credential the socket rejects
with `client not authenticated`. The browser shows the same split: plain `/access`
401s once the session has rotated, then it falls back to `POST /api/talk/auth/login`.
With `forceRefresh=true` a genuinely new token is minted. The SSO refresh window is
about an hour (`tokenEXP`/`accessEXP` cookies); after it the exchange 401s and
`dotnet run --project src/Talk.Server -- login` is needed.

The token is `<serial>-<random>.<encoded-expiry>`; it is cached in
`~/.config/mcp-talk/token` (mode 0600) and re-minted from the cookies whenever the
cache is missing. A cached token the socket rejects is invalidated and re-minted once
before the error surfaces (`client()` in `src/talk.ts`).

## Socket handshake

Socket: `wss://msg1.pod.ir/ws` (from the config endpoint).

1. Server sends `{type:0, content:"<seed>"}` — informational.
2. Client sends `{type:2, content:JSON.stringify({deviceId, appId:"POD_SSO:<ms>"})}`.
   The server answers `{type:2, content:"<numeric device id>"}`.
3. Every chat request is sent as
   `{type:3, peerName:"chat-server", ttl:10000, messageId:<n>, content:JSON.stringify(inner)}`
   where `inner` is
   `{type:<VO>, uniqueId:<uuid>, token, tokenIssuer:1, agentName, agentVersion, typeCode:"default", ownerId:1, …}`.
4. Responses arrive as `outer.type === 3` with `inner.type` set. **The server echoes
   `uniqueId`**, which is how responses are correlated. Errors come back as
   `inner.type === 999` with `content:{message, code}`.
5. `{type:6}` is the keep-alive; the app sends it every ~10s.

## Request types used

| Operation | `type` | `subjectId` | `content` |
| --- | --- | --- | --- |
| User info (handshake) | 23 | — | — |
| Threads | 14 | — | `{"archived":false,"count":25,"offset":0}` |
| History | 15 | threadId | `{"count":20,"offset":0,"order":"desc"}` |
| Contacts search | 13 | — | `{"query":"Sa","size":20,"offset":0}` |
| Participants | 27 | threadId | `{"count":50,"offset":0}` |
| Search messages | 105 | — | `{"query":"…","size":20,"offset":0}` |
| Message reactions | 242 | threadId | `{"messageId":N,"sticker":null,"count":50,"offset":0}` |
| Send message | 2 | threadId | text; plus `messageType:"1"`, `metadata:"{}"` |
| Reply | 2 | threadId | text; `metadata` carries `{"replyInfo":{repliedToMessageId, …}}` |
| Edit | 28 | **messageId** | new text; `messageType:1` |
| Delete | 29 | **messageId** | `{"deleteForAll":false}` |
| Forward | 22 | target threadId | `[messageId]` |
| Add reaction | 239 | threadId | `{"messageId":N,"reaction":3}` |
| Remove reaction | 241 | threadId | `{"reactionId":N}` |
| Create thread | 1 | — | `{title, type, invitees:[{id,idType}], message:{text}}` |
| Add participants | 11 | threadId | `[{id,idType}]` |
| Remove participant | 18 | threadId | `[participantId]` |
| Leave thread | 9 | threadId | `{}` |
| Mute / unmute | 19 / 20 | threadId | `{}` |
| Archive / unarchive | 223 / 224 | threadId | `{}` |
| Add contacts | 200 | — | `[{username, cellphoneNumber, firstName, lastName}]` |
| Block / unblock | 7 / 8 | userId | `{}` |

`invitees[].idType`: `1` sso id, `2` contact id, `3` cellphone, `4` username,
`5` chat user id, `6` core user id. `type` for a new thread: `0` normal,
`1` owner group, `2` public group, `8` channel.

## Response shapes

- **Threads** (`14`): an array of `{id, title, group, time, unreadCount, lastMessage, lastMessageVO, image, description}`.
- **History** (`15`): an array of message objects `{id, uniqueId, previousId, message, messageType, time, timeNanos, edited, editable, deletable, participant:{id, coreUserId, ssoId, name, username}, metadata, replyInfo}`.
- **Participants** (`27`): an array of participant objects with `id`, `coreUserId`, `name`, `username`.
- **Contacts** (`13`): an array of `{id, userId, firstName, cellphoneNumber, uniqueId, hasUser, linkedUser:{coreUserId, username, nickname, name}}`.
- **User info** (`23`): `{id, coreUserId, ssoId, firstName, lastName, name, cellphoneNumber, email, username, image}`.

## Message types (`messageType`)

Straight from the SDK's `chatMessageTypes` map — these are **not** a plain enum,
and a wrong value is accepted silently and renders as a broken bubble:

| Type | Meaning | | Type | Meaning |
| --- | --- | --- | --- | --- |
| 1 | text | | 8 | PodSpace video |
| 2 | voice | | 9 | PodSpace sound |
| 3 | picture (legacy upload) | | 10 | PodSpace voice |
| 4 | video | | 11 | PodSpace file |
| 5 | sound | | 12 | link |
| 6 | file (legacy upload) | | 16 | location |
| 7 | PodSpace picture | | | |

## Uploading a picture

1. `POST https://podspace.pod.ir/api/usergroups/{userGroupHash}/images`
   (`userGroupHash` comes from the thread object), `Authorization: Bearer <token>`,
   `multipart/form-data` with `file`, plus `filename`, `originalFileName`,
   `fileSize`, `threadId`, `uniqueId`.
2. Response: `{result:{hash, name, type, parentHash, size, actualHeight, actualWidth}}`.
3. Send `type:2` (MESSAGE) with `messageType:"7"` and metadata
   `{name, fileHash, file:{name, fileHash, hashCode, parentHash, size, actualHeight, actualWidth, link}}`,
   where `link` is `https://podspace.pod.ir/api/v2/images/<hash>?checkUserGroupAccess=true`.
4. The link needs the same bearer token to fetch; `content` carries the caption.

Verified: the message lands as type 7 and the link downloads 200 (the server
re-encodes PNG to JPEG).

## Response shapes worth remembering

`MESSAGE` (type 2) answers with the new message id as a **bare string** — `"14148748420"`,
not `{id: …}` and not a number. Parsing it as an object yields `undefined` even
though the message was sent.

## Not exposed yet

Uploads go to `POST https://podspace.pod.ir/api/files` (or `…/api/v2/images/`) with
`Authorization: Bearer <token>`, and the resulting file hash is sent as a `MESSAGE`
with `messageType` 2 (file), 5 (image), 6 (video) or 3 (voice) and metadata pointing
at the hash. Voice/video calls use a separate WebRTC signalling channel
(`async-webrtc.pod.ir`) and are out of scope.
