# Application-wide versioning and provenance

**Document revision:** 1.5  
**Application version:** 0.1.0 (engineering scaffold)  
**Status:** Build/test provenance and pinned Phase 03 model/runtime identities recorded; future product component versions remain pending

## Policy

Versioning is mandatory across the application. Versions must be stored, surfaced where useful, and used in compatibility checks, database migrations, test results, diagnostics, and output provenance. Do not rely on an informal release name, a mutable model filename, or a manually typed version in multiple locations.

## Version identifiers

| Component | Policy | Stored/used for |
| --- | --- | --- |
| Application release | Semantic Versioning (`MAJOR.MINOR.PATCH`); prerelease/build metadata for non-final builds. | Installer, UI About page, application manifest, jobs, test runs/results, support diagnostics. |
| Build identity | Unique build ID plus immutable source commit/revision and build timestamp. | Distinguish two builds with the same prerelease number; trace a shipped artifact to source. |
| Local API/protocol | Explicit independent version, including local IPC/message contracts if introduced. | Reject or negotiate incompatible callers and plugins. |
| Database schema | Monotonically increasing migration ID with checksum and compatibility range. | Migration tracking, safe upgrades/downgrades policy, job/result provenance. |
| Processing pipeline | Explicit release version plus canonical configuration hash. | Reproduce and compare processing behavior. |
| ML model | Provider/model identifier, exact release/revision, cryptographic content hash, and license metadata. | Integrity verification, compatibility checks, outputs, and evaluation records. |
| Runtime/backend | Exact inference runtime/library and CPU/GPU backend versions. | Diagnose numeric/performance differences and verify compatibility. |
| Dependencies | Locked versions and lockfile content hash. | Reproducible builds, security review, test evidence. |
| Test suite and case | Suite release plus stable test ID and case version. | Understand what a result actually tested after tests evolve. |
| Test dataset/fixture | Dataset ID/version and content hash. | Reproduce quality evaluations and identify data changes. |
| Documentation | Document-set revision, separate from product SemVer. | Identify the requirements/design/security/test policy reviewed for a release. |

## Single source of truth

Maintain a generated application manifest as the authoritative source for application/build/API/dependency/document versions. Generate it during the build from the release configuration and source revision. Do not independently hard-code versions in UI labels, diagnostics, tests, and package metadata.

The Phase 02 build generates this manifest for the current scaffold. The `DatabaseSchemaVersion` value is `0` until the production application database and its migrations exist. The separate test-evidence ledger has its own schema history (currently version 2) and is not the production database schema. If no Git revision is available, the manifest reports `uncommitted` and provides a source-tree hash; this workspace currently has no Git repository.

The x64 Windows SQLCipher build is separately pinned by the vcpkg registry baseline and native package source hashes in [the Phase 02 record](implementation/phase-02-engineering-foundation.md). The provider probe passed with SQLCipher 4.6.1, OpenSSL 3.5.10, and SQLitePCLRaw provider 3.0.5; the test-run environment stores native DLL hashes and the vcpkg executable hash. Do not treat the NuGet dependency-lock hash as covering native dependencies. This smoke test does not mean the production application database is integrated.

Phase 03 pins PP-OCRv6 small detector/recognizer repository revisions, ONNX and inference-configuration SHA-256 values, and the ONNX Runtime CPU package version in `eng\phase03-models.json`. The real-image evaluation additionally pins the annotation and licensed-subset identities in `eng\phase03-datasets.json`. Test runs verify model, configuration, annotation, subset-manifest, and image hashes before evaluation and persist the exact model/runtime/dataset/hardware identity. These candidates are for feasibility only; a pinned hash does not imply a quality, commercial-use, or production approval.

Every job, generated output manifest, diagnostic bundle, test run, and individual test result must reference the applicable version identifiers. Persist identifiers alongside records rather than assuming the current version applies to historical data. When a component does not apply to a test, record an explicit not-applicable value, not a missing or guessed version.

The manifest should include at minimum:

```text
application_version
build_id
source_revision
build_timestamp_utc
api_protocol_version
database_schema_version
document_set_revision
dependency_lock_hash
```

Job/output provenance and test records additionally include the pipeline/configuration, model/content hash, runtime/backend, and dataset/test versions when applicable. Never include secret values in a manifest.

## Compatibility and change rules

- Increment MAJOR for incompatible user-facing, API, or persisted-data changes; MINOR for backward-compatible features; PATCH for compatible fixes. Use `0.y.z` only while pre-1.0 and document any compatibility guarantees.
- Each database change adds a migration with unique increasing ID and checksum. Test upgrades from every supported schema and record these test outcomes. Define downgrade/restore behavior before release; never silently discard user data.
- Any model, model weights, pipeline configuration, OCR engine, or evaluation dataset change receives a new exact identity/version and must trigger relevant regression tests.
- A test definition change that affects inputs, expected results, or thresholds increments its test-case version. Historical test results remain immutable.
- Dependency changes update the lockfile and its hash; build and test records must reference the resulting lock state.
- Update the relevant documentation revision in the same change as a policy or behavior change. A release must cite the document-set revision reviewed.

## Release procedure

1. Select the app version and build identity; generate the manifest from the exact source and locked dependencies.
2. Pin model assets and pipeline configurations; verify their hashes and license metadata.
3. Apply and verify database migrations on supported prior schemas.
4. Run the required test matrix and store every individual outcome with complete version/environment provenance.
5. Review test report, unresolved failures/skips, security/license review, documentation revision, and compatibility matrix.
6. Package/sign the build and retain the manifest, test-result bundle, artifact hashes, and release notes.

No release is ready if its version manifest is missing, test records cannot identify the tested components, or required documentation/evidence is absent.
