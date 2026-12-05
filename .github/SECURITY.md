# Security

## Reporting a vulnerability

Please report it privately through GitHub: on the repository's
[Security tab](https://github.com/dimitar-grigorov/LangBlink/security), choose "Report a vulnerability". Do not
open a public issue for it.

Say what is affected, which version, and how to reproduce it. A fix goes out as a new release, and the advisory is
published with it.

## Scope

- `LangBlink.exe`, including anything that makes it load code or act on input it should not trust.
- The updater: the update check, the manifest, the download, its verification and the swap of the exe
  ([UPDATE-PROTOCOL.md](../docs/UPDATE-PROTOCOL.md)).
- The installer, `LangBlink-Setup.exe`, and its uninstaller.

Only the latest release is supported.
