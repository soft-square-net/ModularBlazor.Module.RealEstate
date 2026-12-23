# T8 P5: copy agencies' pictures into the portal's Storage (plan, for approval)

Status: proposal. Nothing is built. Q4 of the T8 plan said "keep hotlinking"; this plan is for choosing P5 after all.

## What exists today

- The importer keeps only each picture's https address (`ListingMedia.Url`); nothing is downloaded (`ResoImportMapper.Media`).
- `ListingMedia.AssetId` already exists for "the Storage file it came from", so the listing model needs no new table for the copy itself.
- **Gap that decides the size of this work:** no module can put a file into Storage from the server side. Storage only offers the browser upload flow
  (`/uploads`, chunks, complete) under the user's own sign-in, and the Platform has no contract for it (`WebApi.Contracts` has no storage or upload
  interface). Copying pictures therefore starts with a new contract, in two other repositories.

## Why copy at all

G6 in the T8 plan: hotlinked pictures are slow, break when an agency changes its host, and the visitor's browser contacts hundreds of hosts (privacy
and referrer leaks). Copying fixes all three and lets the portal serve one size per use.

## Design

1. **Platform contract** (`WebApi.Contracts/Files`): `IFileIngest.StoreAsync(tenant, folderKey, name, contentType, Stream, publicRead)` returns
   `{ assetId, publicUrl }`, plus `DeleteAsync(tenant, assetId)`. The Storage module implements it, in a folder it owns for the caller
   (`Portal/<agency slug>`), public-read. A host without Storage registers nothing and the importer keeps hotlinking.
2. **Per-agency switch** `CopyPictures` (default off) on the registry row, changed only while the agency is switched off, like the other access settings.
   Switching it on needs the republishing agreement to mention copies: the agreement text gets a new version and an agency that agreed to the old one
   must agree again before the switch can turn on. (Counsel should read this wording.)
3. **Copy step in the import run**, after a listing is created or updated: for each https picture not yet copied, download with the existing
   public-address-only handler (SSRF rules of `ResoSourceFactory.CreateHandler`), then check:
   - at most 10 MB per file and a per-run budget (default 200 MB) so one run cannot fill the disk;
   - the content type is sniffed from the bytes (JPEG, PNG, WebP, AVIF only), never trusted from the header; anything else is skipped;
   - no redirect to a non-public address, 20 s timeout per file.
4. **De-duplication** by SHA-256 within the tenant: the same picture on two listings (or in a relisted property) is stored once.
5. **Listing media** keeps the source address in a new `SourceUrl` column; `Url` becomes the portal's public address and `AssetId` the Storage file.
   The content hash of a record keeps using the source address, so a copy does not look like a change on the next run.
6. **Failure never fails the record.** A picture that cannot be copied keeps its hotlink and is retried on a later run (at most 3 tries, then left as a hotlink
   and shown in the import report).
7. **Take-down and removal.** Switching an agency off, deleting it, a listing leaving the feed, or a picture disappearing from the record deletes the copy
   (reference-counted by hash). The weekly sweep removes copies nobody references.
8. **Report and page.** The import report counts copied, skipped (with reasons) and failed pictures; the agency card shows the switch and its counters.
9. **Migrations** (all four providers this time): `PortalAgency.CopyPictures` and `AgreementVersion` use, `ListingMedia.SourceUrl`, `ListingMedia.ContentHash`.

## Phases (one PR each)

| Phase | Repository | Content |
|---|---|---|
| P5a | Platform | `IFileIngest` contract, docs, version bump |
| P5b | Storage | implementation, folder ownership, public-read, delete, tests |
| P5c | RealEstate | switch, agreement v2, copy step, dedupe, take-down, report, migrations, tests, README |

P5c depends on a released Platform package and a Storage build that implements the contract, so the order is fixed and P5c cannot be tested end to end
before P5b is in a playground.

## What this does not do

- No resizing or format conversion (Storage's image handling can be used later; not part of this phase).
- No copy of floor plans, brochures or tours; only photos, at most `Listing.MaxPhotos` per listing.
- No copy for agencies that did not agree to it. Rights stay a per-agency decision.

## Costs and risks

- Disk and bandwidth: a portal with 5,000 listings at 10 photos of 400 KB is about 20 GB. A tenant quota check is required before the first copy.
- The first run of a large agency is slow; the per-run budget spreads it over several runs.
- Rights: copying is a stronger use than linking. The agreement must say so, and an agency can withdraw (switch off) and have copies deleted.
- Two other repositories change; Storage's public-read folder behaviour must not expose anything outside `Portal/...`.

## Questions

1. Approve the contract-first route (P5a Platform, P5b Storage, P5c RealEstate)? Alternative: skip the contract and have the portal call Storage's HTTP API
   with a service sign-in (less code, but a second credential per host).
2. Per-run budget and per-file limit: 200 MB and 10 MB as proposed?
3. Should copying be allowed per agency only (as proposed), or also as a portal-wide default for new agencies?
4. Who reviews the agreement wording (Q11 counsel review), and is it needed before P5c ships?
