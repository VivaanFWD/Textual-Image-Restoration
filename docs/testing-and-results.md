# Testing strategy and durable result records

**Document revision:** 1.7
**Application version:** 0.1.0 (engineering scaffold)  
**Status:** Phase 02 foundation gates passed; Phase 03 graph probes, recognition-only baseline, and exploratory full-image detector/recognizer metrics are recorded; product quality remains untested

## Mandatory record-every-result policy

Every test case that is selected for a test run must produce a durable result record. This includes pass, fail, error, skipped, blocked, and not-run outcomes; a skipped/not-run result must state why. A rerun is a new immutable attempt and must never overwrite a previous result. Aggregate summaries are useful views but are not a substitute for individual case records.

Never report unexecuted tests as passing. The base suite covers build-manifest, test-evidence ledger, SQLCipher provider, bounded model-input validation, CTC decoding, and synthetic detector postprocessing. The Phase 03 graph suite uses synthetic tensors. A separate Phase 03 real-image case evaluates the recognizer only on rights-matched HierText ground-truth word crops; the full-image suite separately exercises detection and recognition.

## Current foundation evidence

Run the local versioned suite from the repository root with:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1
```

The script restores in locked mode, builds the solution, runs xUnit, retains the TRX artifact, and imports each registered test case into `artifacts\test-evidence.sqlite`. The ledger is plain SQLite containing test metadata only; it is not the production encrypted database. Ledger schema v2 adds per-test completion timestamps through a transactional migration from v1. Previous result rows remain intact, and update/delete triggers enforce append-only run and result records.

The base suite is version 0.6.0 and includes seven registered cases. Its latest passing run is `44806bc36246474892b8edf9ede648d4` (TRX `artifacts\trx\0d48b52de4c34478875ceeafe850f257.trx`). The Phase 03 graph suite (0.1.0) records one detector and one recognizer CPU graph probe; its final passing run is `50a83a981ad74960a45f5959ff5a66d9` (TRX `artifacts\trx\374f43b0f42e42a78e48ac8e07d737b0.trx`). The separate real-image suite (0.2.0) records recognition-only metrics for the pinned 190-image rights-matched subset with the verified CTC space mapping; its latest passing run is `401f1e7174d8479f8ac96f7f8c878f9e` (TRX `artifacts\trx\13e61381d9c54cbda60ea9c654ef0631.trx`). The full-image suite (0.1.0) passed run `2354d9cadee54123a7c5c40833d8f29b` (TRX `artifacts\trx\2cc57c4423c244419301f6cfc00ca88b.trx`) over all 190 images; its aggregate metrics are detailed under Phase 03 in the feasibility report. All suites use the append-only ledger and sanitized TRX artifacts. These feasibility runs do not establish product quality, release thresholds, model suitability, or security readiness. Earlier failed attempts and all other reruns remain in the ledger.

Run the bounded real-image baseline only after the pinned model configs and local dataset subset are present:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1 -Phase03RealImages
```

Run the separately versioned full-image evaluation on the same verified local corpus with:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1 -Phase03EndToEnd
```

The full-image suite uses dynamic detector input with the pinned PaddleOCR resize defaults and DB postprocessing. It one-to-one matches detected quadrilaterals to eligible ground-truth lines at polygon IoU 0.5, ignores illegible/empty regions for false-positive counts, and treats unmatched eligible lines as empty predictions for end-to-end exact match/CER. It stores aggregate metrics only, never OCR strings or image payloads. The initial attempt using the graph-probe dimensions as a fixed input failed and remains recorded; the corrected run follows the model's dynamic spatial input.

The runner verifies the pinned model/config, annotation, subset-manifest, and per-image hashes before test execution. The test emits aggregate counts, word exact-match rate, character error rate, printed/handwritten aggregates, inference latency, and process memory. It does not emit OCR predictions/reference strings or include the image payloads in the ledger/TRX.

PaddleOCR's pinned PP-OCRv6 training config sets `use_space_char: true`; its CTC decoder places blank at class 0, the 18,708 configured characters at classes 1–18,708, and space at class 18,709. The exported ONNX inference YAML omits this flag, but the verified mapping is recorded with its source revisions in `eng\phase03-models.json`. The decoder unit test and real-image evaluation assert the mapping. The versioned rerun supersedes the provisional baseline. Real-image metrics remain recognition-only and do not establish detector or end-to-end quality.

## Test levels

- **Unit:** validators, version parsing, geometry, aspect-ratio behavior, confidence/provenance handling, limits, serialization, encryption wrappers, and migration logic.
- **Integration:** decoder and pipeline boundaries, model/runtime compatibility, database/file atomicity, encryption and key handling, and job cancellation.
- **System/UI:** offline import-to-export flow, accessibility-critical interactions, comparison, suggestion review, errors, and crash recovery.
- **Quality evaluation:** OCR accuracy, false-completion rate, legibility, image fidelity, and human acceptance on a rights-cleared, versioned corpus with fixed metrics and thresholds.
- **Security/privacy:** malformed media, resource exhaustion, tampered models, path handling, network isolation, sensitive-data redaction, wrong-key behavior, deletion, and encrypted backup/restore.
- **Performance/compatibility:** startup, peak RAM, CPU use, disk consumption, image-size tiers, cold/warm inference, and supported OS/hardware matrix.

## Stable test identity and versions

Each test has a stable `test_id`, a `test_case_version`, requirement IDs, and a test-suite release. Change the case version when its behavior, inputs, expected outcome, or acceptance threshold changes. Retain all historical result rows. Version datasets and fixtures independently by dataset ID/version/content hash; evaluation data must be rights-cleared.

## Required record fields

Persist one record for each test attempt with at least:

- `result_id`, `run_id`, `test_id`, `test_case_version`, requirement IDs, suite name/version;
- status (`passed`, `failed`, `errored`, `skipped`, `blocked`, `not_run`) and reason where applicable;
- expected result and concise actual result, assertion/error code, start/end timestamps, duration;
- application SemVer, build ID, source commit/revision, API/protocol version, dependency-lock hash;
- database schema/migration version, document-set revision, pipeline version/configuration hash;
- model identifier/version/content hash and inference runtime/backend version, where relevant;
- dataset/fixture ID/version/hash, random seed, and test harness version, where relevant;
- operating system/version, CPU architecture/model, available RAM, runtime, and relevant device/backend details;
- artifact references (logs, metrics, screenshots, benchmark summaries) with retention/access metadata.

Do not persist raw user images, OCR text, keys, passphrases, secrets, or personally identifying file paths in the test ledger or exported test artifacts. Use synthetic or rights-cleared fixtures. Redact error output before persistence.

## Storage and integrity

- Use an append-only structured local ledger (implemented as plain SQLite for non-sensitive test metadata) with schema versioning and transactionally stored run/per-case rows. The online-backup CLI and integrity/schema/row-count checks are implemented and tested for this metadata ledger; production user-data backup/restore and CI archival remain unimplemented.
- Before ingestion, `scripts\Test.ps1` removes test host/user/workspace path metadata from newly generated TRX artifacts while preserving test outcomes and metrics. Older immutable TRX artifacts predate this sanitization and may contain host/path metadata; they are retained as historical evidence.
- The prior verified full-image snapshot `artifacts\test-evidence-phase03-end-to-end-verified-backup.sqlite` contains 28 runs and 85 per-case results. The latest verified snapshot is `artifacts\test-evidence-phase03-documentation-final-verified-backup.sqlite`; it contains 29 runs and 92 per-case results, passed schema-v2 and SQLite integrity checks, and has SHA-256 `3b38c3fb7388171c7dfdfb4a85f69fed3ad93db9033e9edd48c19985f5169995`. Existing snapshots are immutable; later runs must create a new destination.
- CI may export a portable structured bundle for archival; every bundle must identify the ledger schema and all product/test versions. Do not depend on expiring ephemeral logs as the sole record.
- Restrict update/delete access to test results. Corrections are additional records linked to the prior record; preserve the original.
- Record run-level metadata once in `test_runs`, and keep the full per-case result in `test_results`. Preserve artifacts in a controlled location and store references/hashes, not image payloads.
- Document retention, access, backup, restore, and deletion rules for test data before enabling shared CI storage.

## Release evidence

For each release candidate, generate a test report from the individual records. It must state the exact app/build/source revision, component versions, environment, cases executed/skipped, failures, metrics, and artifact locations. Release gates cannot pass while required tests are absent or unresolved. If a test cannot run on a target platform, record that limitation and explicitly disposition the release risk.
