# Implementation roadmap

**Document revision:** 1.8  
**Application version:** Not assigned  
**Status:** Implementation is in progress; Phases 00–02 are complete, and Phase 03 feasibility evaluation is underway

This directory organizes the work from product discovery through supported commercial release. It is a sequence of evidence-based gates, not a claim that work or testing has already occurred. Each phase document defines its objective, prerequisites, work, deliverables, and exit criteria.

## Phase sequence

| Phase | Name | Depends on | Exit outcome |
| --- | --- | --- | --- |
| [00](phase-00-discovery.md) | Product discovery and measurable requirements | None | Initial scope, platform, baseline hardware, quality/performance approach, threat model, and licensing boundaries recorded |
| [01](phase-01-architecture-and-selection.md) | Architecture and technology selection | 00 | Desktop stack, runtime, storage/encryption approach, packaging, and model candidates selected with evidence |
| [02](phase-02-engineering-foundation.md) | Engineering, versioning, and test-evidence foundation | 01 | Reproducible build skeleton, generated version manifest, migrations approach, and durable per-test result ledger proven |
| [03](phase-03-feasibility-prototype.md) | Local model and performance feasibility | 00, 01, 02 | Offline CPU-first prototype meets agreed feasibility gates on baseline hardware |
| [04](phase-04-secure-core.md) | Secure local data and processing core | 02, 03 | Safe import, job orchestration, encrypted persistence, resource bounds, and version provenance work end-to-end |
| [05](phase-05-mvp-workflow.md) | User-facing MVP workflow | 04 | Import-to-review-to-export workflow is usable, non-destructive, offline, and covered by versioned tests |
| [06](phase-06-quality-and-optimization.md) | Quality, compatibility, and resource optimization | 05 | Quality and resource gates pass across the documented hardware/image matrix |
| [07](phase-07-commercial-hardening.md) | Security, usability, and commercial hardening | 06 | Security, accessibility, licensing, recovery, upgrade, and support reviews have dispositioned evidence |
| [08](phase-08-release-and-operations.md) | Release and ongoing operations | 07 | Signed release package and complete versioned evidence/doc set are published; maintenance process is active |

Phase 03 may run as a bounded experiment after Phase 02 while implementation planning continues, but it cannot approve a production model or skip Phase 04's security and persistence gates.

## Cross-phase rules

1. **Do not skip gates.** A phase advances only after its exit criteria are reviewed and recorded. A blocked or waived criterion requires a documented owner, rationale, risk, compensating control, and approval.
2. **Version everything.** Follow [Versioning](../versioning.md). No build, model benchmark, pipeline output, schema, test result, or release evidence may be detached from its exact version identifiers.
3. **Record every test result.** Follow [Testing and results](../testing-and-results.md). Persist one immutable outcome per selected test case, including skipped, blocked, and not-run outcomes with reasons. Reruns append; they never overwrite.
4. **Update documentation with implementation.** Update requirements, architecture, security, testing, versioning, and phase deliverables as affected in the same change. The release identifies the reviewed document-set revision.
5. **Protect user data.** Use synthetic or rights-cleared fixtures for shared testing. Never place user images, raw OCR, secrets, or keys in logs or test artifacts.
6. **Keep evidence honest.** Label planned, not run, passed, failed, and waived separately. Do not invent benchmark values or claim original-text recovery when pixels are missing.
7. **Preserve provenance.** Keep app/build/source, dependency lock, model hash/version, pipeline/configuration, schema, test suite/case, dataset, and environment identities with applicable records.

## Definition of done for any phase

- Phase scope and decisions are reflected in the relevant documentation.
- Deliverables exist and are reviewable; unresolved decisions are explicitly listed.
- Required tests have a durable per-case result record with complete applicable versions.
- Failures and skips have owners or explicit risk dispositions; no required acceptance gate is silently bypassed.
- The phase exit decision and supporting evidence are linked from the project's release/decision record.

## Current status

Phase 00 discovery choices are recorded in [phase-00-discovery.md](phase-00-discovery.md) and summarized in its [decision record](phase-00-decisions.md). Phase 01 is complete: the owner-approved stack and version-pinned OCR candidates are in its [technology decision record](phase-01-architecture-decision.md). Phase 02 is complete: the versioned build, append-only test-evidence ledger, SQLCipher provider smoke test, and verified metadata-ledger backup passed their foundation gates. Phase 03 is active: pinned detector/recognizer graphs, recognition-only metrics, and a separately versioned full-image detector/recognizer evaluation use the rights-matched HierText subset. Restoration/completion candidates, image-condition analysis, controlled resource benchmarks, and approved quality/resource gates remain outstanding. Phase 04 is not started.
