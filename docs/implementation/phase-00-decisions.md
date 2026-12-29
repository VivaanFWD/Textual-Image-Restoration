# Phase 00 — Decision record

**Document revision:** 1.0  
**Decision date:** 2026-12-29  
**Status:** Approved discovery scope; subject to evidence-based revision

This is the concise decision log for [Phase 00](phase-00-discovery.md). It records product-owner selections; it does not claim implementation or validation.

| ID | Decision | Selection | Rationale / evidence | Follow-up |
| --- | --- | --- | --- | --- |
| D-0001 | First supported platform | Windows 11 only | Product owner selected Windows-first; Windows 10 Home/Pro support ended October 14, 2025 per [Microsoft lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro). | Set minimum Windows 11 release/build and test it. |
| D-0002 | Initial image use cases | Photos, screenshots, and scans containing text | Product owner selected all image types with text. | Select supported formats, safety limits, and test corpus. |
| D-0003 | Initial language scope | English-first | Product owner selected English-first. | Version and license the evaluation corpus; validate any later languages separately. |
| D-0004 | CPU/RAM feasibility target | 64-bit, 4-core CPU, 8 GB RAM | Product owner chose this as the starting target. | Benchmark before publishing minimum requirements. |
| D-0005 | Input feasibility target | 20 megapixels / 50 MB per image | Product owner chose the lower initial option. | Validate peak memory, latency, and decoder limits. |
| D-0006 | Export dimensions | Long edge 1920 / 2560 / 3840 px; preserve aspect ratio | Product owner chose aspect-preserving long-edge presets. | Decide supported file formats and small-image enlargement behavior. |
| D-0007 | Quality/performance gates | Establish after prototype measurements | Product owner chose baseline-first to avoid invented targets. | Approve numeric gates before MVP acceptance. |
| D-0008 | Encryption key handling | OS-protected local key storage | Product owner chose OS-protected storage; no sync is in scope. | Select and threat-model the Windows mechanism, backup, recovery, and rotation. |

No experiment or application test was run to make these product-scope decisions. Record future benchmark/test outcomes separately in the versioned test ledger; never convert a decision into a measured result.
