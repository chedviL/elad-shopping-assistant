# certs/

Optional, **machine-specific** extra root CAs for networks that inspect TLS
(for example NetFree or antivirus web shields). Everything here except this
README and `.gitignore` is ignored by Git.

- Generate on Windows: `powershell -File scripts/collect-local-ca.ps1`
- Docker builds copy any `*.crt` file from this folder into the image trust store.
- Local Python tooling: set `SSL_CERT_FILE` to `certs/local-ca-bundle.crt` (see README).

These are public CA certificates, not secrets, but they describe one developer's
machine and must not be committed. Cloud builds run with this folder empty.
