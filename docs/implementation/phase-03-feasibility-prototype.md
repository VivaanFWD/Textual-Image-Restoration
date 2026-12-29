# Phase 03 — Local model and performance feasibility

**Document revision:** 1.3
**Status:** In progress — pinned CPU graph probes, recognizer-only baseline, and exploratory full-image detector/recognizer evaluation are recorded
**Prerequisites:** Phases 00, 01, and 02

## Objective

Prove that a candidate local pipeline can meet agreed quality and resource gates on the minimum supported CPU before full product integration.

## Work

- Build a bounded prototype that loads approved local models and processes rights-cleared images with network access disabled.
- Compare OCR and enhancement combinations; measure the separately attributable effects of preprocessing, OCR, and candidate suggestions.
- Evaluate accuracy by image condition and script; track false completion separately from visible OCR recognition.
- Benchmark cold/warm startup, per-image latency, peak resident memory, CPU utilization, model disk footprint, temporary disk use, and output dimensions.
- Exercise worst-case allowed dimensions, malformed inputs, cancellation, out-of-memory/resource-limit behavior, and CPU-only operation.
- Re-test GPU acceleration only as an optional path; compare behavior and never make it a correctness prerequisite.
- Persist every run and case result with app/build, dependency, model hash/version, pipeline/config, dataset, runtime, and hardware provenance.

## Deliverables

- Reproducible prototype and pinned model/runtime candidate.
- Versioned results and quality/performance report by image condition and hardware.
- Documented limitations, failure cases, and model license evidence.
- Recommendation to proceed, revise targets, choose another candidate, or stop.

## Exit gate

The prototype meets the Phase 00 thresholds on baseline hardware or receives an explicit scope/threshold revision before product implementation proceeds. Inferred candidates remain visibly separate and are evaluated for harmful false confidence. Results are durable and repeatable from pinned inputs/configurations; no unmeasured claim is used to pass the gate.

## Current feasibility evidence

The pinned PP-OCRv6 small detector and recognizer ONNX files and their inference configuration files are downloaded from immutable Hugging Face revisions and SHA-256 verified. The model metadata declares Apache-2.0; this is candidate provenance, not an independent legal or redistribution approval. Files are stored outside source control under `artifacts\models\phase03`; rerun `eng\Download-Phase03Models.ps1` to verify or obtain them.

The Phase 03 test suite uses ONNX Runtime CPU 1.32.0 with bounded 4-thread intra-op execution. Both graphs loaded, accepted their configured NCHW inputs, returned finite output tensors, and completed cold plus repeated warm inference. The test records model revisions/hashes, runtime, Windows/CPU/RAM environment, and load/inference timing in the append-only evidence ledger and linked TRX output. These probes use zero-filled tensors, so their timings are graph-execution measurements only—not per-image OCR latency, a quality result, or a release benchmark.

The graph probe was run on Windows 11 build 26300 with a 12th Gen Intel Core i5-12500H and approximately 8.2 GB RAM. This is not a controlled minimum 4-core device test.

### Rights audit and recognition-only baseline

The public HierText test annotations are pinned by commit `70b6620b2b112597d8219e11eee9773a1403827c` and SHA-256 `8a8f6cb6dd706b457b822634e9f19b7f51cc9813729d57401a3bb6ea45abd438`. HierText publishes its annotations under CC BY-SA 4.0 and sources its image pixels from Open Images. Per-image metadata from the official Open Images 2018_04 train, validation, and test CSVs matched 190 of 1,634 HierText test image IDs; all matched image rows declare CC BY 2.0. The remaining 1,444 images have unresolved per-image source metadata and are excluded. This is a conservative evaluation subset, not a complete rights clearance or legal opinion.

The selected IDs, author/source attribution, image SHA-256 values, source metadata hashes, and subset content hash are recorded in the ignored local artifact `artifacts\datasets\hiertext-test-2024\selected-subset.json`; the expected subset and annotation identities are pinned in `eng\phase03-datasets.json`. The official 537,066,598-byte HierText test archive was acquired only to extract these 190 images, then the full archive was removed. Dataset images and annotations remain local, are not packaged or redistributed, and are not written into the test ledger or TRX. The Phase 03 acquisition used network access; evaluation itself is local.

`scripts\Test.ps1 -Phase03RealImages` runs the pinned recognizer on legible HierText ground-truth word crops, with the detector bypassed. It uses the pinned PP-OCRv6 `inference.yml` character dictionary and the fixed 48x320 BGR/normalization preprocessing. The recorded scope is recognition-only: aggregate word exact-match rate, character error rate, CPU inference latency, process working set, and separate printed/handwritten summaries. It does not emit predicted or reference OCR strings. This result cannot be presented as end-to-end OCR accuracy or detector quality.

The corrected recognition-only run (`401f1e7174d8479f8ac96f7f8c878f9e`, TRX `13e61381d9c54cbda60ea9c654ef0631.trx`, evaluation version 0.2.0) evaluated 17,143 word crops across all 190 selected images. Word exact-match rate was 70.27% and character error rate was 12.80%; printed crops were 72.04% / 12.01%, and handwritten crops were 49.78% / 22.68%. The 29 outputs previously marked U+FFFD are now correctly decoded as spaces; the rounded text-quality metrics are unchanged. Median and P95 inference latency were 42.24 ms and 51.42 ms per crop; process peak working set was 661,663,744 bytes. The run took 12 minutes 17 seconds on Windows 11 build 26300, a 12th Gen Intel Core i5-12500H, 8.19 GB RAM, .NET 10.0.16, and ONNX Runtime 1.32.0 CPU. These measurements are a single uncontrolled prototype run, not release thresholds or a controlled minimum-device benchmark. The original provisional run and earlier passing runs remain in the append-only ledger.

The recognition graph exposes 18,710 output classes while its pinned inference YAML lists 18,708 characters. The output mapping is now verified against PaddleOCR's PP-OCRv6 small-recognizer training config at commit `b03f46425e8ff4442b268ce449e3eef758146cd4`, which sets `use_space_char: true`; PaddleOCR's CTC decoder prepends blank at class 0 and appends the enabled space after the dictionary. Therefore, dictionary indices 1–18,708 map to the listed characters, and class 18,709 maps to space. The pinned source references and indices are versioned in `eng\phase03-models.json`; the unit and real-image evaluation tests assert this mapping. The initial result below predates that correction and remains historical/provisional; the new versioned rerun supersedes it for mapped recognition metrics. The historical failed attempts to validate the input/output shape remain in the append-only ledger.

Mapping evidence is the pinned [PP-OCRv6 small-recognizer training configuration](https://github.com/PaddlePaddle/PaddleOCR/blob/b03f46425e8ff4442b268ce449e3eef758146cd4/configs/rec/PP-OCRv6/PP-OCRv6_small_rec.yml) and [PaddleOCR CTC decoder](https://github.com/PaddlePaddle/PaddleOCR/blob/fa30849b01ef78073c775cccb6c29bb43415cf3e/ppocr/postprocess/rec_postprocess.py). The exported ONNX repository's inference YAML omits `use_space_char`, which caused the earlier ambiguity.

### Full-image detector and recognizer evaluation

`scripts\Test.ps1 -Phase03EndToEnd` runs the pinned detector and recognizer over every selected source image, without ground-truth crops. The detector ONNX graph has dynamic spatial input dimensions; `1x3x736x736` is the recorded synthetic probe shape, not a fixed graph constraint. The real-image path follows the pinned `DetResizeForTest` defaults: resize the short side to at least 736, cap the long side at 4,000, round both dimensions to multiples of 32, then apply the configured BGR normalization. The exact upstream configuration and resize-source revisions are recorded in `eng\phase03-models.json`.

The DB postprocessor uses the pinned PP-OCRv6 thresholds (`thresh=0.2`, `box_thresh=0.45`, `max_candidates=3000`, `unclip_ratio=1.4`) with quadrilateral output. Ground-truth text lines and detections are matched one-to-one at polygon IoU 0.5. Illegible/empty ground-truth regions are ignored for false-positive counts. End-to-end line exact match and character error use every eligible ground-truth line; a missed detection contributes an empty prediction (all its characters are deletions). A separate exact-match rate is reported for matched lines only. The test records aggregate counts/metrics and latency/resource data, never OCR strings or image payloads. These are exploratory measurements, not owner-approved gates.

The corrected full-image run `2354d9cadee54123a7c5c40833d8f29b` (suite `TextualImage.Phase03EndToEnd` 0.1.0; TRX `artifacts\trx\2cc57c4423c244419301f6cfc00ca88b.trx`) passed on the 190-image subset. Among 8,238 eligible ground-truth lines, it recorded 4,691 true positives, 2,127 false positives, and 3,547 false negatives (267 detections overlapped ignored regions). Detection precision was 68.80%, recall 56.94%, and F1 62.31%. End-to-end line exact match was 32.13%; matched-line exact match was 56.43%; end-to-end CER was 45.46%. This result is limited to this corpus, pinned model/configuration, and matching protocol; it is not an approved quality threshold or a product capability claim.

Per-image detection latency was 882 ms median / 1,076 ms P95; recognition latency per detected crop was 43.67 ms / 56.94 ms; total pipeline latency per image was 2,351 ms / 5,089 ms. Process working set was 1,069,985,792 bytes and peak working set was 1,424,572,416 bytes. The run lasted 8 minutes 23 seconds on Windows 11 build 26300, an Intel Core i5-12500H, 8,191,934,464 bytes RAM, .NET 10.0.16, and ONNX Runtime 1.32.0 CPU. This is one uncontrolled feasibility run, not a minimum-hardware or release benchmark. The first full-image attempt failed because the graph-probe tensor dimensions had been mistaken for fixed model dimensions; that failed result remains in the append-only evidence ledger, and the successful rerun uses dynamic spatial input.

Phase 03 remains open. Remaining evidence includes image-condition analysis, enhancement/restoration comparisons, false-completion evaluation, representative worst-case/resource benchmarks, and controlled minimum-hardware measurements. Numeric quality/performance gates still require owner approval after the baselines. No production model, restoration method, or completion candidate is approved by the current probes.
