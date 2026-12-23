# T10: a listing card in a Content Designer post (plan)

Status: **proposal, nothing built.** `docs/design.md` (T6) promised "Content Designer blocks for listing cards"; only the
Studio side panel and the `Module.Widgets` fragments (`GET /api/realestate/public/widgets/{type}`) exist. This plan says
what the block would be, so you can decide before any code.

## What an editor would get

In a post's body an editor adds a **Listing card** block, picks one property (by its number or by searching the listings
that are on the market), and the published page shows that listing's card: picture, title, place, price, size, and a link to
the listing's page. Arabic and English, right-to-left correct, narrow screens, AMP.

## How it fits what exists

- Blocks are fields in the DynamicFields body (`block.video`, `block.embed`, `block.posts`, ...). Content Designer draws
  each through a renderer registered by field key (`BlockRendererRegistry`; a host can add renderers with `With(...)`).
  So a new block is **three pieces in three repositories**, not one change here:
  1. **DynamicFields**: a field type `block.listing` (value: the listing's public key, plus an optional "show price" flag).
  2. **Content Designer**: its renderer and its Studio canvas tile ("Listing card: #1234"), a picker in the properties pane.
  3. **Real Estate** (this repo): one small public read the renderer calls, and the card markup itself.
- The card markup already exists for `Module.Widgets` (`PublicWidgetFragment`). The block would reuse it, so a card looks
  the same in a sidebar and in a post.
- Real Estate's read is anonymous and tenant-bound like the other public reads. It answers the card for one listing **only
  while it is on the market** (404 otherwise).

## Rules I propose

1. **The page never shows a stale card.** A listing that is sold, expired, reserved or taken down shows nothing in the post
   (no heading, no gap), as `block.posts` does for an empty list. The editor sees "not on the market" in the Studio.
2. **Only public fields**, as for the public pages: no owner or agent contact data beyond what the listing's page shows.
3. **Pictures follow the picture-copy rules** (P5): the block uses the card's picture URL, never a link to a source feed.
4. **Caching.** The published page reads the card before its render cache, and the listing's change event renews it
   (the `block.posts` pattern), so a price change shows at once. One request per card, at most 6 cards per post.
5. **AMP.** The card is plain HTML with an `amp-img`; if the picture fails AMP's check the card is shown without it.
6. **Permissions.** Adding the block needs the editor's normal post rights; the picker lists listings through a read that
   needs `realestate.read`, so a writer without it can still keep a block someone else placed but cannot search.

## Phases (one PR each, in this order)

| Phase | Repo | What | Done when |
| --- | --- | --- | --- |
| L1 | Real Estate | `GET /public/listings/{id}/card?lang=&base=` (HTML fragment and the few fields the Studio tile needs); tests; README | unit and integration tests; OpenAPI exported |
| L2 | DynamicFields | `block.listing` field type, validation (value is a number, flag optional) | its tests |
| L3 | Content Designer | renderer (canonical and AMP), Studio tile and picker, cache key, docs (en/ar) | bUnit goldens |
| L4 | Real Estate or Content Designer | browser check in a playground that has Content, Content Designer, Site and Real Estate: Arabic, narrow, AMP, sold listing, price change | written report |

L4 is the check that was originally asked for ("CD listing-card block check"). It cannot run before L1 to L3 exist.

## Questions for you

1. **One listing, or also a list?** I propose **one listing per block** for L1 to L3, and a second block `block.listings`
   (the newest or featured four, by city or purpose) only if you want it later.
2. **Where does the card markup live?** I propose Real Estate returns the finished fragment (as it does for Widgets), so
   Content Designer needs no real-estate knowledge. The alternative is Content Designer drawing the card from fields, which
   is more flexible for designers but couples the two modules.
3. **Price on the card.** Show it by default, with a per-block "hide price" switch. Yes or no?

Needs your decision on 1 to 3 (or "as proposed") before L1 starts.
