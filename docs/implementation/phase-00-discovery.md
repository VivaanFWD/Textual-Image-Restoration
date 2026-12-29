# Phase 00 — Product discovery and measurable requirements

**Document revision:** 1.1  
**Status:** Complete — discovery choices recorded; implementation not started  
**Prerequisites:** None  
**Decision log:** [Phase 00 decisions](phase-00-decisions.md)  
**Detailed decisions:** Update [requirements](../requirements.md), [security and privacy](../security-and-privacy.md), and [documentation index](../README.md)

## Recorded decisions

Confirmed by the product owner on 2026-12-29:

| Topic | Approved initial scope | Constraint or follow-up |
| --- | --- | --- |
| Operating system | Windows 11 only | Minimum Windows 11 release/build must be selected and tested in Phase 01/06. |
| Image use cases | Photos, screenshots, and scans containing text | Supported file formats and decoder limits are selected in Phase 01. |
| Text languages | English-first | Additional languages require dataset and quality validation before support is claimed. |
| CPU/RAM target | 64-bit, 4-core CPU, 8 GB RAM | Feasibility target only until measured on representative hardware. |
| Input limit | 20 megapixels / 50 MB per image | Provisional; validate memory, latency, and decoder safety before publishing as a hard cap. |
| Export sizing | Long edge 1920 / 2560 / 3840 pixels; preserve aspect ratio | No silent crop/stretch. File formats and enlargement behavior remain open. |
| Quality/performance thresholds | Measure prototype baseline first | Approve numeric thresholds before MVP acceptance gates; do not treat an unmeasured target as passed. |
| Encryption key handling | OS-protected local key storage | Select Windows mechanism, recovery, backup, and rotation design in Phase 01. |
| Network/sync | Offline-only; no cloud or device sync in initial release | Any later change requires a threat-model and requirements revision. |
| Suggestions | User-reviewable suggestions only | Never silently replace recognized text or claim certainty for absent pixels. |

### Windows lifecycle decision

Windows 10 Home/Pro is excluded from the initial supported platform matrix. Microsoft lists its end of support as October 14, 2025. Source: [Windows 10 Home and Pro lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro). Windows 11 is the initial target; this is not yet a claim that a particular Windows 11 build has been tested.

## Objective

Turn the product idea into a testable, legally distributable, and supportable scope before selecting implementation technology.

## Work

- Identify target users, primary image/text use cases, failure tolerance, and supported script/language needs.
- Choose initial operating systems and minimum OS versions; define CPU architecture, minimum RAM/disk, and supported maximum input dimensions/bytes.
- Define accepted image formats, color/orientation handling, exact HD/2K/4K presets, resizing/aspect-ratio behavior, and original-size export.
- Define human-review behavior, how confidence and inferred content are shown, and what happens to unaccepted suggestions.
- Gather a rights-cleared sample corpus covering blur, compression, low resolution, partial occlusion, missing text pixels, language/script variety, and negative cases.
- Create evaluation protocol and choose measurable OCR, false-completion, legibility, image-fidelity, human-acceptance, latency, peak-memory, and disk-use gates. Record baseline values as unknown until measured.
- Define retention, deletion, key recovery, encrypted backup, threat model, diagnostic behavior, accessibility goals, and commercial distribution requirements.
- Inventory candidate model/data/dependency licenses and restrictions, including redistribution and commercial use.

## Deliverables

- Requirements and traceability matrix with stable requirement IDs.
- Supported-platform and hardware target draft.
- Versioned evaluation dataset inventory, data rights, test protocol, and candidate thresholds.
- Threat model and privacy/data-lifecycle decisions.
- Decision log with unresolved items and owners.
- Approved discovery choices in this phase document, with remaining open items below.

## Exit gate

Product owner approved the initial scope, Windows 11 platform target, hardware/input feasibility targets, export sizing policy, privacy boundary, and threshold-setting approach on 2026-12-29. Detailed file formats, supported Windows 11 build, and small-image enlargement behavior are intentionally assigned to Phase 01. Numeric model-quality and performance gates are explicitly deferred until the Phase 03 prototype baseline and must be approved before MVP acceptance gates.

No software or model experiment/test was executed in Phase 00, so there are no test outcomes to record and none are represented as passing. Phase 02 must provide the durable test ledger before prototype test runs; all later executed cases must use it. No model or performance value is represented as measured without evidence.

## Remaining decisions

- Minimum Windows 11 release/build and update policy.
- Supported input file formats and decoder choices.
- Exact export formats and behavior when the source image is smaller than the selected long-edge preset.
- Evaluation corpus composition and numerical quality/performance thresholds, set after prototype measurements and before MVP gate approval.
- Concrete Windows key-protection API, recovery, rotation, encrypted backup, retention, and deletion policy.
- Candidate models, runtimes, dependency/model licenses, and package distribution.

These are assigned to Phase 01 or Phase 03 and do not invalidate the recorded Phase 00 scope.
