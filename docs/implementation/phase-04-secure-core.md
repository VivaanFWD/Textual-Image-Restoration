# Phase 04 — Secure local data and processing core

**Status:** Not started  
**Prerequisites:** Phases 02 and 03  
**Detailed design:** [Architecture](../architecture.md), [security and privacy](../security-and-privacy.md)

## Objective

Implement safe, version-aware local primitives before completing the user workflow.

## Work

- Add supported-format import with strict input, metadata, size, dimension, disk, and processing limits.
- Implement job state, progress, cancellation, bounded concurrency, error reporting, and crash-safe temporary/output handling.
- Add encrypted persistence and key lifecycle behavior using reviewed platform/library primitives; never implement custom cryptography.
- Add versioned project/asset/job/region storage, migration, deletion, and encrypted backup/restore foundations.
- Verify model manifest/hash and runtime compatibility before loading.
- Ensure output and job records capture applicable application, build, schema, model, runtime, pipeline, and configuration versions.
- Add network-isolation checks and sensitive-data redaction tests.

## Deliverables

- Import/validation and bounded job-processing services.
- Encrypted local storage, key-handling UX, and migration implementation.
- Version-provenance-aware job and asset records.
- Threat-model and data-flow updates.
- Security, malformed-file, resource-limit, and recovery test results in the ledger.

## Exit gate

Untrusted inputs fail safely; no test reveals image/text/key leakage; encryption, wrong-key behavior, deletion, crash recovery, migration, backup, and restore match documented behavior. Required cases pass or have an approved, recorded risk disposition before the UI depends on these services.
