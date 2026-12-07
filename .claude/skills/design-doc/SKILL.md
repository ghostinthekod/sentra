---
name: design-doc
description: Write a design document as a generated HTML page in docs/design/, with D2 diagrams the reader can pan, zoom and click through to a page per part. Use before building a new module or a flow that crosses modules, when the user asks for a design document, design diagram or a page explaining a part, or when an existing design changes.
---

# Writing a design document

The design documents are a small site: an overview that is the map, and one page per part reached by clicking that part in a diagram. Two kinds of page:

- **Design document**: how a module or a cross-module flow works and why, for someone about to build or change it.
- **Component page**: what one part does, in simple language, for someone meeting it for the first time.

## How the site is built

| Path | Role |
|---|---|
| `docs/design/src/<name>.html` | Source of a page: a header comment, then an HTML fragment. Edit this. |
| `docs/design/src/_layout.html` | Shared look, contents rail and diagram viewer. Changing it restyles every page. |
| `docs/design/diagrams/<name>.d2` | Source of a diagram. |
| `docs/design/<name>.html` | Generated, self-contained output. Rebuilt on every build; hand edits are lost. |
| `docs/design/index.html` | Generated contents: every page by its `kind`, with the first sentence of its lead, and every ADR with its status. A new page appears there by itself; `index` is not a name for a source page. |

Build with `node tools/build-design-docs.mjs`. It fails on a diagram that does not compile, a link to a page that does not exist, and an ADR number with no file.

View with the `docs` preview server (`.claude/launch.json`, http://localhost:4173/). Links between pages need the server; a single page opened as a file shows correctly but its links lead nowhere.

## Steps

1. Read `CLAUDE.md` and the ADRs in `docs/adr/` that touch this area. The page uses the ubiquitous language and stays inside accepted decisions; a design that needs to break one starts with a new ADR (the `adr` skill).
2. Create `docs/design/src/<name>.html`, kebab-case, starting with the header:
   ```html
   <!--
   title: Ingestion API
   kind: Component            (or "Design document", the default)
   status: draft              (draft | accepted | superseded)
   updated: 2026-12-04
   module: Ingestion
   adrs: 0001, 0002           (or "none")
   up: system-overview.html   (the page this one is reached from)
   toc: deep                  (optional: the contents rail also lists h3 headings; give each a short data-toc text)
   -->
   ```
3. Write the body with the sections for its kind (below). Every `h2` appears in the contents rail and is numbered by the layout, so headings carry no numbers. Building blocks: `<p class="lead">` for the opening, `<div class="note">` for an aside, `<div class="table"><table>` for tables, `<div class="parts">` with `<a href="page.html"><b>Name</b><span>One line.</span></a>` for a card grid.
4. Write each diagram as a D2 file and reference it (see Diagrams).
5. Make the page reachable: give its shape a `link:` in the diagram of the page named in `up`, and add a card for it there when that page has a card grid.
6. Build. Done when the build exits 0.
7. Open the page through the `docs` server. Done when every diagram is readable at the default fit, drags and zooms, and each linked shape opens its page, whose back link returns.

## Sections of a design document

- **Lead**: what is built, the approach, and the main trade-off, readable alone.
- **Context**, then **Goals and non-goals**: goals are checkable; non-goals name what was left out.
- **Structure**: a diagram of the parts and their dependencies, each part linked to its page.
- **Behaviour**: a diagram of the main flow; the text covers the failure paths: retry, duplicate, timeout, dead letter.
- **Domain model**: each aggregate with its invariants and events.
- **Messages**: every message with topic, key, publisher and consumers.
- **Alternatives considered**: every option seriously weighed, with what speaks for and against it.
- **Risks and open questions**: each unverified assumption marked as one.

A section that does not apply keeps its heading and says why in one line.

## Sections of a component page

Written for a reader new to .NET: short sentences, everyday words, each term explained where it first appears.

- **Lead**: what the part is for, in two sentences, with an everyday comparison when one fits ("the front door").
- **What it does**: a list of its jobs.
- **How it works**: the one idea that matters most, then a diagram.
- **Technology behind the scenes**: a table of Technology, What it is, Why it is used here.
- **When things go wrong**: each failure and what the part does about it.

## Diagrams

Diagrams are written in [D2](https://d2lang.com). The page references one with an empty figure, which the build fills with the rendered SVG:

```html
<figure class="diagram" data-d2="diagrams/ingestion-api.d2">
  <figcaption>Figure 1. What the diagram shows.</figcaption>
</figure>
```

Layout engine and themes are set once in the build script, so every diagram matches.

- **Links**: `link: ./page.html` on a shape makes it open that page. The `./` is required: D2 silently drops a bare `page.html`.
- **Shape of the diagram**: the frame is as wide as the text column and grows up to about 860px tall. Use `direction: down` for a chain of more than four steps; `direction: right` suits short, branching diagrams. A diagram still small at the default fit becomes two.
- **Structure**: shapes and connections, grouped with containers (`sentra: Sentra { ... }`). `shape: cylinder` for a database, `shape: queue` for a broker or topic, `shape: person` for a human.
- **Flow over time**: `shape: sequence_diagram` at the top of the file; actors in the order they first appear.
- **Lifecycle of an aggregate or saga**: shapes as states, connections as transitions labelled with the event.
- **Tables**: `shape: sql_table`. **Domain classes**: `shape: class`.
- Shared looks go in a `classes:` block (`external` with `stroke-dash`, `part` with `shadow`), applied with `class:`. Leave colours to the theme so light and dark both work.
- One idea per diagram. Edge labels are the message name, or two or three words. Shape names are the names used in code and in the ubiquitous language.

## Keeping it current

A design page describes the system as it is meant to be. When the design changes, edit the source page and its `.d2` files in the same change, set `updated`, and rebuild; history lives in version control and in ADRs.
