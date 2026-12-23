# Lead assignment (plan, for approval)

Status: proposal. Nothing is built. The README lists "assigning a lead to another agent" as not done (T4).

## What exists today

- A lead (`Lead`) belongs to the tenant and names the listing's agent when it came in (`AgentKey`: "who the lead is for"). It never changes afterwards.
- Everyone who holds `realestate.leads` sees **every** lead of the tenant (`ListLeadsHandler` has no scoping). Follow-up (status, private note) is open to the same people.
- Listings already have the three-level rule of phase T5b: tenant-wide grant, a grant on an Organization unit (covering the units below), or "my own".
  Leads have none of it: no unit, no owner other than `AgentKey`.
- Leads that were forwarded to a portal agency (`SourceName` set) lose their contact data once the agency accepts them; there is nothing left to assign.
- The platform has what a picker needs: `IUserNames` / `IUserSearch` and the client's `UserField` (docs "user-names").
- No email or push is sent by this module (a separate open item); an event with ids only, `realestate.lead-received.v1`, is.

## Design

1. **Model.** `Lead.AssignedUserId` (null = nobody yet, the listing's agent is the contact), `AssignedBy`, `AssignedAt`. `Assign(userId, by, now)` and `Unassign(by, now)` bump the
   version like every change. Refused for a forwarded lead ("passed to the agency"), for a lead past its retention, and for an empty or too long id.
   Only the user id is stored, never a name or contact detail of the assignee.
2. **API.** `POST /leads/{id}/assign` `{ version, userId }` (null = unassign) and `POST /leads/{id}/take` (assign to me). `GET /leads` gets a filter
   `assigned=me|none|{userId}`; the lead's DTO gets `assignedUserId`, `assignedAt`. The CSV export gets the assignee's **id** column, not a name.
3. **Event.** `realestate.lead-assigned.v1` with ids only (`leadId`, `listingId`, `assignedUserId`, `previousUserId`), so a notifier module can send the email later
   without this module knowing about mail.
4. **Page.** On the Leads page: an "Assigned to" column (name from `IUserNames`), a filter "All / Mine / Unassigned", "Take it" on an unassigned lead, and an assign
   dialog with the platform user picker for people who may assign.
5. **Who may assign** (Q1): a new permission `realestate.leads.assign`. Following up stays `realestate.leads`.
6. **Who sees what** (Q2, the part that changes behaviour): today `realestate.leads` shows all leads. Proposed in a second phase, the T5b rule for leads:
   a tenant-wide grant sees all; a unit grant sees the leads of listings in that unit and below (the lead keeps the listing's unit scopes, copied when it is created
   and rebased with `org.unit-moved`, as for listings); anyone sees the leads **assigned to them** and, while unassigned, the leads of **their own** listings. The assignee
   needs no `realestate.leads` grant for that last part, only a signed-in session, through `GET /leads/mine`.
7. **No history table.** `AssignedBy` and `AssignedAt` of the last assignment are enough for now; the event is the trail for anyone who wants more.
8. **Retention and erase are unchanged**: an assigned lead is deleted with the rest when it expires or the visitor asks.

## Phases (one PR each)

| Phase | Content |
|---|---|
| A1 | Model, migration for all four providers, assign / take / filter API, event, page (column, filter, dialog), OpenAPI and client, README, tests |
| A2 | Visibility by tenant / unit / own and assigned, `GET /leads/mine`, unit scopes on leads, org-moved rebase, tests, browser check in Arabic |

A1 changes nothing about who sees what, so it can ship alone.

## What this does not do

- No email or push (the event is the hook), no automatic round-robin or rules, no assignment of forwarded portal leads.
- No bulk reassign when a user leaves; an admin can filter by the user and assign again one by one (a bulk action is a possible A3).

## Costs and risks

- A2 is a visible change for agencies that now rely on "every lead holder sees everything": roles must be checked before it ships. Hence the split.
- A user id of someone who left stays on the lead; the name lookup shows the id then.

## Questions

1. A new permission `realestate.leads.assign` (proposed) or let every holder of `realestate.leads` assign?
2. Do A2 at all, or keep "all lead holders see all leads" and only add assignment (A1)? If A2: is "own listings' leads and leads assigned to me" the right owner rule?
3. May an assignee be any tenant user the picker finds (proposed), or only people listed as agents on the portal?
4. Self-service "Take it": allowed to everyone who sees the lead (proposed), or assignment only by those with the assign permission?
