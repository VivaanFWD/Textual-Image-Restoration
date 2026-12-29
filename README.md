# Textual Image Restoration

An offline-first desktop application for enhancing images that contain text, recognizing visible text, and presenting uncertain completions as suggestions for a person to review.

> **Project status:** Phases 00–02 are complete and Phase 03 is in progress. The .NET 10/WPF app remains an engineering scaffold. Phase 03 includes synthetic ONNX graph probes and test-only recognition-only and full-image detector/recognizer evaluations; the product pipeline, restoration, and text completion are not implemented.

## Product principles

- Process images locally and work without a network connection.
- Preserve the original image; never silently replace it.
- Distinguish machine-recognized text from inferred or user-edited text.
- Present uncertain completions for review; do not claim that missing pixels can be restored to the guaranteed original wording.
- Keep CPU-only use as the baseline and make hardware limits explicit.
- Store and use application, model, pipeline, data-schema, and test-result versions so a result can be traced to the exact components that produced it.
- Document design decisions, supported behavior, limitations, and verification evidence. Do not mark undocumented behavior as released.

## Documentation

- [Documentation index](docs/README.md)
- [Implementation roadmap](docs/implementation/README.md)
- [Product requirements](docs/requirements.md)
- [System architecture and data design](docs/architecture.md)
- [Security and privacy](docs/security-and-privacy.md)
- [Testing and result records](docs/testing-and-results.md)
- [Versioning and provenance](docs/versioning.md)

Product requirements describe planned capabilities; only the engineering scaffold and its foundation tests are implemented. Update the relevant docs with every corresponding design or behavior change, and record verification outcomes as specified in the testing document.

## Engineering foundation

- Build the solution with `dotnet build TextualImage.sln --no-restore` after restore.
- Build the pinned SQLCipher/OpenSSL native dependencies with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\eng\Build-SqlCipher.ps1 -VcpkgExecutable 'C:\path\to\vcpkg.exe'`.
- Run the versioned tests and append their outcomes with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1`. Set `$env:VCPKG_EXE` if the test script needs to build SQLCipher automatically.
- Download/hash-verify the pinned Phase 03 OCR candidates with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\eng\Download-Phase03Models.ps1`, then record their CPU graph probes with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1 -Phase03`. Downloading requires network access; the probes and intended product processing are local.
- Run the real-image recognizer baseline with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1 -Phase03RealImages` after acquiring the documented local corpus subset. It evaluates only licensed, ground-truth word crops, bypasses detection, and stores aggregate metrics without OCR text.
- Run the full-image detector/recognizer evaluation with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test.ps1 -Phase03EndToEnd` after acquiring the same documented local corpus subset. It records aggregate line detection and recognition metrics; it is an evaluation harness, not a product workflow.
- The generated build manifest and test results record application/build/dependency/document provenance. Test evidence is stored locally in the gitignored `artifacts\` directory; retain its history.
- The SQLCipher provider smoke test passed, but the test-evidence ledger remains plain SQLite for non-sensitive test metadata only. The production application database is not implemented; do not store user data in this scaffold.
- Phase 03 synthetic graph timings are not per-image OCR performance. The recognition-only test uses ground-truth crops and bypasses detection; a separate full-image evaluation measures detector-plus-recognizer behavior on a limited 190-image rights-matched subset. Both are feasibility evidence, not product-quality claims. See [Phase 03 feasibility](docs/implementation/phase-03-feasibility-prototype.md).
- Create a verified ledger backup with `dotnet run --project .\tools\TextualImage.TestEvidence\TextualImage.TestEvidence.csproj -- backup --ledger .\artifacts\test-evidence.sqlite --destination .\artifacts\test-evidence-backups\snapshot.sqlite`.
