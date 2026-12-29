# Documentation index

**Document set revision:** 2.4
**Product release:** Not assigned; the product is in planning  
**Status:** Product design remains in planning; Phase 03 feasibility probing is in progress

This documentation is the baseline product specification. A feature is not considered ready for implementation or release until its requirements, design, security/privacy impact, versioning, and verification obligations are documented.

## Documents

| Document | Purpose |
| --- | --- |
| [Implementation roadmap](implementation/README.md) | Ordered implementation phases, dependencies, deliverables, and exit gates |
| [Requirements](requirements.md) | Scope, functional requirements, quality attributes, limitations, and acceptance gates |
| [Architecture](architecture.md) | Local processing pipeline, component boundaries, data model, storage, and provenance |
| [Security and privacy](security-and-privacy.md) | Threat model, local encryption, offline boundary, retention, and secure handling |
| [Testing and results](testing-and-results.md) | Test strategy and the mandatory durable record for every test outcome |
| [Versioning](versioning.md) | Product-wide version identifiers, compatibility, release process, and provenance rules |

## Documentation change control

- Keep document-set revision separate from application SemVer. Use the application version policy in [Versioning](versioning.md) for product releases.
- Update affected documents in the same change as the behavior, architecture, schema, security, or test-process change.
- Record decisions and rationale; identify unresolved choices as open rather than implying they are settled.
- Do not report proposed requirements, synthetic examples, or unexecuted tests as achieved or measured.
- Every release candidate must identify the documentation revision it was reviewed against.

## Current decisions and open items

### Confirmed

- Installable desktop application; image processing and model inference stay local.
- Offline-only product behavior; no upload, cloud inference, telemetry, or synchronization in the initial scope.
- Modern CPU is the baseline; GPU is optional.
- Inferred text is a visible suggestion requiring user review.
- Stored project data is encrypted at rest; there is no cross-device sync in the initial scope.
- Test outcomes and version provenance must be persisted for every test, not only summarized for a release.
- First supported platform: Windows 11; Windows 10 Home/Pro is excluded from the support promise.
- Initial use cases: photos, screenshots, and scans containing text; English-first.
- Feasibility targets: 64-bit, 4-core CPU, 8 GB RAM; input up to 20 megapixels / 50 MB; these require validation before being published as final limits.
- Export presets target long edges of 1920, 2560, or 3840 pixels, preserving aspect ratio without cropping.
- Set numeric image-quality and runtime thresholds after the prototype baseline, but before MVP acceptance gates.
- Local encryption key storage must use a Windows DPAPI-protected key; detailed recovery behavior remains to be designed.
- Product owner approved the Phase 01 stack: .NET 10 LTS/WPF, ONNX Runtime CPU, OpenCV/OpenCvSharp, SQLite+SQLCipher Community Edition, and Windows DPAPI-protected key material.
- PP-OCRv6 small detection/recognition ONNX models are pinned Phase 03 candidates with verified file hashes. Their Hugging Face metadata declares Apache-2.0; OCR quality, realistic performance, and independent commercial-use review remain open.
- Phase 02 has a .NET solution scaffold, generated build manifests, an append-only versioned test-evidence ledger, and a verified SQLCipher native/provider build. Its foundation checks, including ciphertext/wrong-key handling and verified ledger backup, are registered in the passing base suite. Earlier attempts remain in the append-only ledger.
- Phase 03 has hash-verified PP-OCRv6 model/config files, CPU graph probes, a recognition-only baseline, and a separately versioned full-image detector/recognizer evaluation on the 190-image rights-matched HierText subset. The detector graph has dynamic spatial input; evaluation follows pinned resize/normalization and DB postprocessing. These feasibility measurements are not release gates or production-pipeline claims. The recognizer-only result still uses ground-truth word crops and bypasses detection. The CTC space mapping is verified against pinned PaddleOCR source. See [Phase 03](implementation/phase-03-feasibility-prototype.md) and [Testing and results](testing-and-results.md).
- The production application database and end-to-end image/OCR pipeline are not implemented. Earlier Phase 02 attempts remain in the append-only test ledger.

### Open before implementation

- Minimum supported Windows 11 release/build.
- Supported input formats, final maximum dimensions/bytes, and behavior when upscaling small source images.
- Minimum CPU/RAM/disk specifications and measurable quality/performance release thresholds.
- Production restoration/completion model selection, model distribution method, and independent commercial-use/license review.
- Production database schema/migrations, key recovery, and user-data backup/restore policy.
- Expanded rights-cleared real-image evaluation coverage, detector/end-to-end metrics, numeric OCR/fidelity/resource thresholds, and minimum-hardware validation.
- Retention/access defaults and optional CI archival for test evidence.

See the [Phase 00 decision record](implementation/phase-00-discovery.md) for the approved discovery choices and source for the Windows 10 lifecycle decision.

No open item may be silently decided in code: record the decision and update the impacted documents.
