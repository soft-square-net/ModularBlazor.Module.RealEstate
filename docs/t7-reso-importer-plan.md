# T7: RESO importer (plan, for approval)

Status: **plan only, nothing built.** Written 2026-12-23. The module already serves a RESO Web API subset (T6b); this is the other direction:
a tenant pulls listings from **another** RESO Web API (an MLS, a partner, or another tenant of this platform) and keeps them current.

## 1. What it gives

A tenant lists one or more *sources* (a RESO Web API base address and credentials). A background job pulls what changed since the last run and
creates, updates and takes down local listings. Imported listings show on the tenant's public pages, search and feed like any other listing,
marked with where they came from. Nobody edits them by hand: the source is the owner of the data.

## 2. Design

| Part | Choice |
| --- | --- |
| Where sources are set | **Host configuration**, like the partner secrets (`RealEstate:Import:Sources:<name>`): `BaseUrl`, `TokenUrl`, `ClientId`, `ClientSecret`, `Scope`, `Tenant`, `ListAgentUserId`, `IntervalHours`, `Enabled`. Secrets are never in the repo or in module settings, and the base address cannot be changed from a page (that would make the module a way to call any address) |
| Pull | OData: `Property?$filter=ModificationTimestamp gt <watermark>&$orderby=ModificationTimestamp&$expand=Media&$top=200`, following `@odata.nextLink`; the watermark is the largest `ModificationTimestamp` seen, kept per source |
| Sign-in | OAuth2 client credentials when `TokenUrl` is set, none otherwise (an open feed). Token cached until shortly before it expires |
| Mapping | The reverse of `ResoModel.Property`: only the fields this module has. `LivingAreaUnits` converts to square metres (`Core/Measures`). `StandardStatus` is read through `ResoModel.ParseStatus`; a status this module does not know skips that listing with a logged reason. `X_` fields are read only from a source that is another instance of this module |
| Identity | New table `ImportedListing` (source name, source `ListingKey`, local listing id, last source timestamp, content hash). A listing with the same source key is updated, never duplicated; an unchanged hash is not rewritten |
| Origin | `Listing.Origin` = `Local` or `Imported` (new column). Imported listings refuse edits, status moves and review (409 "belongs to <source>"); the job is the only writer. They skip the review workflow (T5c) |
| Taken down | A listing is on the market in the source or it is not served. Missing from a **full pass** (weekly, `$select=ListingKey` only) means off the market: it goes to `Expired`, never deleted, and comes back if the source serves it again |
| Media | **Referenced, not copied**: the source's `MediaURL` is stored as an external picture (flagged), so no file is downloaded or stored by the job. Open question Q2 |
| Agent | Every imported listing belongs to the configured `ListAgentUserId` (a service user of the tenant). The source's `Member` and `Office` are **not** imported (people's names would be published without their consent); the page shows "Listed by <source name>" instead |
| Safety | https only; the host name is checked against the configured one and redirects to another host are refused; addresses that resolve to private ranges are refused unless the host allows them; 30 s timeout, 5 MB per response, at most 50 pages and 10,000 listings per run; one run per source at a time (a lock row); a failing source backs off (1 h, 2 h, 4 h, up to 24 h) and never stops the others |
| Reporting | `GET /api/realestate/import/sources` (`realestate.import`): per source the last run, counts (created, updated, skipped with reasons, expired), the watermark and the last error. A small page in the client module |
| Events | `realestate.listing.imported` and `realestate.listing.expired` on the platform bus, like the other lifecycle events (search and SEO already follow them) |

## 3. Phases (one PR each, stop for your OK between them)

| Phase | Content |
| --- | --- |
| I1 | `Origin` and `ImportedListing` (migrations for MySql and Oracle), the mapper with golden RESO payloads, the pull client (sign-in, paging, limits, SSRF checks), the job for one run, create and update only. Tests: a fake source, and a round trip against this module's own `/reso` endpoints in memory (tenant A exports, tenant B imports, the records match) |
| I2 | The full pass and taking down, back-off, the run lock, media references, events, imported listings refuse edits |
| I3 | The report endpoint and its page, README and settings documented |

## 4. Not in scope

Writing back to the source; importing leads, open houses, members or offices; merging the same property from two sources; copying media files;
an editor for sources in the admin (config only, on purpose); any real source or real credentials (tests use fakes; placeholders in docs).

## 5. Questions for you

1. **Q1 Rights.** Are you allowed to republish a source's listings? That is a licence between the tenant and the source, not something this module can check. Plan: the source's name is always shown, and each source needs `Enabled: true` set on purpose. Is that enough, or should a source also need a licence note in its settings?
2. **Q2 Pictures.** Reference the source's picture addresses (cheap, but they break when the source moves or blocks hotlinking, and the visitor's browser contacts the source), or copy them into Storage (more work, needs a size limit and a rights decision)? Plan: reference in I2, copy later if wanted.
3. **Q3 Service user.** Which user owns imported listings: one per tenant that an administrator creates by hand (plan), or a built-in one?
4. **Q4 Tenant isolation.** Plan: a source belongs to exactly one tenant, written in host config. Fine, or should a tenant's administrator add sources from a page (needs an address allow-list in the host)?
