// Builds a guide made of chapters: <guide>/src/<name>.html  ->  <guide>/<name>.html
// The guide is docs/tutorial unless another folder is given, such as docs/java-guide.
//
// A source page is an HTML fragment that starts with a header comment:
//   <!--
//   title: Follow an alert
//   order: 3                   (position in the chapter list)
//   summary: One line shown under the title in the chapter list of the start page.
//   -->
// The build wraps the fragment in src/_layout.html, fills in the chapter list and the previous/next links,
// and replaces every
//   <figure class="diagram" data-d2="diagrams/name.d2"> ... </figure>
// with the diagram rendered by D2 and inlined as SVG. A figure with data-bpmn="diagrams/name.bpmn.json" instead
// is a swimlane process diagram drawn by bpmn.mjs. A code block written as
//   <pre data-lang="C#"> ... </pre>
// is taken as plain text: the build escapes it and labels it with its language. Each output page is self-contained.
//
// Usage: node docs/tutorial/build.mjs [guide folder]
// Requires the d2 command-line tool on PATH: https://d2lang.com
import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { renderBpmn } from './bpmn.mjs';

const tutorialDir = resolve(process.argv[2] ?? fileURLToPath(new URL('.', import.meta.url)));
const srcDir = join(tutorialDir, 'src');
// The same engine and themes as the design documents, so diagrams look alike across docs/.
const D2_ARGS = ['--layout', 'elk', '--theme', '0', '--dark-theme', '200', '--pad', '30'];
const FIGURE = /(<figure class="diagram" data-(d2|bpmn)="([^"]+)">)([\s\S]*?)(<\/figure>)/g;
const HEADER = /^\s*<!--([\s\S]*?)-->/;
const CODE = /<pre data-lang="([^"]+)">\n?([\s\S]*?)\n?<\/pre>/g;

const layout = readFileSync(join(srcDir, '_layout.html'), 'utf8');
const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
let failed = false;
const fail = message => { failed = true; console.error(message); };

function renderDiagram(src) {
  const svg = execFileSync('d2', [...D2_ARGS, join(tutorialDir, src), '-'],
    { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 64 * 1024 * 1024 });
  return svg
    .replace(/^<\?xml[^>]*\?>/, '')
    // Drop D2's canvas rectangle so the diagram sits on the page's own frame.
    .replace(/<rect [^>]*class=" fill-N7" stroke-width="0" \/>/, '')
    .trim();
}

const chapters = readdirSync(srcDir)
  .filter(file => file.endsWith('.html') && !file.startsWith('_'))
  .map(file => {
    const source = readFileSync(join(srcDir, file), 'utf8');
    const header = source.match(HEADER);
    if (!header) { fail(`${file}: missing header comment`); return null; }
    const meta = Object.fromEntries(header[1].split('\n')
      .map(line => line.match(/^\s*([a-z]+):\s*(.+?)\s*$/)).filter(Boolean).map(m => [m[1], m[2]]));
    if (!meta.title || !meta.order) { fail(`${file}: header needs a title and an order`); return null; }
    return { file, title: meta.title, order: Number(meta.order), summary: meta.summary ?? '', body: source.replace(HEADER, '').trim() };
  })
  .filter(Boolean)
  .sort((a, b) => a.order - b.order);

const files = chapters.map(chapter => chapter.file);
const cards = chapters.slice(1).map((chapter, index) =>
  `<a href="${chapter.file}"><b>${index + 2}. ${escape(chapter.title)}</b><span>${escape(chapter.summary)}</span></a>`).join('\n');

chapters.forEach((chapter, index) => {
  let diagrams = 0;
  const content = chapter.body
    .replace('{{chapters}}', cards)
    .replace(CODE, (whole, lang, code) => `<pre class="lang"><span class="lang-label">${escape(lang)}</span><code>${escape(code)}</code></pre>`)
    .replace(FIGURE, (whole, open, kind, src, body, close) => {
      const caption = body.match(/<figcaption>[\s\S]*?<\/figcaption>/)?.[0] ?? '';
      try {
        const svg = kind === 'bpmn'
          ? renderBpmn(JSON.parse(readFileSync(join(tutorialDir, src), 'utf8')))
          : renderDiagram(src);
        diagrams++;
        return `${open}\n${svg}\n${caption}\n${close}`;
      } catch (err) {
        fail(`${chapter.file}: ${src}: ${String(err.stderr || err.message).trim()}`);
        return `${open}\n<div class="diagram-error">Diagram failed to render: ${escape(src)}</div>\n${caption}\n${close}`;
      }
    });

  // Every link to another chapter must point at a chapter that exists.
  for (const [, href] of content.matchAll(/href="(?:\.\/)?([a-z0-9-]+\.html)(?:#[^"]*)?"/g)) {
    if (!files.includes(href)) fail(`${chapter.file}: link to missing page ${href}`);
  }

  const nav = chapters.map((other, position) =>
    `<a href="${other.file}"${other === chapter ? ' class="current" aria-current="page"' : ''}><i>${position + 1}</i>${escape(other.title)}</a>`).join('\n    ');
  const previous = chapters[index - 1];
  const next = chapters[index + 1];
  const values = {
    title: escape(chapter.title),
    chapter: `Chapter ${index + 1} of ${chapters.length}`,
    nav,
    content,
    previous: previous ? `<a class="prev" href="${previous.file}"><small>Previous</small>${escape(previous.title)}</a>` : '<span></span>',
    next: next ? `<a class="next" href="${next.file}"><small>Next</small>${escape(next.title)}</a>` : '<span></span>',
  };
  writeFileSync(join(tutorialDir, chapter.file), layout.replace(/\{\{(\w+)\}\}/g, (whole, key) => values[key] ?? whole));
  console.log(`${chapter.file}: ${diagrams} diagram(s)`);
});

process.exit(failed ? 1 : 0);
