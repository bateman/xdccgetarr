// A stand-in for XG to look at the UI without IRC: serves dist/ at /
// and a fake /api/v1 (username "xdccgetarr", password "test"). For CI screenshots and `npm run mock`.
// Never deployed: the image serves dist/ from XG itself.
import fs from 'fs';
import http from 'http';
import path from 'path';
import { fixtures } from './fixtures.mjs';

const dist = path.resolve(import.meta.dirname, '../dist');
const port = Number(process.env.PORT ?? 5558);
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.png': 'image/png', '.woff2': 'font/woff2' };

function json(res, status, body) {
  res.writeHead(status, { 'Content-Type': 'application/json' });
  res.end(body === undefined ? undefined : JSON.stringify(body));
}

function readBody(req) {
  return new Promise((resolve) => {
    const chunks = [];
    req.on('data', (chunk) => chunks.push(chunk));
    req.on('end', () => {
      const data = Buffer.concat(chunks);
      // a backup to restore is the zip itself
      if (req.headers['content-type'] === 'application/zip') return resolve({ zip: data });
      resolve(data.length ? JSON.parse(data.toString('utf8')) : undefined);
    });
  });
}

async function api(req, res, route) {
  const loggedIn = /(?:^|; )mock=1(?:;|$)/.test(req.headers.cookie ?? '');
  // the cookie mockDefault=1: XG still has its default password (the Authentication Required modal)
  const passwordIsDefault = /(?:^|; )mockDefault=1(?:;|$)/.test(req.headers.cookie ?? '');
  if (route === '/auth') {
    return json(res, 200, { loggedIn, authenticationMethod: 'forms', loginRequired: true, ...(loggedIn ? { passwordIsDefault } : {}) });
  }
  if (route === '/login') {
    const body = await readBody(req);
    if (typeof body?.username !== 'string' || typeof body?.password !== 'string') return json(res, 400, { message: 'username and password are required' });
    if (body.username.toLowerCase() !== 'xdccgetarr' || body.password !== 'test') return json(res, 401, { message: 'Incorrect Username or Password' });
    res.setHeader('Set-Cookie', 'mock=1; Path=/; HttpOnly; SameSite=Strict');
    return json(res, 204);
  }
  // the reset of a lost password, without the login: the mock's token is in no log, it is "mock-reset-token-0001"
  if (route === '/reset-password/request') return json(res, 200, { tokenUnavailable: false });
  if (route === '/reset-password') {
    const body = await readBody(req);
    if (!body?.username?.trim() || !body?.password?.trim() || body.password !== body.passwordConfirmation) {
      return json(res, 400, { message: 'Username and password are required, and the passwords must match', resetInvalid: true });
    }
    return body.token === 'mock-reset-token-0001' ? json(res, 204) : json(res, 401, { message: 'Invalid or expired reset token', resetFailed: true });
  }
  if (!loggedIn) return json(res, 401, { message: 'not logged in' });
  if (!req.headers['x-requested-with']) return json(res, 403, { message: 'missing X-Requested-With' });
  if (route === '/logout') {
    res.setHeader('Set-Cookie', 'mock=; Path=/; Max-Age=0');
    return json(res, 204);
  }
  const found = fixtures(req.method, route, await readBody(req));
  if (found === undefined) return json(res, 404, { message: 'not found' });
  if (found.status >= 400) return json(res, found.status, found.body ?? { message: found.message });
  if (found.status === 204) return json(res, 204);
  if (found.bytes instanceof Uint8Array) {
    res.writeHead(200, { 'Content-Type': found.contentType ?? 'application/octet-stream' });
    res.end(found.bytes);
    return;
  }
  if (typeof found.text === 'string') {
    res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end(found.text);
    return;
  }
  return json(res, 200, found);
}

// XG_URL_BASE=/xg: below a URL base, as XG with one (its <base href> in index.html)
const urlBase = (process.env.XG_URL_BASE ?? '').replace(/\/+$/, '');

http.createServer((req, res) => {
  const url = new URL(req.url, 'http://localhost');
  if (urlBase && url.pathname !== urlBase && !url.pathname.startsWith(urlBase + '/')) {
    res.writeHead(url.pathname === '/' ? 302 : 404, url.pathname === '/' ? { Location: urlBase + '/' } : {});
    res.end();
    return;
  }
  const pathname = url.pathname.slice(urlBase.length) || '/';
  if (pathname.startsWith('/api/v1')) {
    api(req, res, pathname.slice(7) + url.search).catch((e) => json(res, 500, { message: String(e) }));
    return;
  }
  const file = path.join(dist, path.normalize(pathname));
  const target = file.startsWith(dist + path.sep) && fs.existsSync(file) && fs.statSync(file).isFile() ? file : path.join(dist, 'index.html');
  res.writeHead(200, { 'Content-Type': types[path.extname(target)] ?? 'application/octet-stream' });
  if (target.endsWith('index.html')) {
    res.end(fs.readFileSync(target, 'utf8').replace(/<base href="[^"]*"/, `<base href="${urlBase}/"`));
    return;
  }
  fs.createReadStream(target).pipe(res);
}).listen(port, () => console.log(`mock XG on http://localhost:${port}${urlBase}/`));
