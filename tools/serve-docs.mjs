// Serves docs/ on http://localhost:4173 as GitHub Pages does, so links between pages work in any viewer.
// Usage: node tools/serve-docs.mjs
import { createServer } from 'node:http';
import { readFile, stat } from 'node:fs/promises';
import { extname, join, normalize, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(fileURLToPath(new URL('../docs', import.meta.url)));
const port = Number(process.env.PORT ?? 4173);
const types = {
  '.html': 'text/html; charset=utf-8', '.md': 'text/plain; charset=utf-8',
  '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.d2': 'text/plain; charset=utf-8',
};

createServer(async (req, res) => {
  try {
    const asked = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
    // A folder serves its index.html, as on GitHub Pages.
    const path = asked.endsWith('/') ? `${asked}index.html` : asked;
    const file = normalize(join(root, path));
    if (!file.startsWith(root + sep) || !(await stat(file)).isFile()) throw new Error('not a file in docs');
    res.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream' });
    res.end(await readFile(file));
  } catch {
    res.writeHead(404, { 'Content-Type': 'text/plain' });
    res.end('Not found');
  }
}).listen(port, '127.0.0.1', () => console.log(`design docs at http://localhost:${port}/`));
