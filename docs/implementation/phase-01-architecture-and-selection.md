# Phase 01 — Architecture and technology selection

**Document revision:** 1.3  
**Status:** Complete — owner-approved stack and version-pinned OCR candidates recorded  
**Prerequisites:** Phase 00  
**Detailed design:** [System architecture](../architecture.md), [security and privacy](../security-and-privacy.md), [versioning](../versioning.md)

## Objective

Select an implementable desktop architecture and model strategy using explicit evidence and constraints, without prematurely binding the product to an unverified stack.

See the [Phase 01 technology decision record](phase-01-architecture-decision.md).

## Work

- Compare desktop frameworks, languages, packaging options, image libraries, local inference runtimes, and database options against supported OS and CPU-only requirements.
- Select versioned candidates for text-region detection and recognition; defer model accuracy, cold-start, RAM, CPU latency, and text-restoration benchmarks to Phase 03.
- Review declared source/model licenses and record immutable model repository revisions; independently review redistribution terms before release.
- Decide local key management, authenticated-at-rest encryption layout, temp-file handling, database encryption strategy, backup/recovery behavior, and migration policy.
- Define component interfaces, job lifecycle/cancellation, failure boundaries, model integrity checks, export provenance, and optional GPU fallback rules.
- Define how the test-result ledger is initialized and archived while keeping normal application operation offline.
- Record architecture decision records with alternatives, evidence, versioned benchmark references, and consequences.

## Deliverables

- Approved architecture and data-flow diagrams or equivalent written component map.
- Technology/model decision records and license inventory.
- Compatibility and dependency support policy.
- Threat-model updates and test-ledger storage decision.
- Prototype acceptance criteria tied to Phase 00 requirements.

## Exit gate

The product owner approved the stack on 2026-12-29. A documented implementation path exists for offline CPU inference, encrypted local persistence, versioned test evidence, and Windows 11 packaging. Exact OCR model candidates and their declared licenses are pinned in the decision record. Prototype compatibility, native builds, numerical quality/performance, restoration model selection, and independent license review remain gates in Phases 02, 03, and pre-release; the candidates are not represented as production-validated.

## Follow-up verification assigned to later phases

- **Phase 02:** build SQLCipher Community Edition from pinned source and prove `SQLitePCLRaw.provider.sqlcipher` integration/native packaging; capture licenses and notices.
- **Phase 02:** resolve exact Windows 11 minimum build, installer/update format, supported dependency versions, and package inventory.
- **Phase 03:** obtain the pinned OCR candidates, capture file SHA-256 values, validate CPU ONNX runtime behavior, and benchmark on the rights-cleared corpus.
- **Phase 03:** evaluate and license any image-restoration and suggestion-generation candidates; do not infer suitability from OCR model results.
- **Before release:** complete legal review of redistributed code, weights, data, and notices.
