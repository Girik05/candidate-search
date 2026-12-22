#!/usr/bin/env node
// Builds the tables for RESULTS.md from the raw result files, so no number in
// the report is copied by hand.
//
//   node benchmark/analysis/summarize.mjs > benchmark/results/SUMMARY.md
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const R = join(import.meta.dirname, '..', 'results');
const STAGES = ['100k', '1m', '10m'].filter((s) => existsSync(join(R, s, 'search-idle.json')));
const read = (...p) => JSON.parse(readFileSync(join(R, ...p), 'utf8'));
const byName = (file) => Object.fromEntries(file.results.map((r) => [r.scenario, r]));
const f = (x) => (x === null || x === undefined ? '–' : String(x));
const pctChange = (a, b) => (a && b ? `${b >= a ? '+' : ''}${Math.round(((b - a) / a) * 100)}%` : '–');
const out = [];
const table = (head, rows) => {
  out.push(`| ${head.join(' | ')} |`, `|${head.map(() => '---').join('|')}|`, ...rows.map((r) => `| ${r.map(f).join(' | ')} |`), '');
};

// ---------- load ----------
out.push('### Data load', '');
const csv = readFileSync(join(R, 'load-times.csv'), 'utf8').trim().split('\n').slice(1)
  .map((l) => l.match(/("[^"]*"|[^,]+)/g).map((c) => c.replace(/^"|"$/g, '')));
table(['target rows', 'rows inserted', 'mode', 'insert s', 'insert rows/s', 'index build s', 'VACUUM ANALYZE s', 'resulting size'],
  csv.map((c) => [Number(c[1]).toLocaleString('en'), Number(c[2]).toLocaleString('en'), c[3], c[4], Number(c[5]).toLocaleString('en'),
                  c[6], c[7], c[9]]));

// ---------- search, per stage ----------
for (const s of STAGES) {
  const res = read(s, 'search-idle.json').results;
  const r0 = res[0];
  out.push(`### Search — ${s} (concurrency ${r0.concurrency}, ${r0.requests} measured requests per scenario, ${r0.warmupDiscarded} warm-up discarded)`, '');
  table(['scenario', 'req/s', 'avg ms', 'p50', 'p95', 'p99', 'max', 'errors', 'timeouts', 'DB COUNT avg', 'DB page avg', 'DB share of app', 'app avg', 'outside app avg'],
    res.map((r) => {
      const db = (r.server.dbCountMs?.avg ?? 0) + (r.server.dbPageMs?.avg ?? 0);
      return [r.scenario, r.rps, r.e2eMs?.avg, r.e2eMs?.p50, r.e2eMs?.p95, r.e2eMs?.p99, r.e2eMs?.max, r.errors, r.timeouts,
              r.server.dbCountMs?.avg, r.server.dbPageMs?.avg,
              r.server.appMs?.avg ? `${Math.round((db / r.server.appMs.avg) * 100)}%` : '–', r.server.appMs?.avg, r.outsideAppMs?.avg];
    }));
}

// ---------- scaling across stages ----------
if (STAGES.length > 1) {
  out.push('### Scaling across stages — p95 ms (avg ms)', '');
  const per = Object.fromEntries(STAGES.map((s) => [s, byName(read(s, 'search-idle.json'))]));
  const names = read(STAGES[0], 'search-idle.json').results.map((r) => r.scenario);
  table(['scenario', ...STAGES], names.map((n) => [n, ...STAGES.map((s) => (per[s][n] ? `${per[s][n].e2eMs?.p95} (${per[s][n].e2eMs?.avg})` : '–'))]));
  out.push('### Scaling across stages — req/s', '');
  table(['scenario', ...STAGES], names.map((n) => [n, ...STAGES.map((s) => per[s][n]?.rps)]));
}

// ---------- COUNT vs page ----------
out.push('### Where the database time goes: COUNT vs page query (avg ms, share of DB time)', '');
const countRows = [];
for (const s of STAGES) {
  for (const r of read(s, 'search-idle.json').results) {
    const c = r.server.dbCountMs?.avg; const p = r.server.dbPageMs?.avg;
    if (c === undefined) continue;
    countRows.push([s, r.scenario, c, p, `${Math.round((c / (c + p)) * 100)}%`]);
  }
}
table(['stage', 'scenario', 'COUNT avg', 'page avg', 'COUNT share'], countRows);

// ---------- OFFSET vs keyset ----------
out.push('### OFFSET vs keyset pagination', '');
const kRows = [];
for (const s of STAGES) {
  const r = byName(read(s, 'search-idle.json'));
  for (const [offsetName, keysetName, label] of [['unfiltered', 'keyset-first', 'first page'], ['deep-page', 'keyset-deep', 'depth of page 5000']]) {
    const o = r[offsetName]; const k = r[keysetName];
    if (!o || !k) continue;
    kRows.push([s, label, o.e2eMs?.avg, o.e2eMs?.p95, o.rps, Math.round(((o.server.dbCountMs?.avg ?? 0) + (o.server.dbPageMs?.avg ?? 0)) * 10) / 10,
                k.e2eMs?.avg, k.e2eMs?.p95, k.rps, k.server.dbPageMs?.avg,
                o.e2eMs?.p95 && k.e2eMs?.p95 ? `${Math.round(o.e2eMs.p95 / k.e2eMs.p95)}×` : '–']);
  }
}
table(['stage', 'position', 'OFFSET avg', 'OFFSET p95', 'OFFSET req/s', 'OFFSET DB ms', 'keyset avg', 'keyset p95', 'keyset req/s', 'keyset DB ms', 'p95 ratio'], kRows);

// ---------- concurrent inserts ----------
out.push('### Search while inserting vs idle baseline (same scenarios and load, run back to back)', '');
const cRows = [];
for (const s of STAGES) {
  if (!existsSync(join(R, s, 'concurrent-inserting.json'))) continue;
  const base = byName(read(s, 'concurrent-baseline.json'));
  const ins = byName(read(s, 'concurrent-inserting.json'));
  const rate = read(s, 'concurrent-inserts.json');
  for (const n of Object.keys(ins)) {
    const a = base[n]; const b = ins[n];
    cRows.push([s, n, `${a.e2eMs?.avg} → ${b.e2eMs?.avg}`, pctChange(a.e2eMs?.avg, b.e2eMs?.avg),
                `${a.e2eMs?.p95} → ${b.e2eMs?.p95}`, pctChange(a.e2eMs?.p95, b.e2eMs?.p95),
                `${a.rps} → ${b.rps}`, pctChange(a.rps, b.rps), b.errors + b.timeouts,
                `${rate.rowsInserted.toLocaleString('en')} rows, ${rate.rowsPerSecond} rows/s`]);
  }
}
table(['stage', 'scenario', 'avg ms', 'Δ', 'p95 ms', 'Δ', 'req/s', 'Δ', 'errors+timeouts', 'inserted meanwhile'], cRows);

console.log(out.join('\n'));
