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

// ---------- last-login sort index: before/after (run-last-login-index.sh) ----------
function lastLoginIndex(dir, title) {
const L = join(R, dir);
const LSTAGES = ['100k', '1m', '10m'].filter((s) => existsSync(join(L, s, 'sort-with.json')));
if (LSTAGES.length > 0) {
  const one = (s, label) => read(dir, s, `${label}.json`).results[0];
  const r0 = one(LSTAGES[0], 'sort-with');
  out.push(`### ${title} — sortBy=lastLoginAt desc, without → with the index (same session; concurrency ${r0.concurrency}, ${r0.requests} measured requests, ${r0.warmupDiscarded} warm-up)`, '');
  table(['stage', 'avg ms', 'p95 ms', 'req/s', 'timeouts', 'DB page avg', 'DB COUNT avg', 'p95 speed-up', 'original Task 13 run: avg / p95 / req/s'],
    LSTAGES.map((s) => {
      const a = one(s, 'sort-without'); const b = one(s, 'sort-with');
      const orig = existsSync(join(R, s, 'search-idle.json')) ? byName(read(s, 'search-idle.json'))['sort-last-login'] : undefined;
      return [s, `${a.e2eMs?.avg} → **${b.e2eMs?.avg}**`, `${a.e2eMs?.p95} → **${b.e2eMs?.p95}**`, `${a.rps} → **${b.rps}**`,
              `${a.timeouts} → ${b.timeouts}`, `${a.server.dbPageMs?.avg} → **${b.server.dbPageMs?.avg}**`,
              `${a.server.dbCountMs?.avg} → ${b.server.dbCountMs?.avg}`,
              a.e2eMs?.p95 && b.e2eMs?.p95 ? `${Math.round((a.e2eMs.p95 / b.e2eMs.p95) * 10) / 10}×` : '–',
              orig ? `${orig.e2eMs?.avg} / ${orig.e2eMs?.p95} / ${orig.rps}` : '–'];
    }));

  out.push(`### ${title} — what it costs writes`, '');
  const steps = readFileSync(join(L, 'index-steps.csv'), 'utf8').trim().split('\n').slice(1).map((l) => l.split(','));
  const step = (s, name) => steps.find((c) => c[0] === s && c[1] === name);
  const loadLine = (s, re) => readFileSync(join(L, s, 'load.txt'), 'utf8').match(re)?.[1];
  table(['stage', 'in-DB insert rows/s, median of 3 (100k rows, rolled back)', 'Δ', 'rounds s (without / with)',
         'batched insert rows/s (50 × 1,000 via psql)', 'Δ', 'CREATE INDEX on the loaded table s', 'index size', 'its share of the deferred rebuild'],
    LSTAGES.map((s) => {
      const a = read(dir, s, 'insert-cost-without.json'); const b = read(dir, s, 'insert-cost-with.json');
      const bulk = existsSync(join(L, s, 'insert-cost-bulk.json')) ? read(dir, s, 'insert-cost-bulk.json') : undefined;
      const own = loadLine(s, /index ix_candidates_tenant_last_login_sort: ([\d.]+) s/);
      const total = loadLine(s, /indexes total: ([\d.]+) s/);
      return [s,
              bulk ? `${bulk.rowsPerSecondWithout.toLocaleString('en')} → **${bulk.rowsPerSecondWith.toLocaleString('en')}**` : '–',
              bulk ? pctChange(bulk.rowsPerSecondWithout, bulk.rowsPerSecondWith) : '–',
              bulk ? `${bulk.withoutSeconds.join(', ')} / ${bulk.withSeconds.join(', ')}` : '–',
              `${a.rowsPerSecond.toLocaleString('en')} → ${b.rowsPerSecond.toLocaleString('en')}`, pctChange(a.rowsPerSecond, b.rowsPerSecond),
              step(s, 'create_index')?.[2], step(s, 'create_index')?.[3], own && total ? `${own} s of ${total} s` : '–'];
    }));
}
}
lastLoginIndex('last-login-index', 'Last-login index');
lastLoginIndex('last-login-index-attempt1-with-id', 'Attempt 1 (index also keyed on id, replaced)');

console.log(out.join('\n'));
