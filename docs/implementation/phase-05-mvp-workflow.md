# Phase 05 — User-facing MVP workflow

**Status:** Not started  
**Prerequisites:** Phase 04  
**Requirements:** [Product requirements](../requirements.md)

## Objective

Deliver the first complete, non-destructive offline user workflow using the validated local pipeline.

## Work

- Implement import, preview, progress/cancel, error states, and side-by-side or equivalent source/result comparison.
- Integrate text-region detection, enhancement, OCR, and suggestions behind replaceable model interfaces.
- Display recognized, inferred, and user-edited text with distinct provenance and confidence context.
- Allow users to edit, accept, or reject candidates; require an explicit action to promote an inference.
- Implement original-size and approved HD/2K/4K exports with documented aspect-ratio handling.
- Preserve source images; write output and provenance manifest atomically.
- Expose app/model/pipeline versions in an accessible About/diagnostics view without exposing sensitive data.
- Link each workflow requirement to stable tests and retain individual results with full version metadata.

## Deliverables

- Usable end-to-end MVP on the selected OS/platform.
- User documentation for the implemented workflow, limitations, supported inputs, and export behavior.
- Requirement-to-test traceability and versioned test report.
- Known-issues list with severity, owner, and disposition.

## Exit gate

The full workflow works offline on the minimum hardware, preserves originals, clearly distinguishes inference, exports without silent cropping/stretching, and records provenance. No critical-path required test is unrecorded; unresolved failures block progression or receive an explicit approved risk disposition.
