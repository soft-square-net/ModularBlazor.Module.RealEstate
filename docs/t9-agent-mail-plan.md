# Email notices to agents (plan, for approval)

Status: proposal. Nothing is built. Written 2026-12-24. The README lists "notifying the agent by email" as not done (T9, after A1 assignment and A2 visibility).

## What exists today

- A lead is assigned (`POST /leads/{id}/assign`, A1) and publishes `realestate.lead-assigned.v1` (`leadId`, `listingId`, `assignedUserId`, `previousUserId`), but nobody is told: the agent only sees it when they open "My leads".
- A new lead comes in through `POST /public/leads` and tells nobody either.
- The platform has the "mail" core module. A module asks it with `events.RequestMail(new MailRequest(userIds, kind, content-by-language), subject)`: it looks up each member's address itself (the module never holds one), lays the text out in the tenant's name and language, queues, retries, honours each member's choices (`/api/mail/preferences`) and the suppression list. It is published with the module's own save, so mail about something that was rolled back is never sent. Without a mail server nothing is sent and nothing fails. (Chat is the only user so far.)

## Proposal

Two messages, both to **members** by user id, both through `MailRequest` (not `TransactionalMail`: that is for addresses that are not members).

| Kind | When | To | Essential |
|---|---|---|---|
| `realestate.lead-assigned` | A lead is assigned to a user (assign, not "take it back" by the same person, not "unassign") | the new assignee, unless they did it themselves | no: each member can turn it off |
| `realestate.lead-new` | A lead comes in for a listing | the lead's owner: the listing's agent (`AgentKey`) when it is a member | no |

**No personal data in the mail.** The text says that a lead arrived or was assigned, and names the listing (its title and number), never the visitor's name, phone, email or message (those are the visitor's data under the consent they gave; mail is kept in the mail log). The agent opens the lead in the app to read it.

- Both texts in Arabic and English (the mail module picks the tenant's language).
- **Button:** optional. Needs an absolute address of the client app, which the module cannot know. New setting `RealEstate:Notify:AppBaseUrl` (e.g. `https://crm.example.com`, no default); when set, the mail has a button "Open the lead" to `{base}/realestate/my-leads`. Without it the mail has no button.
- **Switch:** `RealEstate:Notify:Leads` = `Off` | `Assigned` | `AssignedAndNew`. Default `Assigned` (a person was picked on purpose; the "new" mail can be noisy). A host setting, like the other `RealEstate:*` options.
- **Not sent** when the recipient is not a member, has no address (the mail module skips and logs), is the person who acted, or the lead is erased.
- **Failure never blocks a lead.** Building the request is inside the same handler as the lead's save; an invalid request is a bug in our text and is caught and logged, so a visitor's enquiry is never lost because of mail.
- A flood guard for "new": none of our own is needed, because the public form already stops at its hourly limit (503); one mail per accepted lead.

## Phases

- **N1: assignment mail.** Handler change in `AssignLeadHandler` (the event already carries the facts), settings class, the two texts, tests (unit: who gets it, never to self or on unassign, no personal data in the text, off by default switch; integration: the outbox carries the `mail.requested.v1` event), README. No migration, no new permission, no client change.
- **N2: new-lead mail** (only if you want it after N1). Same mechanism in `SubmitLeadHandler`; recipient = the listing's agent when set.

## Questions for you

1. Defaults: is `Assigned` the right default, and do you want N2 at all?
2. Is "no visitor data in the mail, only the listing" right? (The alternative, including the name and phone, is easier for agents but puts a visitor's data in the mail log and in inboxes.)
3. OK with the optional `AppBaseUrl` setting for the button, or no button at all?

## Not in this plan

Mail to the visitor ("we got your enquiry"), digests, SMS/push, notifying a manager when a lead stays unassigned, and any change to who sees which lead.
