# Security
FLIX processes local files with managed and native libraries and optional external subprocesses for documents and media. Treat untrusted documents with care. Process separation and limits are not a complete security sandbox.

Per-user registry changes use HKCU. New menu keys carry `FlixOwner`. If a menu write fails, restoration is best-effort: HKCU is not transactional. The original shell verb is not a key this application rewrites. Output is committed as a new file beside the source, without overwriting an existing file. That is not a guarantee for every failure. A killed process can leave a private `.flix-job-` directory, and an external engine may receive the original path as input. Diagnostic logs can contain file paths. New logs go under `%LOCALAPPDATA%\Flix\logs`. An older log folder is not deleted.

Please avoid uploading sensitive inputs or unsanitized logs in public issues. For an issue requiring confidentiality, use the repository's private vulnerability reporting if enabled; otherwise ask the maintainer for a private contact without posting exploit details.

No network service, telemetry or account is required at runtime. Building and optional dependency downloads access upstream package servers.

Native XML parsing for conversions and validation uses a hardened reader: DTD processing is prohibited and no external resolver is configured. XML inputs that declare a DTD or use entity expansion suitable for XXE are rejected with a controlled error rather than being silently accepted (baseline **E.2.7-E27**, `SafeXml.cs`).

## Distribution target — Full MSIX (G-220, documentation only)

Approved **primary** release shape is a **Full MSIX** package (`runFullTrust`, self-contained), with modern Explorer menus via packaged COM (`FlixShellModern06A.dll`, desktop4/5). **`runFullTrust` does not mean a complete sandbox**; treat package capabilities and full-trust boundaries explicitly in **G-SEC-01** (threat model **open**). **PUBLIC_RELEASE** remains **NO-GO**. LAB feasibility (STEP 219, Isolation A) is not a completed threat model for MSIX-only distribution. Production signing, publisher identity, and update channel are undecided (**G-SEC-03** and related gates **open**). **VERIFY** before **ADAPT** any path or identity logic for package layout (do not rely on `WindowsApps` path heuristics alone). Independence from FLIP is not declared complete (**G-SEC-02** open).

**Preserved controls (current tree):** `PathGuard` and `SafeXml` (DTD prohibited); conversion engine limits, hashes, and allowlists where implemented; protections around external engines (Pandoc/LibreOffice/FFmpeg subprocess boundaries). **Deployment rollback** (installer/package version) is distinct from **user data rollback**; do not conflate uninstall sample behavior with an approved data policy (**G-ARCH-02** open). Do not remove security protections, attributions, notices, or license texts without the relevant audit gate. Historical Inno/sparse installer surface remains in the repository until controlled retirement (**G-INNO-***). Legal license texts in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) are unchanged by this section.
