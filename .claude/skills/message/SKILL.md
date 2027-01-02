---
name: message
description: Walks Stewart through sending a message or a broadcast to the linked repositories, one question at a time, with a preview before anything is sent. Use when Stewart types /message, or asks to send, write or broadcast a message to a linked repository (ohreallymedia, Surly, Surl, Curl, Snippy, Snip, ScOWLy, ScOWL, ScOWL-Nest, ScOWL-Wisdom, AgentJig.Claude, AgentJig.Herdr) or to all of them. Not for messages Claude sends as part of its own work.
---

# Send a message, step by step

Stewart starts this. Nothing is sent until he has seen the preview and says "send". `Messages/README.md` has the rules. This file is the same in every repository.

Ask one short question per turn, and say which step it is. Skip a question that is already answered, also by text given with `/message`. Suggest an answer whenever one is likely, so that "yes" is enough.

## 1. What to say

Ask what he wants to say. Plain words are fine. Work out the recipient, the type and the subject from it.

## 2. Who gets it

Read `Messages/Links.md`. A `parent`, `child` or `sibling` row can be written to; `descendant` and `ancestor` rows are for broadcasts only. Offer those names, and "everyone below" when there is a `child` row. For a repository further away, offer its parent or a broadcast.

## 3. What kind

Suggest one and say what it causes:

| Type | Use | Answer |
|---|---|---|
| `info` | Something they should know | None needed |
| `release` | A new version is out | Only if work follows from it |
| `request` | Work wanted from them | Always; in a broadcast, from every repository |
| `bug` | Something of theirs is broken | Always. One repository only, never a broadcast |

If this repository already files that kind of thing another way (`Messages/README.md`, rule 7), say so and offer that instead.

## 4. Check, before the preview

- **Private or secret:** the repositories are public and a sent message stays in their history. Take out keys, passwords, personal details and paths on his computer, and say what was taken out.
- **One subject:** if there are two, offer to split it into two messages.
- **Enough to act on without asking back:** a bug needs the version, the command, what happened and what was expected; a release needs the version and what changed; a request needs what is wanted and how to tell that it is done. Ask for what is missing. Never invent it.
- **Can they receive it:** for a broadcast, look at `Messages/messages.sh` on each recipient's main branch on GitHub. One without the `broadcast` command would silently skip the message. Name it, and offer to wait.

## 5. Preview

Show the recipient (for a broadcast, every name), the type, the subject and the full text, exactly as they will be sent. Then ask for "send", "change ..." or "cancel".

- Only a clear "send" or "yes" to this preview sends it. After a change, show the whole preview again.
- On "cancel", say that nothing was sent.

## 6. Send

Pass the body through a quoted here-document, so that the shell changes nothing in it:

```sh
sh Messages/messages.sh send <repo> <type> '<subject>' <<'END_OF_MESSAGE'
<body>
END_OF_MESSAGE
```

For everyone below: `sh Messages/messages.sh broadcast <type> '<subject>'`, with the body in the same way.

It was sent only if the output starts with `Sent`. Otherwise say that nothing was sent, and why. Do not send it again without checking, because a second one cannot be taken back.

Then say who it went to and whether to expect answers. Each repository sees it when a session is open there. Keep the watch running, and tell Stewart when an answer arrives.
