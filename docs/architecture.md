# System architecture and data design

**Document revision:** 1.9  
**Application version:** 0.1.0 (engineering scaffold)  
**Status:** Phase 01 stack selected by product owner; Phase 02 native SQLCipher/provider foundation verified; production data architecture remains unimplemented

## Architecture goals

- Keep the product useful offline, with local CPU inference as the baseline.
- Make data flow, model provenance, resource use, and error boundaries explicit.
- Avoid destructive edits and keep inferred text under user control.
- Persist enough version metadata to audit every job, output, and test result.

## Initial platform and workload boundary

The initial supported platform target is Windows 11. Target 64-bit, 4-core CPU and 8 GB RAM for feasibility measurements, with English-first input images up to 20 megapixels / 50 MB. These hardware and input limits remain provisional until benchmarked and approved. Export presets target a 1920, 2560, or 3840 pixel long edge, preserving aspect ratio. See the [Phase 00 decision record](implementation/phase-00-discovery.md).

## Phase 01 technology selection — owner approved

The product owner approved a Windows-native **C# / .NET 10 LTS / WPF** desktop client; **ONNX Runtime CPU** as the local inference boundary; **OpenCV 4.5+ through OpenCvSharp** for image-processing candidates; **SQLite encrypted with SQLCipher Community Edition** for project/job/text metadata; and a **Windows DPAPI-protected random data-encryption key**. Store image/output files separately with authenticated encryption and key references in the encrypted database. Keep models replaceable behind a versioned inference interface.

This aligns the launch OS with WPF's Windows-only support and avoids making GPU or network inference mandatory. SQLite alone is not encrypted. Phase 02 built pinned SQLCipher Community Edition and OpenSSL sources for x64 Windows and passed a `SQLitePCLRaw.provider.sqlcipher` probe for ciphertext, correct-key persistence, and wrong-key rejection. The probe verifies the provider boundary only; the production app database, DPAPI key handling, and user-data packaging are not implemented.

The current code provides a desktop shell, core library, generated version manifest, test-evidence CLI, and a bounded ONNX CPU graph probe. The product database and end-to-end image/model pipeline do not exist; its manifest reports database schema version `0`. The test-evidence ledger is a separate, plain-SQLite metadata store and must not be used for user images, OCR text, or production records.

### Model decision boundary

The first OCR candidates for Phase 03 are the exact PP-OCRv6 small detection and recognition ONNX model pair listed in the [Phase 01 decision record](implementation/phase-01-architecture-decision.md) and pinned with model/config hashes in `eng\phase03-models.json`. `Microsoft.ML.OnnxRuntime` 1.32.0 is the current CPU feasibility runtime. A test-only recognition harness now decodes and rectifies ground-truth word crops with OpenCvSharp, applies pinned recognizer preprocessing, and CTC-decodes output; its real-image metric is recognition-only and bypasses the detector. Synthetic detector/recognizer graph probes remain separate. Hugging Face metadata declares Apache-2.0, but this does not constitute a product quality or independent legal review. Detector postprocessing, end-to-end OCR, restoration/completion, and production integration remain unimplemented. Keep candidate text completion behind explicit review and acceptance.

## Component boundaries

1. **Desktop UI:** image import, preview, progress/cancel, comparison, OCR editing, marked suggestions, settings, and export.
2. **Application/job service:** validates job requests, applies resource limits, manages state and cancellation, and reports errors.
3. **Image safety and preparation:** decode supported formats through maintained libraries; validate dimensions/size; normalize orientation; preserve original bytes; create bounded working copies.
4. **Text-region and restoration pipeline:** identify regions; apply configured denoise, deblur, or scale operations; preserve each stage's configuration/version.
5. **OCR and candidate generation:** OCR returns text, confidence, region geometry, engine/model version, and pipeline version. Candidate generation may use detected text context locally; candidates remain marked as inferred until accepted.
6. **Export service:** creates a new output, preserves aspect ratio under the documented preset policy, and writes a provenance manifest.
7. **Persistence service:** versioned local database and app-managed file store; authenticated encryption at rest; explicit retention and deletion.
8. **Local model runtime:** CPU backend required; optional GPU backend. Verify bundled model identity/hash and compatibility before inference.

Keep network functionality outside the image-processing and persistence boundaries. The initial product has no network-dependent feature.

## Data flow and provenance

For each job, record a stable job ID and:

- application release version, build ID, and source revision when available;
- API/protocol version, database schema/migration version, and document-set revision;
- model identifier, model release/version, cryptographic content hash, and runtime/backend version;
- pipeline release/version and canonical configuration hash;
- input asset content hash and dimensions, without copying private image contents into diagnostic logs;
- requested output preset and resulting dimensions;
- status, timestamps, bounded error code, and user review state for text candidates.

Generated files should have a sidecar or database-linked output manifest containing these version references. Never overwrite the original. Do not claim exact reproducibility across hardware/runtime versions unless that behavior has been tested.

## Persistence model

Use SQLite encrypted with SQLCipher Community Edition for the embedded transactional database. The x64 Windows native SQLCipher build and .NET provider smoke test passed in Phase 02; production database integration, migrations, foreign keys, integrity checks, and transactions remain implementation work.

| Entity | Important fields and purpose |
| --- | --- |
| `application_manifest` | Current app/build/API versions, commit, dependency-lock hash, document revision, and build timestamp. |
| `projects` | Opaque ID, display name, timestamps, state. |
| `assets` | Opaque ID, project ID, role, relative path, dimensions, format, bytes, content hash, creation time, retention/deletion state. |
| `jobs` | ID, project ID, status/timestamps, app/build, schema, model, runtime, pipeline versions/hashes, requested preset, error code. |
| `text_regions` | Job/asset ID, normalized box, text, confidence, provenance (`recognized`, `inferred`, `user_edited`), review state. Protect this as sensitive data. |
| `test_runs` | Unique run ID, app/build/source revision, test suite version, environment, dataset version/hash, start/end, and run metadata. |
| `test_results` | One immutable row per case attempt: run ID, stable test/case version, status, expected/actual summary, duration, error/skip reason, artifact references, and all required component versions. |
| `schema_migrations` | Monotonic migration ID, checksum, applied time, application compatibility range. |
| `settings` | Versioned non-secret preferences. Never place encryption keys or passphrases here. |

`test_results` is append-only. A rerun creates another result row; it does not overwrite the earlier attempt. Every selected test case must have an explicit outcome, including skipped, not run, blocked, and errored states with reasons. See [Testing and results](testing-and-results.md) for required fields and storage behavior.

## File storage

- Keep image files out of database blobs by default; store them in an app-managed directory using opaque generated names and database-relative paths.
- Use bounded temporary storage, atomic output writes, disk-space preflight, safe cleanup, and a quota policy.
- Encrypt sensitive assets and database content at rest; include test evidence only when it contains no user data or secrets.
- Hash assets and model files for integrity/version identity; hashes are identifiers, not encryption.
- Define backup behavior independently. Backups must remain encrypted, identify the compatible app/schema versions, and have a tested restore path.

## Resource management

- Lazy-load one model instance where feasible; avoid duplicate weight copies.
- Set bounded job concurrency and intermediate-buffer lifetimes.
- For large images, use overlap-aware tiled processing or a documented size fallback; keep the original dimensions/content safe.
- Check free disk and memory before expensive stages, expose cancellation checkpoints, and release buffers promptly.
- Record hardware/runtime/environment details in performance test results. Establish limits from measurements on the published minimum device.

## Compatibility and migration

Every database migration is numbered, checksummed, and tested from supported prior schemas. The app must reject or safely handle unsupported forward schemas rather than corrupting data. The compatibility matrix in [Versioning](versioning.md) is authoritative and must be updated for each release.
