# Phase 01 — Technology decision record

**Document revision:** 1.2  
**Decision date:** 2026-12-29  
**Status:** Owner-approved architecture selection; implementation checks assigned to later phases  
**Related phase:** [Phase 01 — Architecture and technology selection](phase-01-architecture-and-selection.md)

## Approved architecture

The product owner approved the following architecture on 2026-12-29. Implementation and compatibility checks remain assigned to later phases:

| Area | Recommendation | Evidence and consequence |
| --- | --- | --- |
| Desktop UI/application | C# with .NET 10 LTS and WPF | WPF is a Windows-only .NET UI, matching the Windows 11-only launch scope. Microsoft lists .NET 10 as LTS, supported through November 14, 2028 as of this decision date. |
| Inference | ONNX Runtime CPU package for .NET | Official C# setup supports .NET inference sessions. CPU-only is the required path; optional acceleration stays behind the runtime adapter. Model compatibility and package size still need testing. |
| Image processing | OpenCV 4.5+ with OpenCvSharp | OpenCV 4.5+ is Apache-2.0; the OpenCvSharp wrapper repository also publishes Apache-2.0. Pin and audit exact package/native runtime versions and verify Windows packaging. |
| Metadata database | SQLite with SQLCipher Community Edition via `SQLitePCLRaw.provider.sqlcipher` | SQLite source is public domain, but plain SQLite does not encrypt data. SQLCipher Community Edition is BSD-style and permits redistribution subject to retaining/reproducing required notices. SQLitePCLRaw documents a SQLCipher provider; its v3 docs say prebuilt encrypted builds are not distributed at no cost. Phase 02 must prove a reproducible native build from pinned source or revise the choice. |
| Key protection | Random per-install data key protected using Windows DPAPI `CurrentUser` scope | .NET documents the `ProtectedData` API for protecting/unprotecting data. The key must not be stored in app settings or logs. Validate behavior across account/profile changes, backup, restore, and key loss. |
| Image/output storage | Separate app-managed files, encrypted with authenticated encryption; opaque paths | Keeps large binary data out of SQLite. File format, chunking, nonce rules, crash safety, and deletion must be designed and security-tested; do not invent cryptographic primitives. |
| OCR candidates | `PaddlePaddle/PP-OCRv6_small_det_onnx` + `PaddlePaddle/PP-OCRv6_small_rec_onnx` | Hugging Face model metadata declares Apache-2.0, English/Chinese, and ONNX. Exact upstream revisions are recorded below. These are Phase 03 feasibility candidates, not accuracy-approved production models. |
| Restoration strategy | Classical OpenCV preprocessing baseline plus a separately evaluated learned restoration candidate | Super-resolution can invent or alter strokes. No learned restoration weights are approved until Phase 03 evaluates text fidelity and false changes. |
| Completion strategy | Candidate text suggestions remain a separate, user-reviewed feature | No automatic acceptance or claim of recovering text that is absent from the source pixels. Select a candidate generator only after language, license, privacy, and quality evaluation. |
| Packaging | Windows-signed installer, exact format selected after framework prototype | Signing identity, installer/update channel, native dependency inclusion, offline first-run, and update behavior require separate release decisions. |

## Decision rationale

- A Windows-native UI matches the approved initial operating-system boundary rather than adding cross-platform packaging and support obligations.
- A maintained .NET LTS runtime is preferable to an unsupported runtime or an STS runtime for a commercial desktop release.
- ONNX Runtime creates a local inference boundary without tying the application UI to one model framework. The CPU backend remains mandatory.
- Encrypting the database and separate files addresses stored OCR text/metadata and image assets; DPAPI protects the data key for the current Windows user. Encryption does not protect a running process or a compromised user account.
- OCR candidate model-card metadata declares Apache-2.0, but weights remain candidates until exact files, hashes, notices, runtime compatibility, resource use, and measured text quality are verified.

## Follow-up verification

1. **Phase 02:** prove SQLCipher Community Edition source build, `SQLitePCLRaw.provider.sqlcipher` integration, Windows native packaging, and required attribution. SQLitePCLRaw's [v3 release notes](https://raw.githubusercontent.com/ericsink/SQLitePCL.raw/main/v3.md) say no-cost encrypted SQLite builds are no longer distributed by that project; purchasing a vendor build is an alternative, not assumed.
2. **Phase 02:** pin supported Windows 11 build, .NET/package versions, OpenCV/OpenCvSharp native assets, installer/update approach, and exact dependency lock.
3. **Phase 03:** run pinned OCR ONNX candidates on CPU; record model file SHA-256, runtime/pipeline versions, hardware, dataset, and every test result.
4. **Phase 03:** evaluate restoration and completion candidates for text fidelity, uncertainty calibration, false completions, memory, and runtime; do not approve them based on general image quality alone.
5. **Before release:** complete independent legal/license review for every redistributed dependency, model file, dataset, and notice; evaluate key recovery, backup, deletion, and threat-model limitations.

The product owner approved this architecture selection on 2026-12-29. No prototype, model, packaging, security, or performance tests were run for Phase 01.

## Pinned OCR candidate repositories

| Model component | Repository | Upstream revision | Declared license | Model-card evidence |
| --- | --- | --- | --- | --- |
| Small text detector, ONNX | `PaddlePaddle/PP-OCRv6_small_det_onnx` | `28fe5895c24fd108c19eb3e8479f4ab385fbfc62` | Apache-2.0 | [Model card](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_det_onnx); API metadata reports `license: apache-2.0`, language `en`, `zh`, and ONNX. |
| Small text recognizer, ONNX | `PaddlePaddle/PP-OCRv6_small_rec_onnx` | `b8f84f0b80c529de40b4fbb3544b84fa7233a513` | Apache-2.0 | [Model card](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_rec_onnx); API metadata reports `license: apache-2.0`, language `en`, `zh`, and ONNX. |

These are immutable repository revisions, not computed file hashes. Phase 03 must capture SHA-256 for each downloaded model/config file and use those hashes in the application manifest and test records. The model-card declarations are evidence for candidate selection, not a substitute for commercial counsel or a final redistribution review.

## Evidence sources reviewed

All sources accessed on 2026-12-29. Upstream claims are not independent performance validation.

- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) — .NET 10 LTS status and support dates.
- [WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) — WPF is Windows-only and part of .NET.
- [ONNX Runtime C# guide](https://onnxruntime.ai/docs/get-started/with-csharp.html) — supported .NET inference API and session usage.
- [ProtectedData API](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata?view=windowsdesktop-10.0) — .NET data protection API.
- [SQLite copyright](https://www.sqlite.org/copyright.html) — SQLite source is public domain.
- [SQLCipher licensing](https://www.zetetic.net/sqlcipher/license/) and [Community Edition license](https://www.zetetic.net/sqlcipher/license/SQLCIPHER_COMMUNITY_EDITION_LICENSE.txt) — BSD-style redistribution conditions and notice obligations.
- [SQLitePCLRaw README](https://raw.githubusercontent.com/ericsink/SQLitePCL.raw/main/README.md) and [v3 release notes](https://raw.githubusercontent.com/ericsink/SQLitePCL.raw/main/v3.md) — SQLCipher provider support and encrypted native build availability caveat.
- [OpenCV license](https://opencv.org/license/) — OpenCV 4.5+ Apache 2.0.
- [OpenCvSharp license](https://raw.githubusercontent.com/shimat/opencvsharp/main/LICENSE) — upstream wrapper license.
- [PaddleOCR repository](https://github.com/PaddlePaddle/PaddleOCR) — model-family overview; its source license does not itself license every model weight.
- [PP-OCRv6 small detector model card](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_det_onnx) and [recognizer model card](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_rec_onnx) — upstream model metadata and immutable revisions listed above.

No product benchmark or application test was run for this recommendation. Record future compatibility, security, and model evaluation outcomes in the versioned test ledger; do not treat this document as passed test evidence.
