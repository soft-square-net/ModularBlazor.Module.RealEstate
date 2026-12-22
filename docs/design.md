# Real Estate module: design note (stage 1)

Date: 2026-12-22. Status: **proposal only. Nothing is built, committed or pushed.** Read from code and docs, nothing run.
Name: `ModularBlazor.Module.RealEstate` (repo, solution, assemblies `WebApi.Modules.RealEstate.*`, package ids).
You wrote "RealState": I read it as **Real Estate**. Please confirm (Q1). The "Ads" naming rule does not apply.

## 1. What I found that shapes the design

- Dynamic Fields (DF) value kinds today: Text, RichText, Integer, Decimal, Boolean, Date, DateTime, Url, Choice, Asset,
  Keyword, Term. **No money, no coordinates, no "reference to another record" kind.** A field's schema.org type must be a
  CreativeWork (the content-types research says the same: no Event/Product/Place). `RealEstateListing` **is** a
  CreativeWork (a WebPage), so it fits; `Offer`, `Place`, `Accommodation`, `GeoCoordinates` do not.
- Content stores *posts* (a tree of DF nodes, kind = a root field) with URL pattern, workflow, SEO per kind, public API,
  events (`content.post-published.v1`). Per-kind permissions do not exist (T5 in the content-types plan).
- Site has list pages only for home, section and tag. Widgets has closed lists of areas and types. Search indexes posts,
  title/summary/text, no numeric filters. MudTail has an `xr` plugin (floor plans, 360 rooms, AR measuring) and map plugins
  (Google, HERE, OpenStreetMap, in the Platform maps branch).
- Organization gives units, people and positions; Elsa decides workflows, Content records them (approved 2026-11-29).

## 2. Rule of thumb

**DF holds what an editor describes. The module holds what changes by itself, is queried by numbers, or is owned by a
person.** A listing's descriptive text and photos are content (posts of a DF type, so Content, Designer, Site, SEO, Search
and translations work unchanged). Price, status, location and leads are structured rows in the module, linked to the post.

## 3. What is DF, what is code

| Thing | Where | User-editable fields |
|---|---|---|
| Listing (property for sale/rent) | **DF root field** `realestate.listing` (schema.org `RealEstateListing`), a post kind | title, description (RichText), property type (Choice, from Lookups/Term), purpose (sale/rent), rooms, bathrooms, area, floor, year built, finishing, furnished (Boolean), amenities (Term list), photos (`block.gallery`), floor plan (Asset), brochure (Asset), video |
| Project / compound | DF root field `realestate.project` (also a post: "an article about a project") | name, developer, description, delivery date, master plan, gallery, amenities, payment-plan summary |
| Unit (in a project) | DF field `realestate.unit` as child of a project, **or** a listing with a project link | unit no., building, floor, type, area, rooms, floor plan |
| Developer / agent / owner | Agent and developer: DF field (public profile: name, photo, bio, licence no.). **Owner: code only**, never DF (private data) | |
| Amenity, property type, finishing, area unit | Terms in Taxonomies / Lookups (tenant edits, Arabic and English) | |
| Location (city, district, compound) | **Code**: a small tree of places in the module (Arabic and English names, optional centre point), used for filters and URLs | |
| Floor plan, 360 photo gallery | Assets in Storage/Media; viewed by the MudTail xr plugin | |
| Listing lifecycle | **Code** (see §4) | |
| Price, currency, payment plan, price history | **Code** (structured: DF has no money kind and numbers cannot be filtered or charted from post JSON) | |
| Search and filters | **Code** (own query endpoint) plus Search for text | |
| Map and coordinates | **Code** (lat/lon on the listing row; one map provider setting, placeholder key) | |
| Leads and inquiries | **Code** | |
| Agent permissions per unit | **Code** with Organization unit scopes | |
| Featured / sponsored | **Code** (flag, window, rank, and a "sponsored" label) | |

Proposed pattern ("sidecar"): each listing post has one `Listing` row in the module (post public id, status, price,
currency, area in m², rooms, location id, lat/lon, agent, owner link, featured window). The module listens to Content
events and keeps rows in step; DF fields that must be filterable are *mirrored* into the row (rooms, area), with the row
as the filter source and the post as the display source. Risk noted in §7.

## 4. What needs real code

- **Lifecycle:** draft, in review, published, reserved, sold or rented, withdrawn, expired. Publishing uses Content's
  publish and Elsa approval (the Social note's approval pattern). Reserved/sold/rented are module states that do not
  unpublish the page (it shows a badge, SEO `availability` changes). Expiry is a timed job that asks the agent to renew,
  then hides the listing.
- **Search and filters:** price range, area range, rooms, bathrooms, type, purpose, location (and "near this point"),
  amenities, sort. A relational query in the module (SQL, indexed). Text search stays in Search; the two are joined by
  post id. No new search engine in phase 1.
- **Map:** pins on the listing page and a results map; draw-to-search is later. Provider keys are tenant settings and
  secrets via `ISecretProtector`; none in code.
- **Leads:** an anonymous public endpoint (rate-limited, bot check) stores name, phone, email, message, listing id,
  consent text and timestamp; notifies the agent; status new/contacted/closed; export; auto-delete after a set period.
- **Agent rights:** an agent edits only listings of their Organization unit (office/branch), a manager sees the unit tree.
  Uses today's unit scopes. Per-kind rights are not needed.
- **Price history:** every price change appends a row (who, when, old, new); the page may show "price reduced".
- **Featured / sponsored:** a date window and a rank per listing; a sponsored listing is always labelled (see §8).
  Payment is out of scope.

## 5. How it plugs into the other modules

| Module | Plan |
|---|---|
| Content / Content Designer | Listings and projects are posts, so the Designer and Studio can lay them out; an editorial article about a project holds a reference to the project (Reference/Embed-style block, or a plain link in phase 1). |
| Site | New public pages: listing results (`/properties`), listing detail, project page, agent page. Site has no generic list pages by kind (content-types T2), so either Site gains a "list pages from a module" contract or the RealEstate module renders its own fragment like Widgets does. **Decision needed, Q6.** |
| Widgets | Needs two new widget types and an area contract: `featured-properties`, `latest-listings` (options: limit, purpose, location, type). A change in Widgets' closed lists (small PR in that repo). |
| Storage / Media | Photos, brochures, floor plans as Assets. Private files (owner documents, contracts) are never served publicly (the existing private-image check). XR: floor plan and 360 views through the MudTail `xr` plugin, as an optional tab on the detail page. |
| SEO | JSON-LD on listing pages: `RealEstateListing` (WebPage), with `mainEntity` Accommodation/House/Apartment, `Offer` (price, currency, `availability`, `validThrough`), `Place` with `GeoCoordinates` and address, `ItemList` on result pages, hreflang for ar/en, sitemap per listing, `noindex` for expired. DF cannot express `Offer`/`Place` today, so the module (or DF "T4: more schema types") supplies that JSON-LD. |
| Search | Search indexes listing text through Content as it does for posts. Filters come from the module (§4). |
| Organization | Offices and agents map to units and positions; sponsor and developer can be a customer org. |
| Elsa | Declare actions `realestate.publish`, `realestate.expire`, event `realestate.lead-created`; a default workflow "review then publish". |

## 6. Arabic, RTL and local formats

- Arabic first: all texts, labels, validation messages and lookups in ar and en; RTL layout; location names have both.
- **Numerals:** store numbers as numbers only. Display with the culture's digits (Arabic-Indic or Western is a tenant
  setting, default Western digits with Arabic text, as many Gulf and Egyptian sites do); accept Arabic digits in
  every input and filter, normalised on the server.
- **Currency:** an ISO code per listing (EGP, SAR, AED, USD...); the display symbol and position per culture; no live
  conversion in phase 1 (a rate table is T-later). Prices are `decimal`, never double.
- **Area units:** store m²; display m², sq ft, feddan/qirat/sahm (Egypt), dunam (Levant) as a tenant/user choice.
  Conversion table in code, tested.
- **Dates:** Gregorian by default, Hijri display optional (MudTail has calendars).

## 7. Legal and privacy points (not legal advice; to check with the user's counsel)

- **Owner data** (name, phone, ID, title deed): code-only, access by permission, never in public APIs, the sitemap or
  JSON-LD; audit who read it. Deed/ID files in private buckets.
- **Buyer/lead data:** purpose-limited, consent text stored with the lead (consent is a required, unticked checkbox with
  a link to the privacy page), retention limit, delete and export on request. Applies GDPR-style rules, Saudi PDPL, Egypt
  Law 151/2020 and UAE PDPL depending on the market (Q4).
- **Agent personal data:** shown only with the agent's consent (photo, phone).
- **Licensing and advertising rules:** many markets require a broker/advertiser licence number on every ad (UAE RERA/
  Trakheesi permit, Saudi REGA Fal licence/ad licence). Provide a required "licence number" field per agent and listing
  and a per-tenant switch; I cannot verify current rules, so Q4 asks which market.
- **Sponsored** listings must be labelled as advertising. Price must match what is advertised (no hidden fees field = a
  risk, add "fees" text). No discrimination wording; an editorial check can warn.
- **Photos:** rights and consent to publish; remove location EXIF from uploaded photos.
- **Lead spam / abuse:** rate limit and bot check; no real third-party keys stored in the repo.

## 8. Phases (same style as the other modules; one PR each)

| Phase | Delivers | Size |
|---|---|---|
| T0 Scaffold | Repo from `ModuleTemplate` (Ardalis layers: Core, UseCases, Infrastructure, Web, Client, Blazor module), manifest, permissions `realestate.read/manage/leads`, menu, Arabic/English i18n, empty health page, CI, docs. | S |
| T1 Listing core | Starter DF fields (`realestate.listing`, `.project`, `.unit`, `.agent`), amenity/type lookups, `Listing` sidecar row linked to a Content post, price + currency + area unit, location tree, admin pages (list, edit with DF form), status draft/published/sold/rented, price history. | M-L |
| T2 Public search | Filter endpoint, public listing + detail pages, gallery, pagination, Arabic digits in filters, tests. | M |
| T3 Map and media | Map pins and results map (placeholder provider key), floor plan, XR tab, brochures. | M |
| T4 Leads | Lead form, consent, agent notification, lead inbox, retention job, export. | M |
| T5 Lifecycle and agents | Review workflow with Elsa, reserved/expired jobs, Organization-based agent rights, featured/sponsored. | M-L |
| T6 Integrations | SEO JSON-LD (`Offer`, `Place`), sitemap, Widgets types, Search joining, Content Designer blocks for listing cards. | M |
| T7 Later | Payment plans calculator, rate table, saved searches and alerts, portal feeds (Property Finder-style XML), comparison. | L |

## 9. Risks

1. **DF/schema gaps** (no money, geo or reference kinds; CreativeWork-only types): either extend DF (new kinds, T4 of
   content-types) or keep those in the sidecar. I choose the sidecar for phase 1 so DF is not blocked.
2. **Two sources of truth** (post JSON vs sidecar row): mirror rules, event-driven sync and tests; the row wins for filters.
3. **Site list pages** do not exist for kinds; needs a Site/Widgets contract change (cross-repo, preview releases).
4. **Search at scale** in SQL: fine for thousands of listings; OpenSearch facets later if needed.
5. **Legal variance** by country: fields are configurable, not hard-coded.
6. **Map provider** terms and cost; a client-side OSM default avoids keys.

## 10. Open questions for you

1. **Name:** is `ModularBlazor.Module.RealEstate` right ("RealState" read as Real Estate)?
2. **Scope for phase 1:** T0 + T1 only, or T0 to T2 together?
3. **Market and currency:** Egypt, Saudi, UAE, other? It sets the legal fields (§7), units (feddan, dunam) and the default currency.
4. **Who uses it:** one agency's own site, or a multi-agency portal (tenant per agency, shared search)? This changes the data model most.
5. **Listings as posts:** OK that a listing is a Content post (editorial tools, SEO, translations) with a sidecar row, rather than a standalone record?
6. **Public pages:** may I change Site/Widgets (small contract PRs) for list pages and widgets, or must RealEstate render its own pages?
7. **Maps:** OpenStreetMap by default (no key), Google/HERE as options later?
8. **Repo:** should the GitHub repo be private or public? (I will not create it until you answer.)
9. **Leads and owners:** do we store owner personal data at all in v1, or only agent contact?
10. **Dynamic Fields extension:** if money/geo kinds are wanted in DF itself, accept a DF PR in phase 1?

Stage 2 starts only after you approve this note.

## 11. Your answers (2026-12-22) and what they change

- Market: **Egypt** (EGP default, feddan/qirat/sahm, Law 151/2020 consent and retention, Arabic digits accepted).
- **Multi-agency portal** (not one agency): this is the biggest change. Each agency is a tenant with its own listings;
  a portal needs a cross-tenant public search. Proposal: each agency tenant publishes its listings to a portal tenant
  through an export feed (the Readers cloud/exporter pattern), the portal holds a read-only index. So phase 1 stays
  single-tenant but keeps every listing row feed-ready (stable public id, tenant id, updated-at, status). The portal
  itself becomes phase T8, after T7. Agency isolation and who owns a lead need a decision before T4.
- Phase 1 = **T0 + T1**; repo **public** (so no owner data or keys may ever appear in it).
- Listings as Content posts with a sidecar row, OpenStreetMap by default, small Site/Widgets PRs allowed: yes.
- Still unanswered: name spelling (Q1), owner data in v1 (Q9), DF money/geo kinds (Q10).

## 12. RESO compatibility (added 2026-12-22 on your request)

Requirement: listing and MLS data follow the RESO standards, and the module can serve a **RESO Web API**
(<https://www.reso.org/reso-web-api/>). **From memory, not checked against the current RESO documents:** the Web API is
OData v4 over HTTPS with OAuth 2; resources are `Property`, `Member` (agents), `Office`, `Media`, `OpenHouse`, `Lookup`
(and others); queries use `$filter`, `$select`, `$orderby`, `$top`, `$skip`, `$count`, `$expand`; field names and
enumerations come from the **RESO Data Dictionary** (for example `ListPrice`, `BedroomsTotal`, `BathroomsTotalInteger`,
`LivingArea`, `StandardStatus` = Active, Pending, Closed...). Phase T0 starts by reading the current spec and
the Data Dictionary version and fixing them in a doc.

What it changes:

- **Canonical model = Data Dictionary names.** The sidecar row (§3) uses RESO field names and `StandardStatus`, with
  our lifecycle (§4) mapped onto it (draft/review are ours and never exposed; published = Active; reserved = Pending
  or Active Under Contract; sold/rented = Closed; expired = Expired; withdrawn = Withdrawn). Egypt-specific data
  (feddan area, local districts) goes in RESO's allowed local fields (`X_` prefix, to confirm).
- **Lookups:** property type, status, finishing, amenities use RESO lookup values where one exists, plus our Arabic
  and English labels (Taxonomies/Lookups store the RESO key as the value, labels as text). Unknown values stay local.
- **Resources:** Property, Member (agents), Office (agencies = Organization units), Media (photos, floor plans,
  brochures from Storage URLs), OpenHouse (later). Reads only in v1.
- **Web API endpoint (new phase T6b):** `/api/realestate/reso/` with `$metadata`, entity sets and OData queries over the
  sidecar rows; OAuth2 client credentials for syndication partners (clients are tenant settings, secrets through
  `ISecretProtector`, none in the repo); only published, public fields; rate limits; `ModificationTimestamp` for replication.
  Preferably an existing OData library, not a hand-written parser; a subset of OData is acceptable if the certified
  subset is documented.
- **Multi-agency portal (T8):** the portal can **pull from each agency's RESO Web API** instead of a private feed, so
  the feed I proposed in §11 becomes the RESO endpoint. Third-party portals can use it the same way.
- **Import:** an optional RESO importer (Web API client) to load listings from another MLS, later (T7).
- **Certification:** RESO certifies against its own test tools; whether we seek it is a business choice (Q11). Until
  then we state "RESO Data Dictionary aligned, Web API compatible subset", not "certified".

Risks: the Data Dictionary is US/Canada-centred (feddan, Arabic names, rent periods and Egyptian title types fit
poorly), OData $filter on top of EF needs care (injection and slow queries), and the standard evolves, so pin a version.

New open questions: **Q11** certify with RESO, or only align? **Q12** which partners will consume the API first
(a named portal or an MLS), and which Data Dictionary version do they require?
