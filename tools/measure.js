#!/usr/bin/env node
// Memory snapshot / sampler for Windows processes via typeperf (no PowerShell, no npm deps).
// Usage:
//   node measure.js the predecessor LangBlinkProto            one-shot table
//   node measure.js the predecessor LangBlinkProto --every 60 --for 3600 --csv out.csv
const { execFileSync } = require('child_process');
const fs = require('fs');

const MB = 1024 * 1024;
const SECURITY_DLL = 'security.dll';

function stripExe(n) { return n.replace(/\.exe$/i, ''); }

function parseCsvLine(line) {
  const out = [];
  const re = /"((?:[^"]|"")*)"/g;
  let m;
  while ((m = re.exec(line))) out.push(m[1].replace(/""/g, '"'));
  return out;
}

// One typeperf sample of both counters for all instances of the given name (name, name#1, ...).
function sampleProcess(name) {
  const base = stripExe(name);
  const counters = [`\\Process(${base}*)\\Working Set - Private`, `\\Process(${base}*)\\Private Bytes`];
  let text;
  try {
    text = execFileSync('typeperf', [...counters, '-sc', '1'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
  } catch (e) {
    text = e.stdout ? String(e.stdout) : '';
  }
  const lines = text.split(/\r?\n/).filter(l => l.startsWith('"'));
  if (lines.length < 2) return { name: base, count: 0, wsPrivate: null, commit: null };
  const head = parseCsvLine(lines[0]).slice(1);
  const vals = parseCsvLine(lines[1]).slice(1);
  let ws = 0, pb = 0, inst = new Set();
  head.forEach((h, i) => {
    const m = /\\Process\(([^)]*)\)\\(.*)$/.exec(h);
    if (!m) return;
    // The wildcard also matches other processes starting with the name; keep name and name#N only.
    if (!(m[1] === base || new RegExp('^' + base.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '#\\d+$', 'i').test(m[1]))) return;
    const v = parseFloat(vals[i]);
    if (isNaN(v)) return;
    inst.add(m[1]);
    if (m[2] === 'Working Set - Private') ws += v; else if (m[2] === 'Private Bytes') pb += v;
  });
  if (!inst.size) return { name: base, count: 0, wsPrivate: null, commit: null };
  return { name: base, count: inst.size, wsPrivate: ws, commit: pb };
}

// "yes", "no" or "k of n" for the instances that have the security product's DLL loaded, "not running" when none runs.
// tasklist /m prints the same "no tasks" line for a process without the DLL as for no process, so count both lists.
function hasSecurityDll(name) {
  const img = stripExe(name) + '.exe';
  const rows = extra => execFileSync('tasklist', [...extra, '/fi', `imagename eq ${img}`, '/fo', 'csv', '/nh'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] })
    .split(/\r?\n/).filter(l => l.toLowerCase().startsWith(`"${img.toLowerCase()}"`)).length;
  try {
    const running = rows([]);
    if (!running) return 'not running';
    const withDll = rows(['/m', SECURITY_DLL]);
    return withDll === 0 ? 'no' : withDll === running ? 'yes' : `${withDll} of ${running}`;
  } catch { return '?'; }
}

function snapshot(names) {
  return names.map(n => ({ ...sampleProcess(n), securityDll: hasSecurityDll(n) }));
}

const fmt = v => (v == null ? 'n/a' : (v / MB).toFixed(1));

function table(rows, label) {
  const lines = [];
  if (label) lines.push(label);
  lines.push(['process'.padEnd(18), 'inst', 'privWS MB'.padStart(10), 'commit MB'.padStart(10), 'security dll'].join('  '));
  for (const r of rows) {
    lines.push([r.name.padEnd(18), String(r.count).padStart(4), fmt(r.wsPrivate).padStart(10), fmt(r.commit).padStart(10), r.securityDll].join('  '));
  }
  return lines.join('\n');
}

module.exports = { snapshot, table, sampleProcess, hasSecurityDll, fmt, MB };

if (require.main === module) {
  const args = process.argv.slice(2);
  const names = [];
  const opt = { every: 0, for: 0, csv: null };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === '--every') opt.every = Number(args[++i]);
    else if (a === '--for') opt.for = Number(args[++i]);
    else if (a === '--csv') opt.csv = args[++i];
    else if (a === '-h' || a === '--help') { console.log('node measure.js <proc> [<proc>...] [--every S --for S [--csv file]]'); process.exit(0); }
    else names.push(a);
  }
  if (!names.length) { console.error('give at least one process name'); process.exit(2); }

  if (!opt.every) {
    console.log(table(snapshot(names)));
  } else {
    const csv = opt.csv || `measure-${Date.now()}.csv`;
    if (!fs.existsSync(csv)) fs.writeFileSync(csv, 'time,elapsed_s,process,instances,private_ws_mb,commit_mb,security_dll\n');
    const t0 = Date.now();
    const tick = () => {
      const rows = snapshot(names);
      const el = Math.round((Date.now() - t0) / 1000);
      const iso = new Date().toISOString();
      for (const r of rows) fs.appendFileSync(csv, [iso, el, r.name, r.count, fmt(r.wsPrivate), fmt(r.commit), r.securityDll].join(',') + '\n');
      console.log(table(rows, `t=${el}s`));
    };
    tick();
    const timer = setInterval(() => {
      tick();
      if ((Date.now() - t0) / 1000 + opt.every > opt.for) { clearInterval(timer); console.log('csv: ' + csv); }
    }, opt.every * 1000);
  }
}
