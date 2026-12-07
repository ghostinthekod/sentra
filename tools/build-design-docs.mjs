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
//   -->
// The build wraps the fragment in src/_layout.html (styles and scripts), and replaces every
//   <figure class="diagram" data-d2="diagrams/name.d2"> ... </figure>
// with the diagram rendered by D2 and inlined as SVG. Each output page is self-contained.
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

const layout = readFileSync(join(srcDir, '_layout.html'), 'utf8');
const adrFiles = readdirSync(adrDir).filter(f => /^\d{4}-.*\.md$/.test(f));
const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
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

const pages = readdirSync(srcDir).filter(f => f.endsWith('.html') && !f.startsWith('_'));
for (const page of pages) {
  const source = readFileSync(join(srcDir, page), 'utf8');
  const header = source.match(HEADER);
  if (!header) { fail(`${page}: missing header comment`); continue; }
  const meta = Object.fromEntries(header[1].split('\n').map(l => l.match(/^\s*([a-z]+):\s*(.+?)\s*$/)).filter(Boolean).map(m => [m[1], m[2]]));
  if (!meta.title) { fail(`${page}: header has no title`); continue; }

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
    if (!pages.includes(href)) fail(`${page}: link to missing page ${href}`);
  }

  const adrs = (meta.adrs ?? '').split(',').map(s => s.trim()).filter(s => s && s !== 'none').map(n => {
    const file = adrFiles.find(f => f.startsWith(n + '-'));
    if (!file) { fail(`${page}: ADR ${n} not found in docs/adr`); return escape(n); }
    return `<a href="../adr/${file}">${n}</a>`;
  }).join(', ') || 'none';
  const status = (meta.status ?? 'draft').toLowerCase();
  const values = {
    title: escape(meta.title),
    kind: escape(meta.kind ?? 'Design document'),
    status,
    statusLabel: status[0].toUpperCase() + status.slice(1),
    updated: escape(meta.updated ?? ''),
    module: escape(meta.module ?? 'All'),
    adrs,
    up: meta.up ? `<a class="up" href="${meta.up}">&larr; Back to ${meta.up === 'system-overview.html' ? 'system overview' : 'previous page'}</a>` : '',
    content,
  };
  const html = layout.replace(/\{\{(\w+)\}\}/g, (whole, key) => (key in values ? values[key] : whole));
  writeFileSync(join(designDir, page), html);
  console.log(`${page}: built, ${diagrams} diagram(s)`);
}
process.exitCode = failed ? 1 : 0;
