# Update protocol, version 1

How an app's release is published and how the app checks for it, asks the user and installs it. The protocol is
what apps share, whatever language they are written in. LangBlink is the first user; its C# client is
`src/AppUpdate` (see [ARCHITECTURE.md](ARCHITECTURE.md#updates)). A Delphi client follows the same rules with
WinHTTP, `System.JSON` and `System.Hash`.

## Why a manifest

An app could ask its host's API for the latest release instead. The manifest is there for three reasons:

- GitHub's API allows 60 requests an hour per address without an account, and colleagues behind one company NAT
  share an address. The manifest is a plain download from a fixed URL, which that limit does not cover (inferred
  from GitHub's documentation, not measured).
- It carries each file's size and SHA-256, so the client checks a download before installing it.
- Every host serves the same small file, so one client works with GitHub, GitLab or any web server.

## Publishing a release

A release is a set of files and one small manifest, `update.json`, reachable at a **fixed URL that always answers
with the latest stable release**.

| Host | Fixed URL of the manifest |
|---|---|
| GitHub, public repository | `https://github.com/<owner>/<repo>/releases/latest/download/update.json` |
| GitLab | `https://<host>/<group>/<project>/-/releases/permalink/latest/downloads/update.json` (a release asset link with `filepath` `/update.json`) |
| Any web server | any `https://` URL |

Sources: GitHub's "Linking to releases" and GitLab's "Release fields" documentation, read 2026-12-04. Whether
GitLab's permalink accepts a token for a private project is not verified; the fallback is its releases API.

Rules for the publisher:

1. Upload the files first and the manifest last, and make the release visible only when everything is uploaded.
   On GitHub: create a draft, upload, publish.
2. URLs inside the manifest point at that exact version (`.../releases/download/v1.2.3/App.exe`), never at "latest".
3. Versions are `major.minor.patch`. A pre-release (tag with a suffix, `v1.2.3-rc1`) is never the latest release.
4. A published version is never replaced. A fix is a new version.

## The manifest

UTF-8 JSON, at most 64 KB.

```json
{
  "protocol": 1,
  "app": "LangBlink",
  "version": "0.2.0",
  "published": "2026-12-20T09:30:00Z",
  "page": "https://github.com/dimitar-grigorov/LangBlink/releases/tag/v0.2.0",
  "notes": "Flags next to the language code.",
  "assets": [
    {
      "kind": "exe",
      "os": "windows",
      "arch": "x64",
      "url": "https://github.com/dimitar-grigorov/LangBlink/releases/download/v0.2.0/LangBlink.exe",
      "size": 1433600,
      "sha256": "0f3c...64 hex digits"
    },
    {
      "kind": "setup",
      "os": "windows",
      "arch": "x64",
      "url": "https://github.com/dimitar-grigorov/LangBlink/releases/download/v0.2.0/LangBlink-Setup.exe",
      "size": 2311168,
      "sha256": "9a41...64 hex digits"
    }
  ]
}
```

| Field | Required | Meaning |
|---|---|---|
| `protocol` | yes | `1`. New optional fields do not raise it; a breaking change does |
| `app` | yes | The app's id. A client rejects a manifest for another app |
| `version` | yes | `major.minor.patch` |
| `published` | no | UTC time of the release, exactly in the form `2026-12-20T09:30:00Z` |
| `page` | no | `https` page for people: release notes, manual download. Without it the client offers the app's own releases page wherever this document says `page` |
| `notes` | no | Plain text, at most 2000 characters, shown as it is and never interpreted as markup |
| `assets[].kind` | yes | `exe` (replaces the running exe), `setup` (an installer to run), `archive` (a zip of the app folder) |
| `assets[].os`, `arch` | yes | `windows`; `x64`, `arm64`, `x86` |
| `assets[].url` | yes | `https`, for this exact version |
| `assets[].size` | yes | Bytes, at least 1 |
| `assets[].sha256` | yes | Lower-case hex of the file |

A client ignores fields it does not know. A field that is present must have the form above; a field given twice,
or a URL the request rules below forbid (not `https`, a user name in it; plain `http` to loopback only in a
manifest that itself came from loopback), rejects the manifest. Without `assets` the client can only offer
`page`. A client that sees a higher `protocol` than it supports reads only `app`, `version` and `page`, installs
nothing and offers `page`.

## The client

### Requests

- `GET` over `https` only, through the system proxy, with `User-Agent: <App>/<version>`. No cookies, no
  identifiers, no query parameters of its own. Plain `http` only to loopback, for tests: as the manifest's own URL,
  and inside a manifest only when that manifest came from loopback, so no release host can point the client at a
  service on the user's machine.
- Redirects are followed at most 10 times, each only to `https`, or to plain `http` on loopback when the address
  that answered is itself on loopback.
- Limits: manifest 64 KB and 30 s; a download at most its declared `size`, with a deadline of 10 minutes. A declared
  `size` over the client's cap (100 MB unless the app sets another) is refused before anything is downloaded.
- A body that ends before its `Content-Length` is a network failure, not a short file. A deadline holds however
  slowly the bytes come: a client reads what has arrived instead of waiting for a full buffer.
- A source may add one request header (a token for a private project). The token is never logged.

### When to check

- The interval is a number of days, 1 to 60, or 0 for never. An app offers "Never", "Daily", "Weekly" and
  "Monthly" (30); its stored setting or an administrator may hold any value in the range. "Check now" always works.
- A new install is current: its first automatic check waits one full interval.
- After start the app waits 1 to 5 minutes (spread at random, so machines that start together do not ask
  together), then looks once an hour whether a check is due.
- A successful check, whatever it found, stamps the time. A failed automatic check retries after 1, 2, 4... hours,
  never later than one interval; the count lasts for the run of the process.
- A stamp from the future means the clock went back: check now.
- HTTP 403, 429 or 503 with `Retry-After` or `X-RateLimit-Reset` is a failure that names the time to wait. That time
  counts when it is later than the back-off, and it too is never later than one interval.

### What a check decides

1. The manifest parses and `app` matches, otherwise: failed, with the reason.
2. `version` is not newer than the running one: up to date.
3. A higher `protocol` than the client supports, or no asset matching the client's kind, operating system and
   architecture: available, cannot install, offer `page`.
4. Otherwise: available.

### Asking (apps with a user interface)

- A version is announced **once**, however many checks see it. After "Not now" the app does not ask again about
  that version; its menu keeps offering it. Since announcements only follow checks, the check interval is also the
  shortest time between two questions, so a burst of releases cannot mean a question every day.
- An automatic find is announced without taking the focus: a notification and the menu; the question opens when
  the user clicks either. An app without a notification area may open it on its own only after a pause in the
  input, with "Not now" as the default. It offers "Update and restart", "Not now" and a link to `page`.
- A manual check always answers: up to date, available, or the error.
- "Install updates without asking" skips the question; the app then restarts into the new version when the session
  is idle or locked. A version whose install failed that way is not tried again at every check: it is announced
  once, like any other.

### Apps without a user interface

A console tool or a service checks on the same schedule. Configured to update silently, it installs what it finds
and applies its own restart rule; otherwise it reports the newer version in its output or log and does nothing.

### Installing (`kind: exe`)

1. Delete an `<exe>.new` left from before, a read-only one too, then create it beside the running exe. Access
   denied means the folder is not the user's to write (Program Files): install nothing and offer `page`.
2. Download into that file, computing SHA-256 while writing. Stop at `size` bytes.
3. Size and SHA-256 must match the manifest. Otherwise delete the file and report the error.
4. Rename the running exe to `<exe>.old`, rename `.new` to the exe's name; when another program holds `.new`
   (a scanner), try that for about a second; if it still fails, rename back.
5. Start the new exe with `--restarted` and exit. The new process waits up to 10 s for the old one, deletes
   `.old`, and records its version where the installer recorded it.

The download can be cancelled until step 4. Nothing is ever executed or installed that failed step 3.

`setup` and `archive` are reserved for apps of more than one file; their install steps are defined when the first
such app needs them.

### State the client keeps

| Name | Content |
|---|---|
| `LastUpdateCheck` | Unix seconds of the last successful check; a new install stamps its first start here |
| `NotifiedVersion` | The version last announced |
| `LastVersion` | The version that last ran, to greet a first run and to report "updated from" |

## Trust

| Level | Protects against | State |
|---|---|---|
| 1. HTTPS and SHA-256 from the manifest | A damaged or swapped download in transit | Version 1 |
| 2. Authenticode: the download is signed by the same publisher as the running exe | A release replaced on the host by someone without the signing key | When the app is code signed |
| 3. Build attestation (Sigstore, GitHub artifact attestations): the file was built by the repository's release workflow | The same, without a certificate | Later; the manifest gets an optional `attestation` URL |

The manifest and the files come from the same host, so level 1 does not protect against a taken-over release
page. Levels 2 and 3 do.

## Testing a client

`dotnet run --project tools/FakeUpdateServer -- <newer exe> [port] [--tls]` serves `/update.json` and the file on
`127.0.0.1`, port 8765 by default; `--tls` also answers on the next port with a self-signed certificate, which a
client must refuse. The version it offers is the one in the exe's version resource, else 99.0.0. Modes, chosen
with `?mode=` on the manifest URL or switched at run time with `GET /mode?mode=...`:

| Mode | Serves | The client must |
|---|---|---|
| `good` | A newer version with the right hash | Offer and install it |
| `same`, `older` | The version the client names in its `User-Agent`, an older one | Say it is up to date |
| `badhash` | A wrong `sha256` | Install nothing, report the mismatch |
| `badsize` | A `size` one byte more than the file | Install nothing |
| `nohash` | An asset without `sha256` | Reject the manifest |
| `wrongapp` | Another `app` | Reject the manifest |
| `protocol2` | `"protocol": 2` | Install nothing, offer the page |
| `noasset` | Only an `arm64` asset | Offer the page |
| `slow` | The file in 50 parts over about 5 s, without `Content-Length` | Show progress, allow Cancel |
| `redirect` | A 302 for the manifest and one for the file | Follow them |
| `badredirect` | A 302 to plain `http` on another host | Refuse it |
| `ratelimit` | 429 with `Retry-After: 1800` | Report until when, back off |
| `garbage` | An HTML page with status 200 | Report an unexpected reply |
| `noanswer` | Nothing: the manifest's connection stays open and silent | Give up at its deadline |
| `reset` | The manifest's connection reset, before any reply | Report a network failure |
| `refused` | A 302 to a port on loopback where nothing listens | Report a network failure |
| `http500`, `http503` | That status for the manifest | Report the server's error |
| `http503retry` | 503 with `Retry-After: 120` | Report until when, back off |
| `bigmanifest` | A valid manifest of 64 KB and one byte | Refuse it by its `Content-Length` |
| `stall` | Half the file, then silence | Give up at the deadline, install nothing |
| `resetfile` | Half the file, then the connection reset | Report a network failure, install nothing |
| `short` | Half the file, then the connection closed, short of its `Content-Length` | Report a network failure, install nothing |
| `long` | The file, then 1000 bytes past its `Content-Length` | Take the file without them and install it |
| `trickle` | The file in 1 KB parts over about 3 s, with `Content-Length` | Read each part as it comes, install it |

A test makes the deadlines a few seconds long. WinHTTP notices a timeout up to about 2 s late (measured 2026-12-05),
and a refused connection to loopback takes Windows about 2 s.
