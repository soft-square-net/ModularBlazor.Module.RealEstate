# T8: multi-agency portal (plan, for approval)

Status: **plan only, nothing built; all eight questions answered as recommended on 2026-12-23 (section 7).** Written 2026-12-23. You chose a multi-agency portal on 2026-12-22 (design note §11): each agency is a tenant with its
own listings, and a **portal tenant** shows all of them in one search. T6b gave every agency a RESO Web API and T7 gave a tenant the importer, so the
pipe already exists. This plan covers what a portal still needs.

## 1. What already works (no new code)

| Need | Where it is | State |
| --- | --- | --- |
| An agency serves its published listings | `/api/realestate/reso` (T6b), partner sign-in (`realestate.reso`), per-partner rate limit | merged |
| The portal reads them | T7: a source per agency in the portal's host config, `X-Tenant` (`RemoteTenant`) for another instance of this platform, watermark, full pass, back-off, lock | merged |
| Imported listings are read-only copies in the portal's own table | `Listing.Origin = Imported`, `imported_listings` | merged |
| Public pages, JSON-LD, sitemap, search, widgets for those listings | T2, T6, Search: they read the portal's own table, so they already show imported listings | merged |
| Takedown when the agency unlists or removes a listing | weekly full pass | merged |

So a portal can be run today by an operator who writes one config block per agency. What it lacks is below.

## 2. Gaps, and what T8 does about each

| # | Gap today | T8 |
| --- | --- | --- |
| G1 | Agencies are added by editing the host's configuration and restarting. The portal's own staff cannot onboard, test or switch off an agency | **Agency registry** in the portal (see 3.1) |
| G2 | Switching a source off (or deleting its config) only stops pulling: its listings **stay on the public site for ever** | Switching an agency off takes its listings down at once (Expired, never deleted); switching it on again brings them back at the next pass |
| G3 | The public page does not say who the listing is from. The T7 plan promised "Listed by <source>" but nothing shows it | **Attribution**: the agency's name (and logo, phone, link) on the listing page, in the list cards, JSON-LD (`seller`/`offeredBy`) and the feed |
| G4 | No way to browse or filter by agency | `agency` filter on the public list, the API and Search; **agency pages** `/agencies` and `/agencies/{slug}` with the agency's listings |
| G5 | A visitor's enquiry on a portal listing is stored in the portal for the import service user. The agency never sees it | **Lead forwarding** (see 3.3) |
| G6 | Pictures are hotlinked from each agency's host (T7 Q2): slow, breakable, and the visitor's browser contacts hundreds of hosts | Decision needed (Q4) |
| G7 | Two agencies can list the same flat | A **possible duplicate** flag for the portal's staff; nothing is merged or hidden automatically |
| G8 | No agreement on record: whether an agency allowed the portal to republish | The registry stores the agreement (text version, who accepted, when) and refuses to enable an agency without one |
| G9 | Freshness: a change shows up at the next run (default 6 h) | Interval per agency (default 1 h for a portal, minimum 15 min). A push from the agency is a later option (Q6) |

## 3. Design

### 3.1 Agency registry (G1, G2, G8)

A table `portal_agencies` in the portal tenant: slug, display names (Arabic and English), logo (a Storage file of the portal), public phone and
website (business data, never a person's), `BaseUrl`, `RemoteTenant`, token address and client id, **client secret protected with `ISecretProtector`** (never
returned, never in the repo, never in logs), interval, `Enabled`, agreement (text version, accepted by, accepted at), created and changed stamps.

- It is a **second source of sources**: `ImportJob` reads the host config sources (as now) **and** the enabled registry rows. The two share one runner.
- **Address safety stays closed.** A page can now enter an address, which T7 refused on purpose. To keep the importer from becoming a way to call any
  address, the host sets an allow-list `RealEstate:Import:AllowedHosts` (host names, `*.agency.example` allowed). A registry address whose host is not on
  it is refused when saved and again at every run. The existing checks stay (https only, no redirects, public addresses only, size, time, page limits).
- **Test connection** button: signs in, reads `$metadata` and one record, and shows what is wrong in words (sign-in refused, not a RESO endpoint, no
  listings, a record the mapper cannot read), without writing anything.
- **Switch off** = `Enabled=false`: a take-down pass runs for that agency (G2). **Delete** needs the agency switched off first, takes its listings down and
  keeps the registry row hidden for 30 days so a mistake can be undone; the import rows and listings are never deleted (history).
- Permission `realestate.portal` (portal staff). The agency side needs nothing new: its operator turns on `RealEstate:ResoRequireSignIn` and creates a
  partner client for the portal (T6b). The registry page shows that checklist.

### 3.2 Attribution and agency filter (G3, G4)

- `Listing.SourceName` (nullable, set by the importer) instead of a join, so lists and search stay cheap; the registry maps it to the agency's names and logo.
- Public list cards and the listing page show "Listed by <agency>" with the logo and a link to `/agencies/{slug}`; JSON-LD names the agency as the seller;
  the feed and the RESO endpoint of the portal give `ListOfficeName`-style data only as the agency's **business name** (the source's Member and Office are still
  not imported: no person's name is published without their consent).
- `?agency={slug}` on the public list, `GET /listings`, and Search's filters. `/agencies` lists the active agencies with their listing counts.
- The portal's own staff can still list local (non-imported) listings; the filter shows "Portal" for those.

### 3.3 Leads on a portal (G5)

A portal listing has a key that the agency knows (the source's `ListingKey`). The enquiry form on the portal page therefore does this:

1. The visitor sees the consent text, which now names **the portal and the agency** and says the enquiry is passed to that agency.
2. The portal stores the lead as today (consent text, time, retention) with the agency as owner, and publishes the usual id-only event.
3. A forwarder posts it to the agency's public lead endpoint (`POST /public/leads` with the listing's public key), signed in with the same partner client. The
   agency gets a normal lead in its own inbox with its own retention rules. The forward is retried with back-off; the lead page in the portal shows
   "forwarded" or "not delivered" and the reason.
4. Once the agency has accepted it, the portal **erases the contact details** (name, phone, email, message) and keeps only the id, listing, agency, times and
   outcome, so the portal does not keep personal data it has no use for (data minimisation).

Needs the agency's endpoint to accept a lead whose consent text is the portal's (it is stored as given). Counsel must review the two-party consent text
(Egypt, Law 151 of 2020): I draft, I do not decide.

### 3.4 Duplicates (G7)

A job marks listings of different agencies with the same type, purpose, city, a living area within 3% and a price within 5% (and, when both have
coordinates, within 100 m) as "possible duplicate of #n". The portal's staff see the group on a page and may hide one (a portal-side flag, the source is not
touched). Nothing is merged or removed by itself. Documented as a heuristic.

### 3.5 What T8 does not do

Payment, featuring or advertising for agencies; agency accounts on the portal (agencies manage their listings in their own tenant, not in the portal);
writing back to an agency; importing people or offices; merging the same property across sources; a certified RESO syndication. Pushing changes from an
agency (Q6) and copying pictures (Q4) are decided below.

## 4. Phases (one PR each, stop for your OK between them)

| Phase | Content | Size |
| --- | --- | --- |
| P1 | Registry (table, migrations for MySql and Oracle, API, page, permission), allow-list, secrets protected, test connection, agreement record, switch-off takes listings down, `ImportJob` reads registry rows | L |
| P2 | `Listing.SourceName`, attribution on pages, JSON-LD and feed, `agency` filter on list, API and Search, `/agencies` pages | M |
| P3 | Lead forwarding: two-party consent text, forwarder with retries, status on the lead, contact details erased after acceptance | M |
| P4 | Possible duplicates job and page, agency health overview (last sync, counts, errors) for the portal's staff | S |
| P5 (if chosen) | Copy pictures to the portal's Storage (Q4) | M |

Each phase has unit, integration and bUnit tests (Arabic first), docs in the README, and an end-to-end test with two agency tenants and one portal tenant in
memory. Real agencies, real credentials and a live deployment are not touched: placeholders only, the repository is public.

## 5. Risks

- **Personal data crossing tenants** (G5): the biggest one. Mitigations: consent names both parties, contact details erased after delivery, id-only events,
  nothing in logs. Counsel review before it goes live.
- **Republishing rights**: a licence between the portal and each agency. The registry records the agreement but cannot check it.
- **Address entry from a page**: allow-list plus every T7 limit; a portal admin cannot point the importer at an internal address.
- **Scale**: one light request per agency per interval plus a weekly key list; fine for hundreds of agencies, and the runs are sequential. A thousand agencies
  at 15 minutes is the point to move to pushes (Q6).
- **Duplicate content for SEO**: the portal repeats what each agency publishes (Q3).

## 6. Questions for you

1. **Q1 Registry.** Agencies in a portal registry with an allow-list (plan), or keep host configuration only and let an operator edit files?
2. **Q2 Leads.** Forward to the agency and erase the contact details after delivery (plan), or send the visitor to the agency's own page/form and keep nothing in the portal?
3. **Q3 Canonical URL.** The portal's page is its own canonical (plan: it is a portal, it has its own audience), or point canonical at the agency's page when the agency has one?
4. **Q4 Pictures.** Keep hotlinking (plan for P1 to P4), or copy them into the portal's Storage in P5 (more work, size limit, a rights decision per agency)?
5. **Q5 Same deployment.** When the portal and an agency run in one deployment, still read through the HTTP endpoint (plan: one code path, tenant isolation untouched), or add a faster in-process reader?
6. **Q6 Freshness.** Poll only (plan, default 1 h, minimum 15 min), or also let an agency push "listing changed" to the portal later?
7. **Q7 Duplicates.** Flag for staff only (plan), or hide the later one automatically?
8. **Q8 Name.** What should the portal's public name and Arabic name be in the examples and defaults (placeholder "Portal" is used until you say)?

## 7. Your answers (2026-12-23)

All eight were answered as recommended:

1. **Q1** Portal registry with a host allow-list (P1).
2. **Q2** Forward the lead to the agency, then erase the contact details in the portal (P3). Counsel reviews the two-party consent text before it goes live.
3. **Q3** The portal's own page is its canonical URL.
4. **Q4** Keep hotlinking pictures; copying them stays an optional P5.
5. **Q5** Always read through the agency's HTTP endpoint, even in one deployment.
6. **Q6** Poll only, default 1 h, minimum 15 min; no agency push for now.
7. **Q7** Duplicates are flagged for staff only.
8. **Q8** The placeholder name "Portal" until you choose one.

Next step: P1 (registry, allow-list, protected secrets, test connection, agreement record, take-down on switch-off), after you say "Merge #34" and "start P1".
