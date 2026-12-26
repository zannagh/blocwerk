/*
 * A same-origin test proxy in front of the real app. The browser only ever talks to this proxy, which forwards
 * everything (WebSockets included, for the Blazor circuit) to the app unchanged, and adds three things the tests
 * cannot get from Playwright's own routing once a service worker sits between the page and the network:
 *
 *   - a request log (GET /__pw/log), so a test can prove a request never reached the server, with the names of the
 *     cookies each answer sets or deletes (a page the service worker answers shows no Set-Cookie in the browser);
 *   - fault rules (POST /__pw/faults), so a test can make one path answer 404 or 503, or drop the connection (`drop`,
 *     that path unreachable), delay it (`delay` ms), hold it until the rules change (`hold`), rewrite a page's body (`rewrite`, with `headers` overriding the
 *     app's: a `no-store` answer the app would give a kiosk that may keep nothing), or answer a fixed 200 body
 *     (`body`, with `headers`: an older build's file) or a file's bytes (`file`), without touching the app or the
 *     database;
 *   - fixed pages for the Clear-Site-Data probes (GET /__pw/csd?status=200|302, /__pw/cacheable, /__pw/blank);
 *   - the server unreachable as a whole (POST /__pw/unreachable): every open connection is closed and the port stops
 *     listening, so a connect is refused, as with a server that is down. Cleared by the next POST /__pw/faults.
 *
 * Prefer `unreachable` over a `drop` rule for '.*' wherever a test means "no network": Playwright's Linux WebKit
 * (WPE, libsoup) crashes its network process now and then when requests die on open connections, and that process
 * holds the service worker registry, so the page silently loses its worker. A refused connect never does that.
 *
 * The app sees one client address per test (POST /__pw/person moves on to the next): it counts by address what a
 * stranger may do, and a whole run from a single one would use that up.
 *
 * The control API (log, mark, faults, person) is also served on a port of its own, which stays up while the proxy's port is
 * closed; `unreachable` is served only there.
 *
 * Control paths are under /__pw/ and never forwarded. The proxy holds no state the app relies on.
 */
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';

const CONTROL = '/__pw/';

export async function startProxy(appPort) {
    const state = { log: [], faults: [], setUnreachable: null, person: 0 };

    const server = http.createServer((req, res) => {
        // The control API is always answered; the probe pages under /__pw/ are subject to the fault rules like the app.
        if (isControlApi(req.url)) {
            control(state, req, res);
            return;
        }
        req.headers['x-forwarded-for'] = addressOf(state);
        // `cookie`: a short fingerprint of the Cookie header, so a test can tell which identity a request carried.
        const cookie = req.headers.cookie ? createHash('sha256').update(req.headers.cookie).digest('hex').slice(0, 8) : null;
        const entry = { seq: state.log.length, method: req.method, url: req.url, status: null, cookie };
        state.log.push(entry);
        const fault = state.faults.find(f => (!f.method || f.method === req.method) && new RegExp(f.path).test(req.url.split('?')[0]));
        if (fault && fault.drop) {
            // The connection dies without an answer. For the whole server down, see `unreachable` above.
            entry.fault = true;
            req.socket.destroy();
            return;
        }
        if (fault && fault.hold) {
            // Forwarded unchanged once the test has set other rules.
            const held = setInterval(() => {
                if (!state.faults.includes(fault)) {
                    clearInterval(held);
                    forward(appPort, req, res, entry);
                }
            }, 50);
            return;
        }
        if (fault && fault.delay) {
            // A slow server: the request is forwarded unchanged after `delay` ms.
            setTimeout(() => forward(appPort, req, res, entry), fault.delay);
            return;
        }
        if (fault && fault.rewrite) {
            forwardRewritten(appPort, req, res, entry, fault.rewrite, fault.headers);
            return;
        }
        if (fault && typeof fault.file === 'string') {
            // A fixed answer read from a file (binary, e.g. the budget gate's splat), streamed as it is.
            entry.status = 200;
            entry.fault = true;
            res.writeHead(200, { 'cache-control': 'no-store', 'content-length': fs.statSync(fault.file).size, ...(fault.headers || {}) });
            fs.createReadStream(fault.file).pipe(res);
            return;
        }
        if (fault && typeof fault.body === 'string') {
            // A fixed answer in place of the app's, e.g. the released service worker of an older build.
            entry.status = 200;
            entry.fault = true;
            res.writeHead(200, { 'cache-control': 'no-store', ...(fault.headers || {}) });
            res.end(fault.body);
            return;
        }
        if (fault) {
            entry.status = fault.status;
            entry.fault = true;
            res.writeHead(fault.status, { 'content-type': 'text/plain', 'cache-control': 'no-store' });
            res.end(`fault ${fault.status}`);
            return;
        }
        if (req.url.startsWith(CONTROL)) {
            control(state, req, res);
            return;
        }
        forward(appPort, req, res, entry);
    });

    server.on('upgrade', (req, socket, head) => tunnel(appPort, req, socket, head, addressOf(state)));

    const sockets = new Set();
    server.on('connection', socket => {
        sockets.add(socket);
        socket.on('close', () => sockets.delete(socket));
    });
    const port = await listen(server, 0);
    state.setUnreachable = async on => {
        if (on && server.listening) {
            const closed = new Promise(resolve => server.close(() => resolve()));
            for (const socket of sockets) {
                socket.destroy();
            }
            await closed;
        } else if (!on && !server.listening) {
            await listen(server, port);
        }
    };

    const controlServer = http.createServer((req, res) => control(state, req, res, true));
    const controlPort = await listen(controlServer, 0);
    return {
        port,
        controlPort,
        close: async () => {
            await state.setUnreachable(false);
            await Promise.all([closeServer(server), closeServer(controlServer)]);
        }
    };
}

function listen(server, port) {
    return new Promise((resolve, reject) => {
        server.once('error', reject);
        server.listen(port, '127.0.0.1', () => {
            server.off('error', reject);
            resolve(server.address().port);
        });
    });
}

function isControlApi(url) {
    return /^\/__pw\/(log|mark|faults|person)(\?|$)/.test(url);
}

// From the range set aside for tests of networks (RFC 2544).
const addressOf = ({ person }) => `198.18.${(person >> 8) & 255}.${person & 255}`;

// Names only: the log ends up in traces and test output.
const setCookieNames = headers => [headers['set-cookie'] || []].flat().map(c => c.split('=')[0].trim());

function forward(appPort, req, res, entry) {
    const upstream = http.request({
        host: '127.0.0.1', port: appPort, method: req.method, path: req.url, headers: req.headers
    }, answer => {
        entry.status = answer.statusCode;
        entry.setCookies = setCookieNames(answer.headers);
        res.writeHead(answer.statusCode, answer.rawHeaders);
        answer.pipe(res);
    });
    upstream.on('error', () => {
        entry.status = 502;
        if (!res.headersSent) {
            res.writeHead(502, { 'content-type': 'text/plain' });
        }
        res.end('proxy: app unreachable');
    });
    abortWithClient(res, upstream);
    req.pipe(upstream);
}

// A `rewrite: [from, to]` rule (or a list of such pairs): the app's answer with every `from` in its body replaced
// (uncompressed, so it can be read), and `override` (headers, lower-case names) over the app's own.
function forwardRewritten(appPort, req, res, entry, rewrite, override) {
    const pairs = Array.isArray(rewrite[0]) ? rewrite : [rewrite];
    const { 'accept-encoding': _, ...headers } = req.headers;
    entry.fault = true;
    const upstream = http.request({ host: '127.0.0.1', port: appPort, method: req.method, path: req.url, headers }, answer => {
        const chunks = [];
        answer.on('data', c => chunks.push(c));
        answer.on('end', () => {
            const text = pairs.reduce((t, [from, to]) => t.split(from).join(to), Buffer.concat(chunks).toString('utf8'));
            const body = Buffer.from(text, 'utf8');
            const { 'content-length': __, 'transfer-encoding': ___, ...rest } = answer.headers;
            const sent = { ...rest, ...(override || {}) };
            entry.status = answer.statusCode;
            entry.setCookies = setCookieNames(sent);
            res.writeHead(answer.statusCode, { ...sent, 'content-length': body.length });
            res.end(body);
        });
    });
    upstream.on('error', () => res.destroy());
    abortWithClient(res, upstream);
    req.pipe(upstream);
}

// A browser that goes away before the answer ended (a closed tab or context, `unreachable`) takes the app's request with
// it: without this the upstream connection stays open, and an open feed stream keeps its lease (FeedStreamLimits) for its
// whole lifetime, so a user's later streams in the run meet the per-user cap's 429.
function abortWithClient(res, upstream) {
    res.on('close', () => {
        if (!res.writableFinished) {
            upstream.destroy();
        }
    });
}

// A raw TCP tunnel for the WebSocket upgrade: the request head is replayed, then both sockets are piped.
function tunnel(appPort, req, socket, head, address) {
    const upstream = net.connect(appPort, '127.0.0.1', () => {
        const lines = [`${req.method} ${req.url} HTTP/${req.httpVersion}`];
        for (let i = 0; i < req.rawHeaders.length; i += 2) {
            lines.push(`${req.rawHeaders[i]}: ${req.rawHeaders[i + 1]}`);
        }
        lines.push(`X-Forwarded-For: ${address}`);
        upstream.write(lines.join('\r\n') + '\r\n\r\n');
        if (head && head.length) {
            upstream.write(head);
        }
        socket.pipe(upstream).pipe(socket);
    });
    const close = () => { socket.destroy(); upstream.destroy(); };
    upstream.on('error', close);
    socket.on('error', close);
}

function control(state, req, res, ownPort = false) {
    const url = new URL(req.url, 'http://proxy');
    const send = (status, body, headers = {}) => {
        res.writeHead(status, { 'cache-control': 'no-store', ...headers });
        res.end(body);
    };
    if (url.pathname === '/__pw/log') {
        const since = Number(url.searchParams.get('since') || 0);
        send(200, JSON.stringify(state.log.slice(since)), { 'content-type': 'application/json' });
        return;
    }
    if (url.pathname === '/__pw/mark') {
        send(200, JSON.stringify({ seq: state.log.length }), { 'content-type': 'application/json' });
        return;
    }
    if (url.pathname === '/__pw/person' && req.method === 'POST') {
        state.person++;
        send(204, '');
        return;
    }
    if (url.pathname === '/__pw/faults' && req.method === 'POST') {
        readJson(req).then(async body => {
            state.faults = Array.isArray(body) ? body : [];
            await state.setUnreachable(false);
            send(204, '');
        }, () => send(400, 'bad json'));
        return;
    }
    // Only on the control port: on the proxy's own port the answer would die with the connections it closes.
    if (ownPort && url.pathname === '/__pw/unreachable' && req.method === 'POST') {
        state.setUnreachable(true).then(() => send(204, ''), () => send(500, 'could not close'));
        return;
    }
    if (url.pathname === '/__pw/csd') {
        csdPage(url.searchParams.get('status'), send);
        return;
    }
    if (url.pathname === '/__pw/cacheable') {
        // Fresh for an hour, so the HTTP cache answers it without the server: the probe for what Clear-Site-Data clears.
        send(200, `cacheable ${url.searchParams.get('n') || ''}`, { 'content-type': 'text/plain', 'cache-control': 'private, max-age=3600' });
        return;
    }
    if (url.pathname === '/__pw/blank') {
        send(200, '<!doctype html><title>blank</title><p>blank</p>', { 'content-type': 'text/html; charset=utf-8' });
        return;
    }
    send(404, 'unknown control path');
}

// The Clear-Site-Data probe: the same header on a redirect or on a 200 page, so a test can see which one a browser obeys.
function csdPage(status, send) {
    const headers = { 'clear-site-data': '"cache"' };
    if (status === '302') {
        send(302, '', { ...headers, location: '/__pw/blank' });
        return;
    }
    send(200, '<!doctype html><title>cleared</title><p>cleared</p>', { ...headers, 'content-type': 'text/html; charset=utf-8' });
}

function readJson(req) {
    return new Promise((resolve, reject) => {
        let body = '';
        req.on('data', chunk => { body += chunk; });
        req.on('end', () => {
            try {
                resolve(JSON.parse(body || 'null'));
            } catch (e) {
                reject(e);
            }
        });
        req.on('error', reject);
    });
}

function closeServer(server) {
    return new Promise(resolve => {
        server.close(() => resolve());
        server.closeAllConnections?.();
    });
}
