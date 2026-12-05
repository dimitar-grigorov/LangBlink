// Runs a live check of bin\LangBlink.exe under a test profile: a copy in a scratch folder, one instance driven by
// WinTest and read by measure.js, always closed and its settings key deleted at the end, also after a failure.
//   node tools/live.js --profile <name> [--series] <check>...
// The checks run in the given order on the one instance:
//   start       a reading after the start
//   settings    opens the settings window: a reading, both tabs' screenshots, Opacity and Content changed, Reset,
//               a reading, close, a reading
//   cycle [n]   opens and closes the settings window n times (10), a reading after each close
//   bubbles     on its own: three simulated layout changes from the start, a reading after them
// --series reads at several times after each state instead of once, to see when the numbers settle.
// Needs bin\LangBlink.exe ("build") and WinTest ("dotnet build tools/WinTest").
const fs = require("fs"), os = require("os"), path = require("path"), { execFileSync, spawn } = require("child_process");
const { sampleProcess, hasSentinel, MB } = require("./measure.js");

const root = path.join(__dirname, "..");
const winTestExe = path.join(__dirname, "WinTest", "bin", "Debug", "net11.0-windows", "WinTest.exe");
const Settings = "LangBlink.Settings";
// Seconds after a state is reached: flat from 1 s on; idle threads that end 10 to 60 s later take off up to 0.06 MB.
const SETTLE = { start: 3, open: 3, closed: 3 };
const SERIES = { start: [1, 3, 5, 10, 30, 60], open: [1, 3, 10, 30], closed: [3, 10, 20, 30, 45, 60] };
// typeperf takes its sample about 1.2 s after it starts, so a reading starts that much early.
const SAMPLE_MS = 1200;

const sleep = ms => new Promise(r => setTimeout(r, Math.max(0, ms)));
const secs = ms => (ms / 1000).toFixed(1);

function parseArgs(args) {
  const o = { profile: null, series: false, checks: [] };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === "--profile") o.profile = args[++i];
    else if (a === "--series") o.series = true;
    else if (a === "cycle" && /^\d+$/.test(args[i + 1] || "")) o.checks.push({ name: a, count: Number(args[++i]) });
    else if (["start", "settings", "cycle", "bubbles"].includes(a)) o.checks.push({ name: a, count: 10 });
    else throw new Error(`unknown argument "${a}"`);
  }
  // the owner's own settings and instance have no profile
  if (!/^[A-Za-z0-9_-]{1,32}$/.test(o.profile || "")) throw new Error("--profile <name> is required: letters, digits, - and _");
  if (!o.checks.length) throw new Error("name at least one check: start, settings, cycle [n], bubbles");
  if (o.checks.some(c => c.name === "bubbles") && o.checks.length > 1) throw new Error("bubbles runs on its own: the simulation starts with the app");
  return o;
}

async function main() {
  const o = parseArgs(process.argv.slice(2));
  const exe = path.join(root, "bin", "LangBlink.exe");
  if (!fs.existsSync(exe)) throw new Error("no bin\\LangBlink.exe: run build first");
  if (!fs.existsSync(winTestExe)) throw new Error("no WinTest.exe: run dotnet build tools/WinTest first");

  // The security product injects its DLLs into processes started from D: or %TEMP%\langblink-measure, not from here.
  const dir = path.join(fs.realpathSync.native(os.tmpdir()), "claude", "langblink-live", o.profile);
  fs.mkdirSync(dir, { recursive: true });
  const copy = path.join(dir, "LangBlink.exe"), log = path.join(dir, "app.log");
  const key = `HKCU\\Software\\LangBlink.${o.profile}`;
  const app = (...args) => run(copy, ["--profile", o.profile, ...args]);
  const winTest = (...args) => run(winTestExe, ["--profile", o.profile, ...args]);
  const read = label => {
    const r = sampleProcess("LangBlink", pid);
    if (!r.count) throw new Error(`${label}: process ${pid} is gone`);
    console.log(`${label.padEnd(24)} ${secs(Date.now() - since).padStart(5)} s  ws ${(r.wsPrivate / MB).toFixed(2)} MB  commit ${(r.commit / MB).toFixed(2)} MB`);
  };
  // the readings of one state, from the moment it was reached
  const readings = async (label, state, from = Date.now()) => {
    since = from;
    for (const s of o.series ? SERIES[state] : [SETTLE[state]]) {
      await sleep(since + s * 1000 - SAMPLE_MS - Date.now());
      read(label);
    }
  };
  // a window takes the foreground, so it opens only after 10 s without input
  const open = () => {
    winTest("idle", "10");
    app("--settings");
    winTest("wait", Settings, "5");
  };

  let pid = 0, since = 0, cleaned = false;
  const cleanup = () => {
    if (cleaned) return;
    cleaned = true;
    if (pid && alive(pid, 0)) {
      try { app("--exit"); } catch (e) { console.log(`--exit failed: ${e.message}`); }
      if (alive(pid, 5000)) { run("taskkill", ["/pid", String(pid), "/f"]); console.log(`process ${pid} did not exit: killed`); }
    }
    try { run("reg", ["delete", key, "/f"]); } catch { }
    const left = (() => { try { app("--exit"); return true; } catch { return false; } })();
    console.log(left ? `FAILED: an instance of profile ${o.profile} was still running` : `clean: no instance of profile ${o.profile}, ${key} deleted`);
    if (left) process.exitCode = 1;
  };
  process.on("SIGINT", () => { cleanup(); process.exit(130); });

  const t0 = Date.now();
  fs.copyFileSync(exe, copy);
  try {
    try { app("--exit"); console.log(`closed an instance of profile ${o.profile} left from before`); } catch { }
    fs.rmSync(log, { force: true });
    const bubbles = o.checks[0].name === "bubbles" && bubblesCanShow();
    const extra = bubbles ? ["--simulate", "bg-BG,en-US", "--count", "3"] : [];
    const child = spawn(copy, ["--profile", o.profile, "--log", log, ...extra], { detached: true, stdio: "ignore" });
    child.unref();
    pid = child.pid;
    const started = Date.now();
    console.log(`process ${pid} from ${dir}`);

    for (const c of o.checks) {
      if (c.name === "start") {
        await readings("start", "start", started);
      } else if (c.name === "settings") {
        open();
        await readings("settings open", "open");
        // PrintWindow draws the window also while the session is locked and the display off (2026-12-05)
        winTest("shot", Settings, path.join(dir, "settings-basic.png"));
        winTest("set", Settings, "100", "1");
        winTest("shot", Settings, path.join(dir, "settings-advanced.png"));
        winTest("set", Settings, "100", "0");
        console.log(`screenshots in ${dir}`);
        winTest("set", Settings, "205", "25");
        winTest("set", Settings, "201", "Code only");
        winTest("click", Settings, "101");
        await readings("settings changed, reset", "open");
        winTest("close", Settings, "5");
        await readings("settings closed", "closed");
        for (const line of fs.readFileSync(log, "utf8").split(/\r?\n/).filter(l => l.includes("settings changed")))
          console.log(`log: ${line}`);
      } else if (c.name === "cycle") {
        for (let i = 1; i <= c.count; i++) {
          open();
          winTest("close", Settings, "5");
          await readings(`closed ${i} of ${c.count}`, "closed");
        }
      } else if (c.name === "bubbles") {
        if (!bubbles) { console.log("bubbles skipped: the session is locked or the display off"); continue; }
        await waitFor(() => (fs.readFileSync(log, "utf8").match(/ change /g) || []).length >= 3, 15000, "three changes in the log");
        await readings("after 3 bubbles", "closed");
        const lines = fs.readFileSync(log, "utf8").split(/\r?\n/);
        console.log(`log: ${lines.filter(l => l.includes(" change ")).length} changes, ${lines.filter(l => l.includes("no bubble")).length} without a bubble`);
      }
    }
    console.log(`security DLL loaded: ${hasSentinel("LangBlink", pid)}`);
  } finally {
    cleanup();
    console.log(`${secs(Date.now() - t0)} s in all; log ${log}`);
  }
}

// Runs a program to its end; its output on success, an error with its message otherwise.
function run(file, args) {
  try {
    return execFileSync(file, args, { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] });
  } catch (e) {
    const why = `${e.stderr || ""}${e.stdout || ""}`.trim() || e.message;
    throw new Error(`${path.basename(file)} ${args.join(" ")}: ${why}`);
  }
}

// WinTest state: true when unlocked with the display on.
function bubblesCanShow() {
  try { run(winTestExe, ["state"]); return true; } catch { return false; }
}

// Whether the process is still there after waiting up to ms for it to end; synchronous for the Ctrl+C handler.
function alive(pid, ms) {
  for (const end = Date.now() + ms; ;) {
    try { process.kill(pid, 0); } catch { return false; }
    if (Date.now() >= end) return true;
    Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 100);
  }
}

async function waitFor(test, ms, what) {
  for (const end = Date.now() + ms; !test();) {
    if (Date.now() > end) throw new Error(`no ${what} after ${ms / 1000} s`);
    await sleep(200);
  }
}

main().catch(e => { console.error(e.message); process.exitCode = 1; });
