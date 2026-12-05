// Runs a live check of bin\LangBlink.exe under a test profile: a copy in a scratch folder, one instance driven by
// WinTest and read by measure.js, always closed and its settings key deleted at the end, also after a failure.
//   node tools/live.js --profile <name> [--series] <check>...
// The checks run in the given order on the one instance, started with --autostart as at sign-in on a fresh profile:
//   start       a reading after the start
//   settings    opens the settings window: a reading, the three tabs' screenshots into bin\, Opacity typed (applied
//               only after the pause), "Keep the preview shown" on with Content changed and off, Reset with its
//               question answered, a reading; Opacity changed and Cancel, a reading; open and close, a reading
//   cycle [n]   opens and closes the settings window n times (10), a reading after each close
//   bubbles     on its own: three simulated layout changes from the start, a reading after them
//   welcome     on its own: a start without --autostart opens the settings window with the welcome (a reading, a
//               screenshot into bin\, Got it, close); a second start shows nothing; a start with --autostart on a
//               fresh profile shows nothing (a reading)
//   update <mode>   on its own, against the fake update server (started here, stopped at the end) in that mode: "Check
//               now" by message, the dialog's screenshot, then by mode: good, long and trickle press "Update and
//               restart" and wait for the restarted 99.0.0 and no .old; badhash, stall, resetfile and short press it
//               and expect the error (its screenshot), slow presses it and Cancel, the exe unchanged; others close the
//               answer. twice: a second "Check now" and --settings while the dialog
//               shows, which open no second window. owner: the
//               dialog over the settings window, then --exit. repeat: three checks against mode same (with --tls the
//               refused https port), a reading after each answer closed; offline the same with no server and no
//               --update-url, where each check is refused without a request.
//   auto <mode> on its own: an automatic check (the last one stamped long ago), a reading before and 3 s after it,
//               and no dialog of its own; --silent turns on "Install updates without asking" and waits for the
//               restart; --notray hides the tray icon, then after 10 s without input waits for the question that opens
//               unasked, its screenshot, and "Not now".
// --show-on <0-3> starts with that "Show on" choice (ShowOn: active window, pointer, primary, all monitors).
// --series reads at several times after each state instead of once, to see when the numbers settle. --times <n> is
// the number of checks of repeat and offline (3).
// --newer <exe> is the version the fake server offers (bin\99.0.0\LangBlink.exe, "build --version 99.0.0"), --port
// its port (8765); --tls asks the server's TLS port, the next one, whose certificate the app refuses.
// Needs bin\LangBlink.exe ("build") and WinTest ("dotnet build tools/WinTest").
const fs = require("fs"), os = require("os"), path = require("path"), { execFileSync, spawn } = require("child_process");
const { sampleProcess, hasSecurityDll, MB } = require("./measure.js");

const root = path.join(__dirname, "..");
const winTestExe = path.join(__dirname, "WinTest", "bin", "Debug", "net11.0-windows", "WinTest.exe");
const Settings = "LangBlink.Settings";
// WelcomeBar.IdOk in the exe, "Got it"
const WELCOME_OK = "103";
// SettingsWindow's tabs, Reset and Cancel; SettingsForm's ids: 200 plus a row's place in Schema.Rows, 400 the kept preview.
const TABS = "100", RESET = "101", CANCEL = "104", CONTENT = "201", OPACITY = "210", KEEP_PREVIEW = "400";
// The modes whose download succeeds, and those whose download fails after the question.
const installs = ["good", "long", "trickle"], failsDownload = ["badhash", "stall", "resetfile", "short"];
// A task dialog's class, its TDM_CLICK_BUTTON, UpdateDialog's button ids and InstanceCommand.CheckForUpdates.
const Dialog = "#32770", TDM_CLICK_BUTTON = "0x466", ID_CANCEL = "2", ID_UPDATE = "100", ID_NOT_NOW = "101", CHECK_NOW = "3";
// Seconds after a state is reached: flat from 1 s on; idle threads that end 10 to 60 s later take off up to 0.06 MB.
const SETTLE = { start: 3, open: 3, closed: 3 };
const SERIES = { start: [1, 3, 5, 10, 30, 60], open: [1, 3, 10, 30], closed: [3, 10, 20, 30, 45, 60] };
// typeperf takes its sample about 1.2 s after it starts, so a reading starts that much early.
const SAMPLE_MS = 1200;

const sleep = ms => new Promise(r => setTimeout(r, Math.max(0, ms)));
const secs = ms => (ms / 1000).toFixed(1);

function parseArgs(args) {
  const o = { profile: null, series: false, checks: [], newer: path.join(root, "bin", "99.0.0", "LangBlink.exe"), port: 8765, times: 3, tls: false, silent: false, notray: false };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === "--profile") o.profile = args[++i];
    else if (a === "--series") o.series = true;
    else if (a === "--newer") o.newer = path.resolve(args[++i] || "");
    else if (a === "--port" && /^\d+$/.test(args[i + 1] || "")) o.port = Number(args[++i]);
    else if (a === "--tls") o.tls = true;
    else if (a === "--silent") o.silent = true;
    else if (a === "--notray") o.notray = true;
    else if (a === "--times" && /^\d+$/.test(args[i + 1] || "")) o.times = Number(args[++i]);
    else if (a === "--show-on" && /^[0-3]$/.test(args[i + 1] || "")) o.showOn = args[++i];
    else if (a === "cycle" && /^\d+$/.test(args[i + 1] || "")) o.checks.push({ name: a, count: Number(args[++i]) });
    else if ((a === "update" || a === "auto") && /^[a-z0-9]+$/.test(args[i + 1] || "")) o.checks.push({ name: a, mode: args[++i] });
    else if (["start", "settings", "cycle", "bubbles", "welcome"].includes(a)) o.checks.push({ name: a, count: 10 });
    else throw new Error(`unknown argument "${a}"`);
  }
  // the user's own settings and instance have no profile
  if (!/^[A-Za-z0-9_-]{1,32}$/.test(o.profile || "")) throw new Error("--profile <name> is required: letters, digits, - and _");
  if (!o.checks.length) throw new Error("name at least one check: start, settings, cycle [n], bubbles, welcome, update <mode>, auto <mode>");
  for (const alone of ["bubbles", "welcome", "update", "auto"])
    if (o.checks.some(c => c.name === alone) && o.checks.length > 1) throw new Error(`${alone} runs on its own: it starts the app itself`);
  return o;
}

async function main() {
  const o = parseArgs(process.argv.slice(2));
  const exe = path.join(root, "bin", "LangBlink.exe");
  if (!fs.existsSync(exe)) throw new Error("no bin\\LangBlink.exe: run build first");
  if (!fs.existsSync(winTestExe)) throw new Error("no WinTest.exe: run dotnet build tools/WinTest first");

  // Security software may inject DLLs into processes started from some folders; compare only runs from one folder.
  const dir = path.join(fs.realpathSync.native(os.tmpdir()), "langblink-live", o.profile);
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

  let pid = 0, since = 0, cleaned = false, server = null;
  const cleanup = () => {
    if (cleaned) return;
    cleaned = true;
    // dotnet run starts the server as a child of its own
    if (server) { try { run("taskkill", ["/pid", String(server.pid), "/t", "/f"]); console.log("fake update server stopped"); } catch (e) { console.log(`fake update server: ${e.message}`); } }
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

  // without --autostart the first start of a profile opens the settings window with the welcome
  const launch = (...args) => {
    const child = spawn(copy, ["--profile", o.profile, "--log", log, ...args], { detached: true, stdio: "ignore" });
    child.unref();
    pid = child.pid;
    console.log(`process ${pid} from ${dir}${args.length ? " with " + args.join(" ") : ""}`);
    return Date.now();
  };
  const stop = () => {
    app("--exit");
    if (alive(pid, 5000)) throw new Error(`process ${pid} did not exit`);
  };
  const windowShown = () => { try { winTest("wait", Settings, "0.5"); return true; } catch { return false; } };
  const dialogShown = () => { try { winTest("wait", Dialog, "0"); return true; } catch { return false; } };
  const welcomeShown = () => { try { return /WelcomeShown\s+REG_DWORD\s+0x1/.test(run("reg", ["query", `${key}\\State`, "/v", "WelcomeShown"])); } catch { return false; } };

  const logText = () => { try { return fs.readFileSync(log, "utf8"); } catch { return ""; } };
  const updateLines = () => logText().split(/\r?\n/).filter(l => /update|restart| start |notice/.test(l)).forEach(l => console.log(`log: ${l}`));
  // the restarted process's start line names its process id
  const restarted = () => { const m = /start version=99\.0\.0 .*pid=(\d+) restarted/.exec(logText()); return m ? Number(m[1]) : 0; };

  const t0 = Date.now();
  for (const left of [".old", ".new"]) fs.rmSync(copy + left, { force: true });
  fs.copyFileSync(exe, copy);
  try {
    try { app("--exit"); console.log(`closed an instance of profile ${o.profile} left from before`); } catch { }
    try { run("reg", ["delete", key, "/f"]); } catch { }
    fs.rmSync(log, { force: true });
    const bubbles = o.checks[0].name === "bubbles" && bubblesCanShow();
    const extra = bubbles ? ["--simulate", "bg-BG,en-US", "--count", "3"] : [];
    // twice and owner are checks of the app, against the server's good mode; repeat against same
    // offline: no server and no --update-url, so every check is refused without a request
    const served = { twice: "good", owner: "good", repeat: "same", offline: null };
    const mode = o.checks[0].mode in served ? served[o.checks[0].mode] : o.checks[0].mode;
    if (mode) {
      if (!fs.existsSync(o.newer)) throw new Error(`no ${o.newer}: run build --version 99.0.0 first`);
      server = await startServer(o.newer, o.port);
      const url = o.tls ? `https://127.0.0.1:${o.port + 1}/update.json?mode=${mode}` : `http://127.0.0.1:${o.port}/update.json?mode=${mode}`;
      extra.push("--update-url", url);
      if (o.checks[0].name === "auto") {
        // stamped long ago, so the first look 1 to 5 minutes after the start checks
        run("reg", ["add", `${key}\\State`, "/v", "LastUpdateCheck", "/t", "REG_QWORD", "/d", "0", "/f"]);
        if (o.silent) run("reg", ["add", key, "/v", "UpdateAutomatically", "/t", "REG_DWORD", "/d", "1", "/f"]);
        // TrayChoice.Hidden
        if (o.notray) run("reg", ["add", key, "/v", "TrayStyle", "/t", "REG_DWORD", "/d", "3", "/f"]);
      }
    }
    if (o.showOn) run("reg", ["add", key, "/v", "ShowOn", "/t", "REG_DWORD", "/d", o.showOn, "/f"]);
    const started = o.checks[0].name === "welcome" ? 0 : launch("--autostart", ...extra);

    for (const c of o.checks) {
      if (c.name === "start") {
        await readings("start", "start", started);
      } else if (c.name === "settings") {
        open();
        await readings("settings open", "open");
        // PrintWindow draws the window also while the session is locked and the display off (2026-12-05)
        ["indicator", "appearance", "general"].forEach((tab, i) => {
          winTest("set", Settings, TABS, String(i));
          winTest("shot", Settings, path.join(root, "bin", `settings-${tab}.png`));
        });
        winTest("set", Settings, TABS, "0");
        console.log(`screenshots settings-indicator.png, settings-appearance.png, settings-general.png in ${path.join(root, "bin")}`);
        // a typed number applies after the pause, not at once
        const changes = () => (logText().match(/settings changed: Opacity/g) || []).length;
        winTest("set", Settings, OPACITY, "25");
        const early = changes();
        await sleep(1000);
        console.log(`Opacity typed: ${early} changes at once, ${changes()} after 1 s`);
        if (early !== 0 || changes() !== 1) throw new Error("the typed number did not wait for the pause");
        // the kept preview stays beside the window until it is turned off
        winTest("set", Settings, KEEP_PREVIEW, "1");
        winTest("set", Settings, CONTENT, "Code only");
        await sleep(300);
        winTest("set", Settings, KEEP_PREVIEW, "0");
        // Reset asks first; the message box's OK is IDOK
        winTest("send", Settings, "0x0111", RESET);
        winTest("wait", Dialog, "5");
        winTest("shot", Dialog, path.join(dir, "settings-reset-question.png"));
        winTest("click", Dialog, "1");
        await readings("settings changed, reset", "open");
        // Cancel puts back what was there when the window opened: here the defaults again after a change
        winTest("set", Settings, OPACITY, "40");
        await sleep(800);
        winTest("click", Settings, CANCEL);
        if (windowShown()) throw new Error("Cancel did not close the window");
        await readings("settings cancelled", "closed");
        open();
        winTest("close", Settings, "5");
        await readings("settings closed", "closed");
        for (const line of logText().split(/\r?\n/).filter(l => /settings changed|settings window: (Cancel|OK|keep|reset)|kept beside|bubble hidden/.test(l)))
          console.log(`log: ${line}`);
      } else if (c.name === "cycle") {
        for (let i = 1; i <= c.count; i++) {
          open();
          winTest("close", Settings, "5");
          await readings(`closed ${i} of ${c.count}`, "closed");
        }
      } else if (c.name === "bubbles") {
        if (!bubbles) { console.log("bubbles skipped: the session is locked or the display off"); continue; }
        // the log appears only once the app has started
        await waitFor(() => (logText().match(/ change /g) || []).length >= 3, 15000, "three changes in the log");
        await readings("after 3 bubbles", "closed");
        const lines = fs.readFileSync(log, "utf8").split(/\r?\n/);
        console.log(`log: ${lines.filter(l => l.includes(" change ")).length} changes, ${lines.filter(l => l.includes("no bubble")).length} without a bubble`);
        for (const line of lines.filter(l => /settings in |bubble \S+ at /.test(l))) console.log(`log: ${line}`);
      } else if (c.name === "welcome") {
        // the window opens with the start, so the wait for no input comes before it
        console.log(`bubbles can show: ${bubblesCanShow()}`);
        winTest("idle", "10");
        let at = launch();
        winTest("wait", Settings, "5");
        await readings("welcome open", "open", at);
        winTest("shot", Settings, path.join(root, "bin", "settings-welcome.png"));
        console.log(`screenshot ${path.join(root, "bin", "settings-welcome.png")}; WelcomeShown recorded: ${welcomeShown()}`);
        winTest("click", Settings, WELCOME_OK);
        if (!new RegExp(`^\\s*${WELCOME_OK} .* hidden\\r?$`, "m").test(winTest("list", Settings))) throw new Error("Got it did not hide the welcome");
        winTest("shot", Settings, path.join(dir, "settings-welcome-ok.png"));
        winTest("close", Settings, "5");
        stop();
        winTest("idle", "10");
        at = launch();
        await readings("second start", "start", at);
        if (windowShown()) throw new Error("the second start opened the settings window");
        stop();
        run("reg", ["delete", key, "/f"]);
        at = launch("--autostart");
        await readings("start with --autostart", "start", at);
        if (windowShown()) throw new Error("the start with --autostart opened the settings window");
        if (welcomeShown()) throw new Error("the start with --autostart recorded the welcome");
        for (const line of fs.readFileSync(log, "utf8").split(/\r?\n/).filter(l => /welcome|settings window opened|requested|preview| start /.test(l)))
          console.log(`log: ${line}`);
      } else if (c.name === "update") {
        await readings("before the check", "start", started);
        if (c.mode === "owner") open();
        // the dialog takes the foreground
        winTest("idle", "10");
        winTest("command", CHECK_NOW);
        let at = Date.now();
        // noanswer runs into the check's 30 s deadline, which WinHTTP notices up to a few seconds late
        winTest("wait", Dialog, "45");
        await readings("dialog open", "open", at);
        const shot = c.mode === "good" ? path.join(root, "bin", "update-ask.png") : path.join(dir, `update-${c.mode}.png`);
        winTest("shot", Dialog, shot);
        console.log(`screenshot ${shot}`);
        const size = fs.statSync(copy).size;
        if (c.mode === "repeat" || c.mode === "offline") {
          // three checks in one process, each answer closed, a reading after each: growth with each one is a leak
          for (let i = 1; i <= o.times; i++) {
            if (i > 1) {
              winTest("command", CHECK_NOW);
              winTest("wait", Dialog, "35");
            }
            winTest("send", Dialog, TDM_CLICK_BUTTON, ID_CANCEL);
            await waitFor(() => { try { winTest("wait", Dialog, "0"); return false; } catch { return true; } }, 5000, "the dialog closed");
            await readings(`check ${i} of ${o.times}, closed`, "closed");
          }
        } else if (c.mode === "owner") {
          console.log(winTest("wait", Settings, "1").trim());
          console.log(winTest("wait", Dialog, "1").trim());
          // --exit while the dialog's own loop runs
          app("--exit");
          if (alive(pid, 5000)) throw new Error(`process ${pid} did not exit while the dialog showed`);
          console.log("--exit ended the process while the dialog showed");
          pid = 0;
        } else if (c.mode === "twice") {
          winTest("command", CHECK_NOW);
          await sleep(1000);
          const shown = winTest("wait", Dialog, "1");
          console.log(shown.trim());
          if (!/^#32770: 1 window/.test(shown)) throw new Error("a second dialog opened");
          // one modal window at a time: the settings request brings the dialog to the front instead
          app("--settings");
          await sleep(1000);
          if (windowShown()) throw new Error("the settings window opened while the update dialog showed");
          console.log("no settings window while the dialog showed");
          winTest("send", Dialog, TDM_CLICK_BUTTON, ID_NOT_NOW);
        } else if (installs.includes(c.mode)) {
          winTest("send", Dialog, TDM_CLICK_BUTTON, ID_UPDATE);
          at = Date.now();
          await waitFor(() => restarted() && !fs.existsSync(copy + ".old"), 30000, "restarted 99.0.0 without .old");
          pid = restarted();
          console.log(`restarted as process ${pid} after ${secs(Date.now() - at)} s, ${copy}.old gone`);
          await readings("after the restart", "start", at);
        } else if (c.mode === "slow" || failsDownload.includes(c.mode)) {
          winTest("send", Dialog, TDM_CLICK_BUTTON, ID_UPDATE);
          if (c.mode === "slow") {
            await sleep(1500);
            winTest("shot", Dialog, path.join(dir, "update-progress.png"));
            winTest("send", Dialog, TDM_CLICK_BUTTON, ID_CANCEL);
          }
          // stall ends at a step's 30 s timeout
          await waitFor(() => /download (failed|stopped)/.test(logText()), 60000, "the failed download in the log");
          if (c.mode !== "slow") {
            await sleep(500);
            const error = path.join(dir, `update-${c.mode}-error.png`);
            winTest("shot", Dialog, error);
            console.log(`screenshot ${error}`);
            winTest("send", Dialog, TDM_CLICK_BUTTON, ID_CANCEL);
          }
          if (fs.statSync(copy).size !== size || fs.existsSync(copy + ".new") || fs.existsSync(copy + ".old"))
            throw new Error("the exe changed, or .new or .old is left");
          console.log("the exe is unchanged, no .new and no .old");
        } else {
          // the question offering the page has "Not now"; an answer has Close
          winTest("send", Dialog, TDM_CLICK_BUTTON, /noasset|protocol2/.test(c.mode) ? ID_NOT_NOW : ID_CANCEL);
          if (/download started/.test(logText())) throw new Error("a download started");
        }
        if (![...installs, "owner", "repeat", "offline"].includes(c.mode)) {
          await waitFor(() => { try { winTest("wait", Dialog, "0"); return false; } catch { return true; } }, 5000, "the dialog closed");
          await readings("dialog closed", "closed");
        }
        updateLines();
      } else if (c.name === "auto") {
        await readings("before the check", "start", started);
        console.log("waiting for the automatic check, 1 to 5 minutes after the start");
        await waitFor(() => /update check( failed|:)/.test(logText()), 330000, "an automatic check");
        // while the user is away the silent install restarts the process at once, so no reading after the check
        if (!o.silent) {
          await readings("after the check", "closed");
          if (!o.notray) {
            // nobody asked: a notification and the menu's line, never a window that could take keys
            if (dialogShown()) throw new Error("the automatic check opened a dialog");
            console.log("no dialog after the automatic check");
          } else {
            // the app itself waits for 10 s without input, then looks at its next tick, once a minute
            console.log("waiting for the question to open unasked");
            winTest("wait", Dialog, "185");
            if (!/opened unasked/.test(logText()) || !/default button "Not now"/.test(logText()))
              throw new Error("the question did not open unasked with \"Not now\" as its default");
            const shot = path.join(dir, "update-unprompted.png");
            winTest("shot", Dialog, shot);
            console.log(`screenshot ${shot}`);
            winTest("send", Dialog, TDM_CLICK_BUTTON, ID_NOT_NOW);
            await waitFor(() => !dialogShown(), 5000, "the dialog closed");
          }
        } else {
          console.log("waiting for the restart: the user must be away (idle 60 s, locked or the display off)");
          await waitFor(() => restarted(), 600000, "the restart into 99.0.0");
          pid = restarted();
          await waitFor(() => !fs.existsSync(copy + ".old"), 15000, "no .old");
          await readings("after the restart", "start");
        }
        updateLines();
      }
    }
    console.log(`security DLL loaded: ${hasSecurityDll("LangBlink", pid)}`);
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

// The fake update server with its TLS port, once it serves.
function startServer(newer, port) {
  const child = spawn("dotnet", ["run", "--project", path.join(__dirname, "FakeUpdateServer"), "--", newer, String(port), "--tls"],
    { cwd: root, stdio: ["ignore", "pipe", "pipe"], env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1" } });
  let text = "";
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`the fake update server did not start: ${text}`)), 120000);
    const take = d => {
      text += d;
      if (text.includes("Ctrl+C stops.")) { clearTimeout(timer); console.log(`fake update server on 127.0.0.1:${port} and TLS on ${port + 1}, offering ${newer}`); resolve(child); }
    };
    child.stdout.on("data", take);
    child.stderr.on("data", take);
    child.on("exit", code => { clearTimeout(timer); reject(new Error(`the fake update server exited with ${code}: ${text}`)); });
  });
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
