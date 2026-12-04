// Prints the version from Directory.Build.props; with --check <tag>, fails unless the tag (v1.2.3 or v1.2.3-rc1) matches it.
const fs = require("fs"), path = require("path");

const props = fs.readFileSync(path.join(__dirname, "..", "Directory.Build.props"), "utf8");
const found = props.match(/<Version>(\d+\.\d+\.\d+)<\/Version>/);
if (!found) {
  console.error("no <Version>major.minor.patch</Version> in Directory.Build.props");
  process.exit(1);
}
const version = found[1];

const i = process.argv.indexOf("--check");
if (i < 0) {
  console.log(version);
} else {
  const tag = process.argv[i + 1] || "";
  const m = tag.match(/^v(\d+\.\d+\.\d+)(-[0-9A-Za-z.-]+)?$/);
  if (!m || m[1] !== version) {
    console.error(`tag "${tag}" does not match version ${version} in Directory.Build.props`);
    process.exit(1);
  }
  console.log(`tag ${tag} matches version ${version}`);
}
