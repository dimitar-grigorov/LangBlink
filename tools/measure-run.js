#!/usr/bin/env node
// Full comparison run: copy both exes to one folder, start, snapshot, trigger 10 bubbles, snapshot, optional hour of sampling.
// Usage: node measure-run.js --predecessor <predecessor.exe> --proto <LangBlinkProto.exe> [--count 10] [--hour] [--min-idle 60]
const { spawn, spawnSync, execFileSync } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { snapshot, table, fmt } = require('./measure.js');

const args = process.argv.slice(2);
const opt = { count: 10, hour: false, minIdle: 60, predecessor: null, proto: null };
for (let i = 0; i < args.length; i++) {
  const a = args[i];
  if (a === '--predecessor') opt.predecessor = args[++i];
  else if (a === '--proto') opt.proto = args[++i];
  else if (a === '--count') opt.count = Number(args[++i]);
  else if (a === '--min-idle') opt.minIdle = Number(args[++i]);
  else if (a === '--hour') opt.hour = true;
}
if (!opt.predecessor || !opt.proto) { console.error('need --predecessor <exe> and --proto <exe>'); process.exit(2); }

const sleep = ms => new Promise(r => setTimeout(r, ms));
const dir = path.join(process.env.TEMP || os.tmpdir(), 'langblink-measure');
const lcExe = path.join(dir, path.basename(opt.predecessor));
const pExe = path.join(dir, path.basename(opt.proto));
const lcName = path.basename(lcExe, '.exe');
const pName = path.basename(pExe, '.exe');

function running(img) {
  const out = execFileSync('tasklist', ['/fi', `imagename eq ${img}`, '/nh'], { encoding: 'utf8' });
  return out.toLowerCase().includes(img.toLowerCase());
}

const stages = [];
function record(label) {
  const rows = snapshot([lcName, pName]);
  stages.push({ label, rows });
  console.log(table(rows, `== ${label}`));
}

function stopApps(pProc) {
  spawnSync(lcExe, ['--exit'], { cwd: dir });
  if (pProc && pProc.pid) spawnSync('taskkill', ['/PID', String(pProc.pid), '/T', '/F'], { stdio: 'ignore' });
}

(async () => {
  if (running(path.basename(lcExe))) { console.error(`${path.basename(lcExe)} is already running (single-instance); stop it first.`); process.exit(1); }
  if (running(path.basename(pExe))) { console.error(`${path.basename(pExe)} is already running; stop it first.`); process.exit(1); }

  fs.mkdirSync(dir, { recursive: true });
  fs.copyFileSync(opt.predecessor, lcExe);
  fs.copyFileSync(opt.proto, pExe);

  const lc = spawn(lcExe, ['--log'], { cwd: dir, detached: true, stdio: 'ignore' });
  const pr = spawn(pExe, ['--log'], { cwd: dir, detached: true, stdio: 'ignore' });
  lc.unref(); pr.unref();
  let failed = false;
  try {
    console.log('Started, waiting 10 s.');
    await sleep(10000);
    record('start (+10 s)');

    const trig = spawnSync('dotnet', ['run', '-c', 'Release', '--project', path.join(__dirname, 'layout-trigger'), '--', '--count', String(opt.count), '--min-idle', String(opt.minIdle), '--wait-idle-min', '30'], { stdio: 'inherit' });
    if (trig.status !== 0) { console.error(`trigger exited with ${trig.status}; no bubbles measured.`); failed = true; }
    else {
      await sleep(5000);
      record(`after ${opt.count} bubbles (+5 s)`);
    }

    if (opt.hour && !failed) {
      const csv = path.join(dir, `idle-${Date.now()}.csv`);
      fs.writeFileSync(csv, 'elapsed_s,process,instances,private_ws_mb,commit_mb,security_dll\n');
      const t0 = Date.now();
      for (let t = 60; t <= 3600; t += 60) {
        await sleep(Math.max(0, t0 + t * 1000 - Date.now()));
        const rows = snapshot([lcName, pName]);
        for (const r of rows) fs.appendFileSync(csv, [t, r.name, r.count, fmt(r.wsPrivate), fmt(r.commit), r.securityDll].join(',') + '\n');
        if (t % 600 === 0) console.log(`t=${t}s sampled`);
        if (t === 3600) stages.push({ label: 'after 1 h idle', rows });
      }
      console.log('csv: ' + csv);
    }
  } finally {
    stopApps(pr);
  }

  console.log('\nComparison (private WS MB / commit MB)');
  console.log('stage'.padEnd(26) + [lcName, pName].map(n => n.padEnd(24)).join(''));
  for (const s of stages) {
    console.log(s.label.padEnd(26) + s.rows.map(r => `${fmt(r.wsPrivate)} / ${fmt(r.commit)} (DLL ${r.securityDll})`.padEnd(24)).join(''));
  }
  process.exit(failed ? 1 : 0);
})();
