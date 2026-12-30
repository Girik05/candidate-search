#!/usr/bin/env node
// Search load generator (no dependencies; Node >= 20).
//
//   node bench.mjs --base http://localhost:5080 --label 1m-idle --out ../results/1m \
//                  [--scenarios unfiltered,education] [--concurrency 8] [--requests 500] \
//                  [--warmup 50] [--timeout-ms 30000]
//
// Per scenario: log in (fresh token), run --warmup requests and DISCARD them,
// then run --requests measured requests with --concurrency workers. Latency is
// end-to-end on the client: request start -> full body read. The API's
// Server-Timing header (Diagnostics:ServerTiming=true) splits it into
//   db-count  time awaiting the COUNT query (EF + Npgsql + PostgreSQL)
//   db-page   time awaiting the page query  (EF + Npgsql + PostgreSQL)
//   app       server time from the first middleware to the response start
// so "e2e - app" is Kestrel + transport + client overhead.
//
// Writes <out>/<label>.json (summary + per-request samples) and prints a
// markdown table.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { parseArgs } from 'node:util';
import { SCENARIOS } from './scenarios.mjs';

const { values: args } = parseArgs({
  options: {
    base: { type: 'string', default: 'http://localhost:5080' },
    label: { type: 'string', default: 'run' },
    out: { type: 'string', default: '.' },
    scenarios: { type: 'string', default: SCENARIOS.map((s) => s.name).join(',') },
    concurrency: { type: 'string', default: '8' },
    requests: { type: 'string', default: '500' },
    warmup: { type: 'string', default: '50' },
    'timeout-ms': { type: 'string', default: '30000' },
    tenant: { type: 'string', default: 'alpha' },
    email: { type: 'string', default: 'user@example.com' },
    password: { type: 'string', default: 'Password@123' },
  },
});

const CONCURRENCY = Number(args.concurrency);
const REQUESTS = Number(args.requests);
const WARMUP = Number(args.warmup);
const TIMEOUT_MS = Number(args['timeout-ms']);

const fill = (path) =>
  path.replace(/\$\{(\w+)\}/g, (_, name) => {
    const v = process.env[name];
    if (v === undefined || v === '') throw new Error(`scenario needs environment variable ${name}`);
    return encodeURIComponent(v);
  });

async function login() {
  const res = await fetch(`${args.base}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ tenant: args.tenant, email: args.email, password: args.password }),
  });
  if (!res.ok) throw new Error(`login failed: HTTP ${res.status}`);
  return (await res.json()).token;
}

function parseServerTiming(header) {
  const out = {};
  for (const part of (header ?? '').split(',')) {
    const m = part.trim().match(/^([\w-]+);dur=([\d.]+)$/);
    if (m) out[m[1]] = Number(m[2]);
  }
  return out;
}

async function one(url, token) {
  const t0 = performance.now();
  try {
    const res = await fetch(url, {
      headers: { Authorization: `Bearer ${token}` },
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    await res.arrayBuffer(); // latency includes the whole body
    const ms = performance.now() - t0;
    return { ms, status: res.status, ok: res.ok, timeout: false, st: parseServerTiming(res.headers.get('server-timing')) };
  } catch (e) {
    const timeout = e?.name === 'TimeoutError';
    return { ms: performance.now() - t0, status: 0, ok: false, timeout, error: timeout ? 'timeout' : String(e?.message ?? e), st: {} };
  }
}

async function run(url, token, n) {
  const samples = new Array(n);
  let next = 0;
  const t0 = performance.now();
  await Promise.all(
    Array.from({ length: Math.min(CONCURRENCY, n) }, async () => {
      while (next < n) {
        const i = next++;
        samples[i] = await one(url, token);
      }
    }),
  );
  return { samples, wallSeconds: (performance.now() - t0) / 1000 };
}

const pct = (sorted, p) => (sorted.length === 0 ? null : sorted[Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1)]);
const r1 = (x) => (x === null || Number.isNaN(x) ? null : Math.round(x * 10) / 10);
function dist(values) {
  const v = values.filter((x) => typeof x === 'number').sort((a, b) => a - b);
  if (v.length === 0) return null;
  const avg = v.reduce((a, b) => a + b, 0) / v.length;
  return { n: v.length, avg: r1(avg), p50: r1(pct(v, 50)), p95: r1(pct(v, 95)), p99: r1(pct(v, 99)), max: r1(v[v.length - 1]) };
}

const selected = args.scenarios.split(',').map((name) => {
  const s = SCENARIOS.find((x) => x.name === name);
  if (!s) throw new Error(`unknown scenario ${name}`);
  return s;
});

mkdirSync(args.out, { recursive: true });
const results = [];
for (const s of selected) {
  const url = args.base + fill(s.path);
  const token = await login();
  await run(url, token, WARMUP); // discarded
  const { samples, wallSeconds } = await run(url, token, REQUESTS);
  const ok = samples.filter((x) => x.ok);
  const statusCounts = {};
  for (const x of samples) statusCounts[x.status] = (statusCounts[x.status] ?? 0) + 1;
  const result = {
    scenario: s.name,
    description: s.description,
    path: fill(s.path),
    concurrency: CONCURRENCY,
    warmupDiscarded: WARMUP,
    requests: REQUESTS,
    wallSeconds: r1(wallSeconds),
    rps: r1(REQUESTS / wallSeconds),
    errors: samples.filter((x) => !x.ok && !x.timeout).length,
    timeouts: samples.filter((x) => x.timeout).length,
    statusCounts,
    e2eMs: dist(ok.map((x) => x.ms)),
    server: {
      dbCountMs: dist(ok.map((x) => x.st['db-count'])),
      dbPageMs: dist(ok.map((x) => x.st['db-page'])),
      dbTotalMs: dist(ok.map((x) => (x.st['db-count'] ?? 0) + (x.st['db-page'] ?? 0))),
      appMs: dist(ok.map((x) => x.st.app)),
    },
    outsideAppMs: dist(ok.filter((x) => x.st.app !== undefined).map((x) => x.ms - x.st.app)),
    firstErrors: samples.filter((x) => !x.ok).slice(0, 3).map((x) => x.error ?? `HTTP ${x.status}`),
  };
  results.push({ ...result, samples: samples.map((x) => ({ ms: r1(x.ms), status: x.status, ...x.st })) });
  console.log(
    `${s.name.padEnd(16)} rps=${String(result.rps).padStart(7)}  avg=${result.e2eMs?.avg}ms p95=${result.e2eMs?.p95}ms` +
      `  db(count/page avg)=${result.server.dbCountMs?.avg}/${result.server.dbPageMs?.avg}ms  app=${result.server.appMs?.avg}ms` +
      `  errors=${result.errors} timeouts=${result.timeouts}`,
  );
}

writeFileSync(join(args.out, `${args.label}.json`), JSON.stringify({ label: args.label, base: args.base, at: new Date().toISOString(), results }, null, 1));

const head = '| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |';
const rows = results.map((r) =>
  `| ${r.scenario} | ${r.rps} | ${r.e2eMs?.avg} | ${r.e2eMs?.p50} | ${r.e2eMs?.p95} | ${r.e2eMs?.p99} | ${r.e2eMs?.max} | ` +
  `${r.server.dbCountMs?.avg ?? '–'} / ${r.server.dbCountMs?.p95 ?? '–'} | ${r.server.dbPageMs?.avg ?? '–'} / ${r.server.dbPageMs?.p95 ?? '–'} | ` +
  `${r.server.appMs?.avg ?? '–'} | ${r.outsideAppMs?.avg ?? '–'} | ${r.errors} | ${r.timeouts} |`);
const table = [`**${args.label}** — concurrency ${CONCURRENCY}, ${REQUESTS} measured requests per scenario (${WARMUP} warm-up discarded)`, '', head, head.replace(/[^|]+/g, '---'), ...rows, ''].join('\n');
writeFileSync(join(args.out, `${args.label}.md`), table);
console.log(`\n${table}`);
