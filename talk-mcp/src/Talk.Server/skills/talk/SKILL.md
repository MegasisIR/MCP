---
name: talk
description: Use when working with POD Talk (talk.pod.ir) through the talk_* tools — reading conversations and history, searching, sending, replying, editing or deleting messages, reacting, managing groups and contacts, or fixing a failed session. Covers tool order, thread/message id resolution and the write-confirmation rule.
---

# POD Talk

Talk is the company messenger at `talk.pod.ir`. There is no public REST API for
chat: the web app opens a WebSocket to the async server and speaks a small
typed protocol. This server speaks that protocol directly, so tool calls behave
like the web client.

## Start here

1. `talk_auth_status` — if `ok:false`, the saved SSO session is gone. Ask the
   user to run `dotnet run --project src/Talk.Server -- login` **once** in the project directory; it opens a real
   Chrome window and they sign in themselves (password and OTP never touch this
   server). Do not retry a failing call in a loop.
2. `talk_me` — confirms the socket is up and returns the signed-in profile.
3. `talk_threads` — resolve a thread id. Never guess a thread id.

## Resolving ids

- **Thread id** comes from `talk_threads` (or from `talk_search` results).
  A direct chat and a group are both threads; `group: true` marks groups.
- **Message id** comes from `talk_history`. Reply, edit, delete and react all
  take the id of an existing message. Editing and deleting need a message the
  user sent; the server rejects other people's messages.
- **Participant id** (for removal) comes from `talk_participants`, and is the
  chat participant id — not `coreUserId` and not `username`.
- **Username / cellphone** comes from `talk_contacts` or `talk_search`.

## Reading

| Goal | Tool |
| --- | --- |
| List conversations | `talk_threads` (`archived:true` for the archive) |
| Read one conversation | `talk_history` (`order:"asc"` to read forward) |
| Find a message anywhere | `talk_search` |
| Find a person | `talk_contacts` |
| List group members | `talk_participants` |
| See reactions on a message | `talk_reactions` |

`talk_history` returns the newest 20 by default. When summarising a long
conversation, page with `offset` and state which window you read.

## Sending media

`talk_send_image` takes an absolute local path. It uploads to PodSpace under the
thread's `userGroupHash` and sends a picture message (`messageType` 7), so the
file must live in a thread that has one — every real thread does. Captions are
optional. Non-image files are not exposed yet; see `references/api.md`.

## Writing — always confirm first

Every write is **off** unless the operator set `TALK_ALLOW_WRITES=1`, and every
write call still needs `confirm:true`. Before that call:

1. Name the exact thread (title + id) and, for replies/edits/deletes, quote the
   exact message you are acting on.
2. Show the exact text that will be sent, character for character.
3. Say who will see it (direct chat vs. every member of the group).
4. Only then call the tool with `confirm:true`.

Never send a message the user has not seen in full. Never batch multiple sends
behind one confirmation. Deleting with `forEveryone:true` is irreversible for
everyone in the thread — confirm it separately and mention that.

## Drafting Persian messages

When the recipient writes Persian, draft with the `persian-message` skill before
calling `talk_send_message` / `talk_reply`. It covers informal vs. formal
register, half-spaces (نیم‌فاصله), the Arabic characters to avoid, and punctuation.

## Failure modes

- `Chat socket closed` or a timeout — call `talk_reconnect`, then retry once.
- `No saved Talk session` / `401` — the SSO session expired; ask for
  `dotnet run --project src/Talk.Server -- login`.
- `No answer from the chat server within 25s` — the request type may not be
  supported for this account, or the socket dropped mid-call. Run
  `talk_auth_status` before assuming the change failed.
- `Message … is not in the last 50 messages` — `talk_reply` resolves the quoted
  message from history. Page `talk_history` back to the message first.

See `references/api.md` for the wire format and the message types that are not exposed as tools yet.
