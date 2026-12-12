// E5/J4: a static server for the *published* web bundle (the same artifact E2 deploys).
// Playwright's webServer starts it, so the browser test needs nothing but Node and the
// bundle on disk. It mirrors a static host — GitHub Pages in particular: the app shell at
// "/" (and at a directory path), the correct MIME types (.wasm especially — the .NET
// runtime's streaming instantiation depends on it), and a 404 for anything else. There is
// no SPA route fallback on purpose: the deployed site is static, and C8's fallback pin is
// a dev-server behavior (`StaticWebAssetSpaFallbackEnabled` is false for Pages).
//
// Usage: node serve.mjs [root] [port]
//   root defaults to $BUNDLE_DIR or ../../bundle/wwwroot; port defaults to $PORT or 4173.

import { createServer } from 'node:http';
import { createReadStream } from 'node:fs';
import { stat } from 'node:fs/promises';
import { extname, join, normalize, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));
const root = resolve(
  process.argv[2] ?? process.env.BUNDLE_DIR ?? join(here, '..', '..', 'bundle', 'wwwroot'),
);
const port = Number(process.argv[3] ?? process.env.PORT ?? 4173);

const mime = new Map(Object.entries({
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
  '.xml': 'application/xml',
  '.wasm': 'application/wasm',
  '.dat': 'application/octet-stream',
  '.br': 'application/octet-stream',
  '.gz': 'application/octet-stream',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
  '.ico': 'image/x-icon',
  '.woff': 'font/woff',
  '.woff2': 'font/woff2',
  '.map': 'application/json; charset=utf-8',
}));

/** The file a URL path maps to, or null when there is no such file (404). */
async function resolveFile(urlPath) {
  let path;
  try {
    path = decodeURIComponent(urlPath.split('?')[0]);
  } catch {
    return null;
  }

  // Normalize, and refuse to escape the bundle root. A trailing slash is a directory.
  const rel = normalize(path).replace(/^([/\\])+/, '');
  const candidate = resolve(root, rel);
  if (candidate !== root && !candidate.startsWith(root + sep)) return null;

  const file = path.endsWith('/') ? join(candidate, 'index.html') : candidate;
  try {
    const info = await stat(file);
    return info.isFile() ? file : null;
  } catch {
    return null;
  }
}

const server = createServer(async (req, res) => {
  const file = await resolveFile(req.url ?? '/');
  if (file === null) {
    res.writeHead(404, { 'content-type': 'text/plain; charset=utf-8' });
    res.end(`not found: ${req.url}`);
    return;
  }

  const info = await stat(file);
  res.writeHead(200, {
    'content-type': mime.get(extname(file).toLowerCase()) ?? 'application/octet-stream',
    'content-length': info.size,
    'cache-control': 'no-store',
  });
  if ((req.method ?? 'GET') === 'HEAD') {
    res.end();
    return;
  }
  createReadStream(file).pipe(res);
});

server.listen(port, '127.0.0.1', () => {
  console.log(`serving ${root} at http://127.0.0.1:${port}/`);
});
