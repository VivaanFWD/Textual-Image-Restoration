# Product requirements

**Document revision:** 1.2  
**Application version:** Not assigned  
**Status:** Proposed; acceptance thresholds require baseline measurements

## Scope

Build an offline-first desktop application that improves legibility of images containing text, extracts visible text, and offers uncertain completions for human review. Keep source images unchanged. The product does not guarantee recovery of the original text when pixels are absent or unrecoverable.

### Initial release target

- **Platform:** Windows 11. Windows 10 Home/Pro is not in the initial support promise because its support lifecycle has ended; see the [Phase 00 decision record](implementation/phase-00-discovery.md).
- **Input use cases:** Photos, screenshots, and scans containing text.
- **Language:** English-first. Additional languages require their own rights-cleared evaluation and quality gates.
- **Feasibility hardware target:** 64-bit CPU with 4 cores and 8 GB RAM. This is a prototype target, not a verified minimum until Phase 03 measures it.
- **Feasibility input limit:** 20 megapixels and 50 MB per image. Validate this limit before treating it as a supported hard cap.
- **Export presets:** long edge 1920, 2560, or 3840 pixels, preserving aspect ratio and not cropping. Exact file formats and whether smaller images may be enlarged remain Phase 01 decisions.
- **Encryption key handling:** Windows DPAPI `CurrentUser`-protected key material; recovery, backup, profile migration, and loss behavior remain to be designed and tested.
- **Quality/performance release thresholds:** establish from Phase 03 baselines and approve numeric gates before Phase 05 MVP acceptance.

## User and product requirements

| ID | Requirement |
| --- | --- |
| FR-01 | Import an image, validate its type, metadata, dimensions, and size, and explain unsupported or rejected inputs. |
| FR-02 | Show the original and a non-destructive enhanced preview; support comparison without overwriting the source. |
| FR-03 | Detect text regions and run OCR locally, retaining region geometry, recognized text, confidence, and model/pipeline provenance. |
| FR-04 | Show inferred text separately from recognized text, visually mark uncertainty, and require explicit user acceptance before treating a suggestion as confirmed. |
| FR-05 | Allow correction and rejection of OCR results and suggestions. |
| FR-06 | Export at long-edge presets of 1920, 2560, or 3840 pixels and at original dimensions. Preserve aspect ratio; do not silently crop or stretch. |
| FR-07 | Report progress, allow cancellation, enforce resource and disk limits, and present actionable errors. |
| FR-08 | Work with network access disabled. Normal processing must not upload images, OCR text, metadata, keys, or diagnostics. |
| FR-09 | Encrypt stored project data at rest and provide documented deletion and backup behavior. |
| FR-10 | Record application/model/pipeline/schema versions for jobs and outputs so results can be reproduced or diagnosed. |
| FR-11 | Persist a versioned record for every executed test case, including pass, fail, error, and skipped/not-run outcomes. Never store only aggregate pass rates. |

## Quality attributes

- **Compatibility:** CPU-only operation is required on the published minimum supported hardware. “Any PC” is not a valid compatibility promise; publish a tested OS, CPU, memory, storage, and image-size matrix.
- **Performance:** Measure startup, peak memory, CPU utilization, per-image latency, and disk usage on baseline hardware. Set numeric gates after a prototype baseline; do not invent targets before measurement.
- **Quality:** Measure OCR accuracy, legibility, false completion rate, image fidelity, and human acceptance on a rights-cleared, versioned dataset. Distinguish machine observations from inferred candidates in metrics and UX.
- **Reliability:** Preserve originals, write files atomically, recover or clean up interrupted jobs safely, and make processing failures explicit.
- **Reproducibility:** Retain exact application/build, model, pipeline/configuration, dataset, runtime, and test versions with relevant jobs, outputs, and test results.
- **Accessibility and usability:** Keyboard-accessible review/export, clear uncertainty presentation, understandable errors, and accessible contrast/labels. Define platform-specific verification before release.
- **Maintainability:** Keep model implementations replaceable behind stable interfaces; document and migrate persisted schema changes.
- **Commercial readiness:** Verify licenses for source code, dependencies, models, and evaluation data; provide supported-platform and limitation statements.

## Non-goals for the initial release

- Cloud inference, upload, accounts, remote telemetry, or cross-device synchronization.
- Silent auto-completion, guaranteed transcription of missing text, or automatic modification of the source image.
- Requiring a GPU.

## Acceptance gates

Release criteria must be assigned numeric values during discovery and recorded in a versioned release checklist. At minimum:

1. Import, enhancement, OCR, review, and export work with networking disabled.
2. Source assets remain unchanged; export sizing follows the documented policy.
3. Inferred candidates are distinguishable from observed and user-corrected text and cannot be silently merged.
4. Resource limits are tested on the published minimum hardware.
5. Security, encryption, key loss/recovery, deletion, crash recovery, and encrypted backup/restore behaviors have recorded outcomes.
6. Every executed test case has a durable, immutable, versioned result record as defined in [Testing and results](testing-and-results.md).
7. Release artifacts and documentation identify compatible application, database, pipeline, and model versions.
8. License, privacy, accessibility, and supported-platform reviews are complete and documented.

## Traceability

Use stable requirement IDs in test case IDs and release evidence (for example `FR-08` → `NET-OFFLINE-001`). When a requirement changes, retain the old test result as historical evidence, add or revise test cases with a new test-case version, and execute them against the new build.
