# T5c: listing review on Elsa (plan, for approval)

Status: **plan only, nothing built.** Written 2026-12-23. Builds on the platform's workflow providers (Platform docs
`backend/workflow-providers`, steps 5a-5e, all on main) and on the record-approvers design (Samples `Leave` is the working example).

## 1. What it gives

An agent submits a listing for review; a reviewer of the agency (Organization unit or its parent) approves it, sends it back with a
reason, or rejects it. Elsa decides the process (who is asked, reminders, deadlines); this module keeps the listing's state and
the last word on its data. Today `Draft -> InReview -> Active` are manual moves (`ListingStatuses.Next`); that stays the rule
whenever no run is live, and when review is not required.

## 2. Design (one domain, one record type)

| Part | Choice |
| --- | --- |
| Domain | `realestate` (a new workflow domain; its own service client `workflow-realestate`, never shared) |
| Record | `realestate:listing:{id}`; the record's run id and version are stored on the listing |
| Area | the root Organization unit of the listing's unit (its agency); `default` when it has no unit. See Q1 |
| Events | `submitted` (start, v1): Draft to InReview. `resubmitted` (signal): edited while in review. `withdrawn` (signal): the agent pulls it back to Draft |
| Actions | `approve` (outcomes `published`, `scheduled` = Coming Soon), `return` (back to Draft, input: reason up to 500 characters), `reject` (to Canceled, input: reason). All three need a decision by a person |
| Decision right | `realestate.listing.review`, checked on the record **now**, and `ApproversPath` answers who may decide: the unit's reviewers, then the parent unit's |
| Command right | `realestate.workflow.command`, granted by an administrator to the domain's client, tenant by tenant |
| Default workflow | `Workflows/listing-review.v1.json`: Ask user (approvers) with a reminder after N days and an escalation to the parent unit. A change is a new version, never an edit of v1 |

The module's own part of every command (check 5): the listing is `InReview` with this run; `expectedVersion` matches
`Listing.Version` (already a concurrency token); the decider is **not** the listing's agent (`ListAgentKey`) - no self-approval;
approve needs what going public needs today (price, country, city). Commands are logged by command id so a repeat is a replay.

While a run is live (the listing is `InReview` with a stored run id), the plain status endpoint refuses moves out of `InReview`
(only commands move it). When the run ends (finished or killed) the listing follows the manual rules again.

## 3. Switches (all off by default)

- `RealEstate:Review:Required` (default **false**): when true, Draft cannot go straight to Active/Coming Soon; it must be submitted.
- The engine side is the platform's own: a provider is used only when an admin lists the module for the domain (step 5c).
- Nothing changes for a tenant that does not turn this on.

## 4. Phases (one PR each; each needs your OK to start and to merge)

| Phase | Content | Verified by |
| --- | --- | --- |
| R1 Module part | manifest `Workflows` declaration, the `realestate.listing.review` and `realestate.workflow.command` permissions, run id + occurrence + applied-command tables (migration for all four databases), confirm/approve/return/reject/approvers routes, the Required switch, tests with the `Workflows.Testing` contract kit and SQLite | unit + integration tests, CI drift check |
| R2 Default workflow and lab | `listing-review.v1.json`, a lab (like `s5ea\lab`) with Platform + Module.Elsa + this module: submit, approve, return, reject, reminder, kill the run | scripted run, results written down |
| R3 Screens | status badge and a "Review" panel on the listing page (who it waits for, reason on return), the My work item text in Arabic and English, a link from a returned listing to its reason | browser check, Arabic first |
| R4 Docs | README section, host setup steps (client, domain setting, grant, listing the provider) | review |

R1 alone changes no behaviour with the switch off. R2 and R3 need R1.

## 5. Risks and what is not known

- The engine's use of providers is off by default and has only been run with the Leave sample; **never with this module**.
- R1 adds a migration (new columns and two tables); it must be checked on SQL Server, PostgreSQL and Oracle, not only SQLite.
- The record-approvers route needs the Organization module and the host's preview release of the approvers contract; the host must be upgraded first.
- A listing edited while in review: edits are allowed to the agent, but each edit sends `resubmitted`, which restarts the wait (open question Q3).
- Counsel/regulator rules (for example a licence check before publishing) are not part of this plan.

## 6. Questions for you

1. **Area:** root unit of the listing's unit (agency), or the tenant as one area? Recommended: root unit.
2. **Self-approval:** always refused (recommended), or allowed for agency owners?
3. **Edit while in review:** allowed and restarts the wait (recommended), or locked until decided?
4. **Default for `Review:Required`:** off (recommended) until the lab passes.
5. **Reminder and escalation:** 2 days then parent unit (proposal); other numbers?
6. **Price threshold:** a second reviewer above some price? (not in v1 unless you want it)

Not in scope: Member/Office/OpenHouse for RESO, partner sign-in, the portal (T8).
