// Builds bin/LangBlink.exe, one NativeAOT exe for win-x64. The arguments combine:
//   node tools/build.js [test] [setup] [--version <major.minor.patch>]
// test also runs the unit tests of LangBlink.slnx; setup then compiles installer/LangBlink.iss into
// bin/LangBlink-Setup.exe with Inno Setup 6. The release workflow runs "build test setup".
// --version builds the exe with another version into bin/<version>/, never over bin/LangBlink.exe: a newer exe for
// the fake update server.
const fs = require("fs"), path = require("path"), { spawn } = require("child_process");

const root = path.join(__dirname, "..");
const args = process.argv.slice(2);
const withTests = args.includes("test"), withSetup = args.includes("setup");
const versionAt = args.indexOf("--version");
const version = versionAt < 0 ? null : args[versionAt + 1] || "";

const out = version ? path.join("bin", version) : "bin";
const exe = path.join(root, out, "LangBlink.exe");
const installer = path.join(root, "installer", "LangBlink.iss");
// The build's only network use is NuGet restore: no telemetry from the dotnet CLI or the test platform.
const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", TESTINGPLATFORM_TELEMETRY_OPTOUT: "1" };

// Inno Setup's compiler from its per-user or per-machine folder, else from PATH.
const iscc = () => [path.join(process.env.LOCALAPPDATA || "", "Programs"), process.env["ProgramFiles(x86)"], process.env.ProgramFiles].filter(Boolean)
  .map(d => path.join(d, "Inno Setup 6", "ISCC.exe")).find(f => fs.existsSync(f)) || "ISCC";

function run(cmd, cmdArgs) {
  return new Promise((resolve, reject) => {
    const p = spawn(cmd, cmdArgs, { cwd: root, stdio: "inherit", env });
    p.on("error", e => reject(e.code === "ENOENT" ? new Error(`${cmd} not found`) : e));
    p.on("close", code => code === 0 ? resolve() : reject(new Error(`${path.basename(cmd)} exited with ${code}`)));
  });
}

// Windows does not open a running exe for writing; asking first beats a copy error at the end of a long build.
function checkNotRunning() {
  try {
    fs.closeSync(fs.openSync(exe, "r+"));
  } catch (e) {
    if (e.code === "EBUSY") throw new Error(`${path.relative(root, exe)} is running: close LangBlink, then build again`);
    if (e.code !== "ENOENT") throw e;
  }
}

async function main() {
  const unknown = args.find((a, i) => a !== "test" && a !== "setup" && i !== versionAt && i !== versionAt + 1);
  if (unknown) throw new Error(`unknown argument "${unknown}": use build [test] [setup] [--version <major.minor.patch>]`);
  if (version !== null && !/^\d+\.\d+\.\d+$/.test(version)) throw new Error("--version takes major.minor.patch");
  if (version && withSetup) throw new Error("build setup takes the version of Directory.Build.props, not --version");
  if (withSetup && !fs.existsSync(installer)) throw new Error("build setup: there is no installer\\LangBlink.iss to compile yet");
  checkNotRunning();

  await run("dotnet", ["publish", path.join("src", "LangBlink", "LangBlink.csproj"), "-c", "Release", "-r", "win-x64", "-o", out,
    ...(version ? [`-p:Version=${version}`] : [])]);
  if (withTests) await run("dotnet", ["test", "--solution", "LangBlink.slnx"]);
  if (withSetup) {
    await run(iscc(), ["/Q", path.join("installer", "LangBlink.iss")]);
    console.log(`bin\\LangBlink-Setup.exe ${Math.round(fs.statSync(path.join(root, "bin", "LangBlink-Setup.exe")).size / 1024)} KB`);
  }
  console.log(`${path.relative(root, exe)} ${Math.round(fs.statSync(exe).size / 1024)} KB`);
}

main().catch(e => { console.error(e.message); process.exit(1); });
