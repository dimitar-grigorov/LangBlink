#!/usr/bin/env node
// Memory snapshot / sampler for Windows processes via typeperf (no PowerShell, no npm deps).
// Usage:
//   node tools/scripts/measure.js LangBlink [<name>...]   one reading per process name
//   node tools/scripts/measure.js LangBlink --every 60 --for 3600 --csv out.csv
//   node tools/scripts/measure.js --pid 1234              that process only, when several share the name
//   --dll <name>                                          also says whether that DLL is loaded, such as one that
//                                                         security software injects
const { execFileSync } = require('child_process');
const fs = require('fs');
const path = require('path');

const MB = 1024 * 1024;

function stripExe(n) { return n.replace(/\.exe$/i, ''); }

function parseCsvLine(line) {
  const out = [];
  const re = /"((?:[^"]|"")*)"/g;
  let m;
  while ((m = re.exec(line))) out.push(m[1].replace(/""/g, '"'));
  return out;
}

// One typeperf sample of both counters for all instances of the given name (name, name#1, ...), or for the one
// with that process id.
function sampleProcess(name, pid) {
  const base = stripExe(name);
  const counters = ['Working Set - Private', 'Private Bytes', 'ID Process'].map(c => `\\Process(${base}*)\\${c}`);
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
  const inst = new Map();
  head.forEach((h, i) => {
    const m = /\\Process\(([^)]*)\)\\(.*)$/.exec(h);
    if (!m) return;
    // The wildcard also matches other processes starting with the name; keep name and name#N only.
    if (!(m[1] === base || new RegExp('^' + base.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '#\\d+$', 'i').test(m[1]))) return;
    const v = parseFloat(vals[i]);
    if (isNaN(v)) return;
    if (!inst.has(m[1])) inst.set(m[1], {});
    inst.get(m[1])[m[2]] = v;
  });
  let ws = 0, pb = 0, count = 0;
  for (const c of inst.values()) {
    if (pid != null && c['ID Process'] !== pid) continue;
    ws += c['Working Set - Private'] || 0;
    pb += c['Private Bytes'] || 0;
    count++;
  }
  if (!count) return { name: base, count: 0, wsPrivate: null, commit: null };
  return { name: base, count, wsPrivate: ws, commit: pb };
}

// "yes", "no" or "k of n" for the instances that have the DLL loaded, "not running" when none runs.
// tasklist /m prints the same "no tasks" line for a process without the DLL as for no process, so count both lists.
function hasDll(name, pid, dll) {
  const img = stripExe(name) + '.exe';
  const filter = pid != null ? `pid eq ${pid}` : `imagename eq ${img}`;
  const rows = extra => execFileSync('tasklist', [...extra, '/fi', filter, '/fo', 'csv', '/nh'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] })
    .split(/\r?\n/).filter(l => l.toLowerCase().startsWith(`"${img.toLowerCase()}"`)).length;
  try {
    const running = rows([]);
    if (!running) return 'not running';
    const withDll = rows(['/m', dll]);
    return withDll === 0 ? 'no' : withDll === running ? 'yes' : `${withDll} of ${running}`;
  } catch { return '?'; }
}

// dll: null for no DLL column.
function snapshot(names, pid, dll = null) {
  return names.map(n => ({ ...sampleProcess(n, pid), dll: dll ? hasDll(n, pid, dll) : null }));
}

// The image name of a process id, without .exe; null when no such process runs.
function processName(pid) {
  const line = execFileSync('tasklist', ['/fi', `pid eq ${pid}`, '/fo', 'csv', '/nh'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] })
    .split(/\r?\n/).find(l => l.startsWith('"'));
  return line ? stripExe(parseCsvLine(line)[0]) : null;
}

const fmt = v => (v == null ? 'n/a' : (v / MB).toFixed(1));

function table(rows, label) {
  const lines = [];
  if (label) lines.push(label);
  const dll = rows.some(r => r.dll != null);
  lines.push(['process'.padEnd(18), 'inst', 'privWS MB'.padStart(10), 'commit MB'.padStart(10), ...(dll ? ['dll'] : [])].join('  '));
  for (const r of rows) {
    lines.push([r.name.padEnd(18), String(r.count).padStart(4), fmt(r.wsPrivate).padStart(10), fmt(r.commit).padStart(10), ...(dll ? [r.dll] : [])].join('  '));
  }
  return lines.join('\n');
}

module.exports = { snapshot, table, sampleProcess, hasDll, processName, fmt, MB };

if (require.main === module) {
  const args = process.argv.slice(2);
  const names = [];
  const opt = { every: 0, for: 0, csv: null, pid: null, dll: null };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === '--every') opt.every = Number(args[++i]);
    else if (a === '--for') opt.for = Number(args[++i]);
    else if (a === '--csv') opt.csv = args[++i];
    else if (a === '--pid') opt.pid = Number(args[++i]);
    else if (a === '--dll') opt.dll = args[++i] || null;
    else if (a === '-h' || a === '--help') { console.log('node measure.js <proc> [<proc>...] | --pid <n>  [--dll <name>] [--every S --for S [--csv file]]'); process.exit(0); }
    else names.push(a);
  }
  if (opt.pid != null) {
    if (!Number.isInteger(opt.pid) || names.length) { console.error('--pid takes one process id and no names'); process.exit(2); }
    const name = processName(opt.pid);
    if (!name) { console.error(`no process with id ${opt.pid}`); process.exit(1); }
    names.push(name);
  }
  if (!names.length) { console.error('give at least one process name'); process.exit(2); }
  if (args.includes('--dll') && !opt.dll) { console.error('--dll takes a DLL name'); process.exit(2); }

  if (!opt.every) {
    console.log(table(snapshot(names, opt.pid, opt.dll)));
  } else {
    const csv = opt.csv || path.join(__dirname, '..', '..', 'bin', 'measure', `measure-${Date.now()}.csv`);
    fs.mkdirSync(path.dirname(csv), { recursive: true });
    if (!fs.existsSync(csv)) fs.writeFileSync(csv, 'time,elapsed_s,process,instances,private_ws_mb,commit_mb,dll\n');
    const t0 = Date.now();
    const tick = () => {
      const rows = snapshot(names, opt.pid, opt.dll);
      const el = Math.round((Date.now() - t0) / 1000);
      const iso = new Date().toISOString();
      for (const r of rows) fs.appendFileSync(csv, [iso, el, r.name, r.count, fmt(r.wsPrivate), fmt(r.commit), r.dll ?? ''].join(',') + '\n');
      console.log(table(rows, `t=${el}s`));
    };
    tick();
    const timer = setInterval(() => {
      tick();
      if ((Date.now() - t0) / 1000 + opt.every > opt.for) { clearInterval(timer); console.log('csv: ' + csv); }
    }, opt.every * 1000);
  }
}
