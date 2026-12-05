# Update protocol, version 1

How an app's release is published, and how the app checks for it, asks the user and installs it. Apps share the
protocol whatever language they are written in. LangBlink's client is the library in `src/AppUpdate`.

## Why a manifest

The app downloads a small manifest from a fixed URL instead of asking the host's API. GitHub's API allows 60
requests an hour per address without an account, which users behind one NAT share; a plain release download is not
counted against that limit. The manifest also carries each file's size and SHA-256, and any web server can host it.

## Publishing a release

A release is a set of files plus `update.json`, at a fixed URL that always answers with the latest stable release:
`https://github.com/<owner>/<repo>/releases/latest/download/update.json` on GitHub, any `https://` URL elsewhere.

1. Upload the files first and the manifest last, and make the release visible only when all are there. On GitHub:
   create a draft, upload, publish.
2. URLs inside the manifest point at that exact version (`.../releases/download/v1.2.3/App.exe`), never at "latest".
3. Versions are `major.minor.patch`. A tag with a suffix (`v1.2.3-rc1`) is a pre-release and never the latest.
4. A published version is never replaced; a fix is a new version.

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
| `protocol` | yes | `1`. A breaking change raises it; a new optional field does not |
| `app` | yes | The app's id; a manifest for another app is rejected |
| `version` | yes | `major.minor.patch` |
| `published` | no | UTC, exactly in the form `2026-12-20T09:30:00Z` |
| `page` | no | `https` page for people. Without it the client offers the app's releases page |
| `notes` | no | Plain text, at most 2000 characters, never read as markup |
| `assets[].kind` | yes | `exe` replaces the running exe, `setup` is an installer, `archive` a zip of the app folder. Only `exe` has install steps so far |
| `assets[].os`, `arch` | yes | `windows`; `x64`, `arm64` or `x86` |
| `assets[].url` | yes | `https`, for this exact version |
| `assets[].size` | yes | Bytes, at least 1 |
| `assets[].sha256` | yes | Lower-case hex of the file |

A client ignores fields it does not know. A known field in another form, a field given twice, or a URL the request
rules forbid rejects the manifest. A client that sees a higher `protocol` reads only `app`, `version` and `page`,
installs nothing and offers `page`.

## The client

### Requests

- `GET` over `https` only, through the system proxy, with `User-Agent: <App>/<version>`, no cookies, no identifiers
  and no query parameters of its own. Plain `http` only to loopback, for tests: as the manifest's URL, and inside a
  manifest only when that manifest came from loopback.
- At most 10 redirects, each to `https`, or to `http` on loopback when the address that answered is on loopback.
- The manifest within 64 KB and 30 s. A download within its declared `size` and 10 minutes; a `size` over the cap
  (100 MB unless the app sets another) is refused before the download. A deadline holds however slowly bytes come.
- A body that ends before its `Content-Length` is a network failure, not a short file.
- A source may add one request header, such as a token for a private project. The token is never logged.

### When to check

- The interval is 1 to 60 days, or 0 for never. "Check now" always works.
- A new install is current: its first automatic check waits one full interval.
- After start the app waits a random 1 to 5 minutes, so machines started together do not ask together, then looks
  once an hour whether a check is due.
- A successful check stamps the time. A failed automatic check retries after 1, 2, 4... hours, never later than one
  interval. A stamp from the future means the clock went back: check now.
- HTTP 403, 429 or 503 with `Retry-After` or `X-RateLimit-Reset` names the time to wait. It counts when it is later
  than the back-off, and is never later than one interval either.

### What a check decides

1. The manifest does not parse or `app` does not match: failed, with the reason.
2. `version` is not newer than the running one: up to date.
3. A higher `protocol`, or no asset for the client's kind, OS and architecture: available, but offer only `page`.
4. Otherwise: available.

### Asking

- A version is announced once, however many checks see it. After "Not now" the app does not ask about it again,
  though its menu keeps offering it. A burst of releases therefore cannot mean more than one question per interval.
- An automatic find is announced without taking the focus (a notification, the menu); the question opens when the
  user clicks either. An app with no notification area may open it after a pause in the input, with "Not now" as
  the default. The question offers "Update and restart", "Not now" and a link to `page`.
- A manual check always answers: up to date, available, or the error.
- "Install updates without asking" skips the question and restarts when the session is idle or locked. A version
  whose silent install failed is then announced once, like any other.
- An app without a user interface installs silently if so configured, else reports the version in its log.

### Installing

1. Delete an `<exe>.new` left from before, a read-only one too, and create it beside the running exe. Access denied
   means the folder is not the user's to write (Program Files): install nothing and offer `page`.
2. Download into it, computing SHA-256 while writing, and stop at `size` bytes.
3. Size and SHA-256 must match the manifest; otherwise delete the file and report the error. Nothing that failed
   this step is ever run.
4. Rename the running exe to `<exe>.old` and `.new` to the exe's name. If another program (a scanner) holds `.new`,
   keep trying for about a second, then rename back.
5. Start the new exe with `--restarted` and exit. The new process waits up to 10 s for the old one, deletes `.old`
   and records its version.

The download can be cancelled until step 4.

### State the client keeps

`LastUpdateCheck` (Unix seconds of the last successful check; a new install stamps its first start),
`NotifiedVersion` (the version last announced) and `LastVersion` (the version that last ran, for the "updated from"
notice).

## Trust

Version 1 rests on HTTPS and the SHA-256 in the manifest, which catch a damaged or swapped download. The manifest and
the files come from the same host, so a taken-over release page is not covered. An Authenticode check against the
running exe's publisher, or a build attestation, would cover it.

## Testing a client

`dotnet run --project tools/FakeUpdateServer -- <newer exe> [port] [--tls]` serves `/update.json` and the file on
`127.0.0.1`, port 8765 by default; `--tls` also answers on the next port with a self-signed certificate, which a
client must refuse. It offers the version in the exe's version resource, else 99.0.0. The mode comes from `?mode=`
on the manifest URL, or `GET /mode?mode=...` switches it.

| Mode | Serves | The client must |
|---|---|---|
| `good` | A newer version with the right hash | Offer and install it |
| `same`, `older` | The client's own version, an older one | Say it is up to date |
| `badhash`, `badsize` | A wrong `sha256`, a `size` one byte too large | Install nothing |
| `nohash`, `wrongapp` | An asset without `sha256`, another `app` | Reject the manifest |
| `protocol2`, `noasset` | `"protocol": 2`, only an `arm64` asset | Offer the page |
| `slow`, `trickle` | The file in parts over a few seconds, without and with `Content-Length` | Show progress, allow Cancel, install it |
| `redirect`, `badredirect` | A 302 for manifest and file, a 302 to `http` on another host | Follow the first, refuse the second |
| `ratelimit`, `http503retry` | 429 with `Retry-After: 1800`, 503 with `Retry-After: 120` | Report until when, back off |
| `garbage`, `http500`, `http503` | An HTML page with 200, that status | Report the server's reply |
| `bigmanifest` | A valid manifest of 64 KB and one byte | Refuse it by its `Content-Length` |
| `noanswer`, `stall` | Silence for the manifest, silence after half the file | Give up at the deadline |
| `reset`, `refused`, `resetfile`, `short` | A reset, nobody listening, a reset or close after half the file | Report a network failure, install nothing |
| `long` | The file, then 1000 bytes past its `Content-Length` | Take the file without them |

A test makes the deadlines a few seconds long. WinHTTP notices a timeout up to about 2 s late, and a refused
connection to loopback takes Windows about 2 s.
