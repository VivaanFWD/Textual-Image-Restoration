# Phase 07 — Security, usability, and commercial hardening

**Status:** Not started  
**Prerequisites:** Phase 06  
**Reviews:** [Security and privacy](../security-and-privacy.md), [versioning](../versioning.md)

## Objective

Resolve commercial release risks and demonstrate that security, privacy, licensing, recovery, upgrade, and support commitments are accurate.

## Work

- Complete a scoped security review and threat-model update; address critical/high findings and record dispositions for remaining issues.
- Test file parser robustness, model integrity/signatures, offline network behavior, key handling, data deletion, temp cleanup, crash recovery, and encrypted backups.
- Verify dependency/model/dataset licenses, notices, attribution, redistribution rights, and vulnerability status.
- Test installer, uninstaller, upgrade, migration, and recovery on every supported OS and supported prior schema.
- Review accessible workflows, localization readiness, error/support diagnostics, privacy copy, and false-restoration limitations.
- Define security contact, vulnerability response, support lifecycle, data retention, and supported-version policy.
- Confirm release artifacts are signed and version manifests and result bundles are complete.

## Deliverables

- Reviewed threat model and security assessment with findings/dispositions.
- License and dependency/model inventory.
- Upgrade/recovery, privacy, accessibility, and support documentation.
- Complete per-case versioned evidence and release-candidate issue disposition.

## Exit gate

No unresolved release-blocking security, privacy, licensing, data-loss, or accessibility issue remains. All release-blocking findings and exceptions have named approval and mitigation. Documentation accurately describes implemented behavior and limitations.
