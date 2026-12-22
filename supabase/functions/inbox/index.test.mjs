/**
 * The inbox function's own rules, run against the real file with Deno and
 * PostgREST stubbed: `node --test supabase/functions/inbox/`. No network, no
 * deployment. Node 22.18 or newer strips the types by itself.
 */
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { after, before, beforeEach, test } from 'node:test';

const token = 'selftest-token-'.padEnd(32, 'x');
const digest = createHash('sha256').update(token).digest('hex');
const realFetch = globalThis.fetch;
const writes = [];
let handler;

before(async () => {
  globalThis.Deno = {
    env: { get: (k) => (k === 'SUPABASE_URL' ? 'http://db.invalid' : 'service-key') },
    serve: (h) => { handler = h; },
  };
  globalThis.fetch = async (url, init = {}) => {
    const path = String(url).replace('http://db.invalid/rest/v1/', '');
    if (path.startsWith('inbox_keys')) {
      // One key, for data-usage's drain role only.
      const mine = path.includes('app=eq.data-usage') && path.includes('role=eq.drain');
      return new Response(JSON.stringify(mine ? [{ token_sha256: digest }] : []));
    }
    if (init.method && init.method !== 'GET') writes.push(`${init.method} ${path}`);
    return new Response('[]');
  };
  await import('./index.ts');
});
beforeEach(() => { writes.length = 0; });
after(() => { globalThis.fetch = realFetch; delete globalThis.Deno; });

const call = async (path, body) => (await handler(new Request(`http://fn.invalid/functions/v1/inbox${path}`, {
  method: 'POST', headers: { authorization: `Bearer ${token}` }, body, duplex: 'half',
}))).status;
const ack = (o) => JSON.stringify(o);

test('ack deletes only within its own app', async () => {
  assert.equal(await call('/ack', ack({ done: [1, 2] })), 200);
  assert.deepEqual(writes, ['DELETE inbox_envelopes?app=eq.data-usage&id=in.(1,2)']);
});

test('ack drops ids that are not positive safe integers', async () => {
  assert.equal(await call('/ack', ack({ done: [0, -1, 1.5, 1e300, '7', 5] })), 200);
  assert.deepEqual(writes, ['DELETE inbox_envelopes?app=eq.data-usage&id=in.(5)']);
});

test('ack refuses too many ids before writing anything', async () => {
  assert.equal(await call('/ack', ack({ done: Array.from({ length: 101 }, (_, i) => i + 1) })), 413);
  assert.deepEqual(writes, []);
});

test('ack refuses a body past its cap, chunked or not', async () => {
  const chunks = new ReadableStream({
    start(c) { for (let i = 0; i < 16; i++) c.enqueue(new Uint8Array(64 * 1024)); c.close(); },
  });
  assert.equal(await call('/ack', chunks), 413);
  assert.deepEqual(writes, []);
});

test("another app's mailbox refuses this app's drain token", async () => {
  assert.equal(await call('/screen-time/ack', ack({ done: [1] })), 401);
  assert.deepEqual(writes, []);
});
