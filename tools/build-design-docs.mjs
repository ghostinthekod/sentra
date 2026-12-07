// Builds the design documents: docs/design/src/<name>.html  ->  docs/design/<name>.html
//
// A source page is an HTML fragment that starts with a header comment:
//   <!--
//   title: Ingestion API
//   kind: Component            (the small label above the title; default "Design document")
//   status: draft              (draft | accepted | superseded)
//   updated: 2026-12-04
//   module: Ingestion
//   adrs: 0001, 0002           (numbers of files in docs/adr/)
//   up: system-overview.html   (optional: the page this one is reached from)
//   toc: deep                  (optional: the contents rail also lists the h3 headings)
//   -->
// The build wraps the fragment in src/_layout.html (styles and scripts), and replaces every
//   <figure class="diagram" data-d2="diagrams/name.d2"> ... </figure>
// with the diagram rendered by D2 and inlined as SVG. Each output page is self-contained.
//
// It also writes docs/design/index.html, the contents: every page grouped by kind, with the first sentence of its
// lead, and every ADR with its status. It is made from the headers, so a new page or ADR appears there by itself.
//
// Usage: node tools/build-design-docs.mjs
// Requires the d2 command-line tool on PATH: https://d2lang.com
import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const designDir = resolve(fileURLToPath(new URL('../docs/design', import.meta.url)));
const srcDir = join(designDir, 'src');
const adrDir = resolve(designDir, '../adr');
const D2_ARGS = ['--layout', 'elk', '--theme', '0', '--dark-theme', '200', '--pad', '30'];
const FIGURE = /(<figure class="diagram" data-d2="([^"]+)">)([\s\S]*?)(<\/figure>)/g;
const HEADER = /^\s*<!--([\s\S]*?)-->/;
const CONTENTS = 'index.html';
const OVERVIEW = 'system-overview.html';
// ADRs are Markdown: link to GitHub, which renders them, so the links also work on GitHub Pages.
const ADR_BASE = 'https://github.com/ghostinthekod/sentra/blob/main/docs/adr/';

const layout = readFileSync(join(srcDir, '_layout.html'), 'utf8');
const adrFiles = readdirSync(adrDir).filter(f => /^\d{4}-.*\.md$/.test(f)).sort();
const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const fill = values => layout.replace(/\{\{(\w+)\}\}/g, (whole, key) => (key in values ? values[key] : whole));
let failed = false;
const fail = message => { failed = true; console.error(message); };

function renderDiagram(page, src) {
  const svg = execFileSync('d2', [...D2_ARGS, join(designDir, src), '-'],
    { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 64 * 1024 * 1024 });
  return svg
    .replace(/^<\?xml[^>]*\?>/, '')
    // Drop D2's canvas rectangle so the diagram sits on the page's own frame.
    .replace(/<rect [^>]*class=" fill-N7" stroke-width="0" \/>/, '')
    .trim();
}

function backLink(up) {
  if (!up) return '';
  const to = { [CONTENTS]: 'contents', [OVERVIEW]: 'system overview' }[up] ?? 'previous page';
  return `<a class="up" href="${up}">&larr; Back to ${to}</a>`;
}

// The first sentence of the page's lead paragraph, as plain text, for its card in the contents.
function firstSentence(source) {
  const lead = source.match(/<p class="lead">([\s\S]*?)<\/p>/)?.[1] ?? '';
  const text = lead.replace(/<[^>]+>/g, '').replace(/\s+/g, ' ').trim();
  return text.match(/^.*?[.:](?=\s|$)/)?.[0] ?? text;
}

const pages = readdirSync(srcDir).filter(f => f.endsWith('.html') && !f.startsWith('_'));
if (pages.includes(CONTENTS)) fail(`src/${CONTENTS}: the contents page is generated; give the page another name`);
const built = [];

for (const page of pages) {
  const source = readFileSync(join(srcDir, page), 'utf8');
  const header = source.match(HEADER);
  if (!header) { fail(`${page}: missing header comment`); continue; }
  const meta = Object.fromEntries(header[1].split(/\r?\n/).map(l => l.match(/^\s*([a-z]+):\s*(.+?)\s*$/)).filter(Boolean).map(m => [m[1], m[2]]));
  if (!meta.title) { fail(`${page}: header has no title`); continue; }
  built.push({ page, meta, lead: firstSentence(source) });

  let diagrams = 0;
  const content = source.replace(HEADER, '').trim().replace(FIGURE, (whole, open, src, body, close) => {
    const caption = body.match(/<figcaption>[\s\S]*?<\/figcaption>/)?.[0] ?? '';
    try {
      const svg = renderDiagram(page, src);
      diagrams++;
      return `${open}\n${svg}\n${caption}\n${close}`;
    } catch (err) {
      fail(`${page}: ${src}: ${String(err.stderr || err.message).trim()}`);
      return `${open}\n<div class="diagram-error">Diagram failed to render: ${escape(src)}</div>\n${caption}\n${close}`;
    }
  });

  // Every link to another design page must point at a page that exists.
  for (const [, href] of content.matchAll(/href="(?:\.\/)?([a-z0-9-]+\.html)(?:#[^"]*)?"/g)) {
    if (!pages.includes(href) && href !== CONTENTS) fail(`${page}: link to missing page ${href}`);
  }

  const adrs = (meta.adrs ?? '').split(',').map(s => s.trim()).filter(s => s && s !== 'none').map(n => {
    const file = adrFiles.find(f => f.startsWith(n + '-'));
    if (!file) { fail(`${page}: ADR ${n} not found in docs/adr`); return escape(n); }
    return `<a href="${ADR_BASE}${file}">${n}</a>`;
  }).join(', ') || 'none';
  const status = (meta.status ?? 'draft').toLowerCase();
  writeFileSync(join(designDir, page), fill({
    title: escape(meta.title),
    kind: escape(meta.kind ?? 'Design document'),
    status,
    statusLabel: status[0].toUpperCase() + status.slice(1),
    updated: escape(meta.updated ?? ''),
    module: escape(meta.module ?? 'All'),
    adrs,
    up: backLink(meta.up),
    tocHeadings: meta.toc === 'deep' ? 'main h2, main h3' : 'main h2',
    content,
  }));
  console.log(`${page}: built, ${diagrams} diagram(s)`);
}

function cards(entries) {
  const card = ({ page, meta, lead }) => `  <a href="${page}"><b>${escape(meta.title)}</b><span>${escape(lead)}</span></a>`;
  return `<div class="parts">\n${entries.map(card).join('\n')}\n</div>`;
}

function adrTable() {
  const rows = adrFiles.map(file => {
    const text = readFileSync(join(adrDir, file), 'utf8');
    const [, number, title] = text.match(/^#\s*(\d{4})\.\s*(.+?)\s*$/m) ?? [, file.slice(0, 4), file];
    const status = text.match(/\*\*Status\*\*:\s*(.+?)\s*$/m)?.[1] ?? '';
    return `  <tr><td><a href="${ADR_BASE}${file}">${number}</a></td><td>${escape(title)}</td><td>${escape(status)}</td></tr>`;
  });
  return `<div class="table"><table>\n  <tr><th>ADR</th><th>Decision</th><th>Status</th></tr>\n${rows.join('\n')}\n</table></div>`;
}

function writeContents() {
  const byTitle = (a, b) => a.meta.title.localeCompare(b.meta.title);
  const ofKind = kind => built.filter(({ page, meta }) => page !== OVERVIEW && (meta.kind ?? 'Design document') === kind).sort(byTitle);
  const overview = built.filter(({ page }) => page === OVERVIEW);
  const designs = ofKind('Design document');
  const components = ofKind('Component');
  // Any other kind, such as Reference, gets a section of its own, headed by the kind.
  const otherKinds = [...new Set(built.map(({ meta }) => meta.kind ?? 'Design document'))]
    .filter(kind => kind !== 'Design document' && kind !== 'Component').sort();
  const content = [
    `<p class="lead">Every design page of Sentra, and the decisions behind them. Start with the system overview: it is the map, and each part of its diagram opens that part's page.</p>`,
    `<h2>Start here</h2>`, cards(overview),
    `<h2>Design documents</h2>`, `<p>How a module, or a flow across modules, works and why: for someone about to build or change it.</p>`, cards(designs),
    `<h2>Components</h2>`, `<p>What one part does, in plain words: for someone meeting it for the first time.</p>`, cards(components),
    ...otherKinds.flatMap(kind => [`<h2>${escape(kind)}</h2>`, cards(ofKind(kind))]),
    `<h2>Decisions</h2>`, `<p>The architecture decision records in <code>docs/adr/</code>: each one decision, with its reasons and what was given up.</p>`, adrTable(),
  ].join('\n\n');
  writeFileSync(join(designDir, CONTENTS), fill({
    title: 'Sentra design documents',
    kind: 'Contents',
    status: 'accepted',
    statusLabel: 'Generated',
    updated: escape(built.map(({ meta }) => meta.updated ?? '').sort().at(-1) ?? ''),
    module: 'All',
    adrs: `${adrFiles.length} decisions`,
    up: '',
    tocHeadings: 'main h2',
    content,
  }));
  console.log(`${CONTENTS}: built, ${built.length} page(s), ${adrFiles.length} ADR(s)`);
}

writeContents();
process.exitCode = failed ? 1 : 0;
