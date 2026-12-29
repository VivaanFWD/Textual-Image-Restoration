# Phase 08 — Release and ongoing operations

**Status:** Not started  
**Prerequisites:** Phase 07  
**Policies:** [Versioning](../versioning.md), [Testing and results](../testing-and-results.md)

## Objective

Publish a verifiable commercial build and maintain it with traceable updates, tests, documentation, and vulnerability handling.

## Work

- Select the release SemVer and generate the authoritative manifest from the exact source revision and dependency lock.
- Pin and verify model/runtime assets; build reproducibly where supported; sign installers and retain artifact hashes.
- Run and archive the complete release test matrix and individual outcomes; publish a report that states skipped tests and unresolved risks.
- Verify fresh installation, offline first-run, upgrade from each supported prior release, rollback/recovery policy, uninstall, and data retention behavior.
- Publish user documentation, privacy/security notices, supported platforms/hardware, model/dependency notices, known limitations, and support/security contacts.
- Archive source revision, build manifest, dependency/model inventory, signed artifacts, test ledger export, release notes, and reviewed document-set revision.
- Establish patch releases, regression testing, end-of-support communication, vulnerability response, and model/data update procedures.

## Deliverables

- Signed release package and verifiable manifest.
- Complete versioned release evidence and support matrix.
- User-facing documentation and security/license disclosures.
- Maintained update, support, and vulnerability-response process.

## Exit gate

The released package matches its manifest and source/dependency/model identities; all required release tests have durable individual records; documentation matches the shipped behavior; support and security channels are active. A release must not be announced as verified if required test evidence or compatibility information is missing.
