# Phase 02 — Engineering, versioning, and test-evidence foundation

**Status:** Complete — engineering scaffold, native SQLCipher/provider probe, and metadata-ledger backup gates passed  
**Prerequisites:** Phase 01  
**Policies:** [Testing and results](../testing-and-results.md), [versioning](../versioning.md)

## Objective

Make builds and evidence traceable before application behavior accumulates. This phase implements the minimum engineering foundation needed to prove every later result is reproducible and persistently recorded.

## Work

- Initialize repository structure, build/package configuration, formatting/linting, unit-test runner, and platform-specific build checks.
- Generate a single-source application manifest containing app SemVer, build ID, source revision, UTC build time, API/protocol version, database schema version, document-set revision, and dependency-lock hash.
- Pin dependencies; record model manifest structure for later use; prohibit untracked/mutable model assets in release builds.
- Implement database migration tracking with monotonic IDs/checksums and a test-result ledger with append-only per-case records and explicit statuses.
- Verify that a rerun appends records, all required version fields are captured, artifact references are retained, and skips/errors have reasons.
- Define secret/PII redaction and artifact access/retention. Validate the ledger does not capture raw user images, OCR, keys, or sensitive paths.
- Produce a sample test report from executed foundation tests; label all cases and build versions accurately.

## Deliverables

- Reproducible build skeleton for selected platforms.
- Generated manifest available to application, tests, and diagnostics.
- Versioned database migration mechanism.
- Durable test-run/test-result ledger and report export.
- CI or local automation that fails when required version fields or test outcomes are missing.

## Exit gate

Builds expose correct immutable version identities. A deliberate test run demonstrates one record per selected case, append-only rerun behavior, explicit skipped/error reasons, full component/environment provenance, and recoverable ledger backup. These foundation tests themselves must have persisted result records.

## Implementation record

The solution now contains a .NET 10/WPF application shell, a core library, a test-evidence CLI, and an xUnit test project. Build properties are centrally managed and locked; generated manifests include app/API/database-schema/document versions, build identity, source-tree hash, and dependency-lock hash. The current app version is `0.1.0`; database schema version `0` explicitly means the production application database has not been implemented.

`scripts\Test.ps1` is the official local validation entry point. It restores in locked mode, builds, runs the test suite, emits TRX, and imports one result per registered case into `artifacts\test-evidence.sqlite`. That metadata-only ledger is plain SQLite and is not the production user-data database. Ledger schema version 2 adds per-test completion timestamps through a forward migration from v1; earlier rows were preserved. Run and result rows reject updates/deletes, and missing registered results are stored as `not_run`.

The official suite version `0.2.0` has four registered foundation cases. The latest complete run passed all four, including the SQLCipher provider probe and ledger backup assertions. Earlier failures and incomplete attempts remain recorded in the ledger rather than being overwritten. The NuGet vulnerability scan found no vulnerable direct or transitive packages.

No OCR, image restoration, DPAPI, or production application database has been implemented. The successful native build/probe proves only that the selected SQLCipher provider can encrypt, reopen, and reject a wrong key. Production schema migrations, DPAPI integration, and user-data backup/restore belong to later secure-core work and are not implied by this Phase 02 completion.

### SQLCipher build gate

SQLitePCLRaw's [README](https://github.com/ericsink/SQLitePCL.raw#encryption) says it no longer publishes encryption-enabled SQLite native builds for free and expects an external implementation. The project pins vcpkg registry baseline `2d936b0c73f29bed136514e801335c74c2779203`, resolving SQLCipher `4.6.1#3` and OpenSSL `3.5.10`; vcpkg verifies upstream source archive hashes. The .NET binding is pinned to `SQLitePCLRaw.provider.sqlcipher` `3.0.5`. `eng\Build-SqlCipher.ps1` builds x64 Windows native dependencies, verifies required runtime DLLs and SQLCipher/OpenSSL notices, and records the vcpkg identity plus native DLL hashes. The isolated `TextualImage.SqlCipherProbe` passed encrypted-header, correct-key persistence, and wrong-key rejection checks without changing the plain-SQLite evidence-ledger provider.
