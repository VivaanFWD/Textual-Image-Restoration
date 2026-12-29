# Security and privacy

**Document revision:** 1.2  
**Application version:** 0.1.0 (engineering scaffold)  
**Status:** Proposed threat model; production encryption and formal review are not implemented

## Security goals

- Keep imported images, recognized text, suggestions, models, and keys on the user's device.
- Prevent malformed media or model files from escaping resource limits or executing as code.
- Protect persisted data from offline access to copied files, subject to the stated endpoint and key-management limits.
- Prevent sensitive content from leaking through logs, crash reports, test evidence, or version metadata.

## Threats and mitigations

| Threat | Required mitigation |
| --- | --- |
| Malformed image/metadata exploits a decoder | Maintained decoding libraries; supported-format allowlist; size, dimension, decompression, and processing limits; fuzz/security testing; isolate parsing where supported. |
| Resource-exhaustion image | Preflight limits; bounded concurrency and buffers; tile/fallback path; cancellation; disk/memory checks; explicit errors. |
| Tampered or incompatible model | Signed/verified manifest where distribution supports it; pinned version and content hash; compatibility checks; fail closed with an actionable error. |
| Unintended network egress | Offline operation by default; no image-path network code; test with network disabled and monitor egress during verification. |
| Copied local database/assets | Authenticated encryption at rest using reviewed platform/library primitives and OS-protected or user-held key material. |
| Lost key or corrupted encrypted data | Clearly document recovery limits; test wrong-key, key loss, rotation, backup, restore, and interrupted-write behavior. |
| Sensitive logs/test records | Do not record image bytes, raw paths, OCR text, passphrases, keys, or user names; use opaque IDs, redaction, and reviewed summaries. |
| Inferred text mistaken as true | Separate provenance and confidence in storage and UI; explicit user acceptance; test false-completion behavior. |

## Encryption and the E2E distinction

The initial product has no network service or device synchronization. Therefore network end-to-end encryption is not part of the offline workflow; the relevant control is **local authenticated encryption at rest**. Do not describe local encryption as end-to-end encryption.

The approved design is a random data-encryption key protected using Windows DPAPI `CurrentUser` scope on the initial Windows 11 target. Verify its threat model and behavior across account/profile changes, backup, restore, and key loss before implementation. Use established, maintained cryptographic libraries and platform key storage. Define key derivation, nonce management, authenticated file/database format, key rotation, backup, and recovery policy during implementation design. Never implement custom cryptographic primitives. A lost or unavailable key may make data unrecoverable; communicate that consequence before enabling encryption.

Encryption at rest cannot protect plaintext while the application is open from malware, a compromised OS, or another process running with equivalent user privileges. Document this endpoint limitation.

## Data handling

- Keep projects and test data local. The product must not send image content, OCR text, metadata, keys, or model outputs off-device.
- Keep sensitive transient plaintext short-lived; clean it on completion, cancellation, and safe crash recovery.
- Provide explicit user-controlled deletion behavior and disclose what remains in backups or filesystem snapshots.
- Make diagnostics local by default. Any user-initiated export must be reviewable and redact sensitive fields.
- Use rights-cleared, versioned evaluation data; do not include user images in shared regression corpora without explicit consent and appropriate rights.

## Secure development and release

- Pin and inventory dependencies and model assets; scan for vulnerabilities and license constraints.
- Sign and verify installers, updates, and model manifests when those distribution paths exist.
- Apply least privilege and avoid executing commands, scripts, or model-supplied content from imported files.
- Maintain security contact, vulnerability intake, triage, patch, and supported-version policies before commercial release.
- Record threat-model review and security test outcomes with app/build, test, database, model, and pipeline versions in the durable ledger.
- Do not claim security certification or complete protection without evidence and a scoped review.
