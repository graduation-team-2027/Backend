# Day 5 - Identity Integration Verification

Date: 2026-11-26
Role: BE-A

## 1. Identity Validation

Result: PASS - 9/9 scenarios.

- MatchedCandidate requires ParticipantId.
- MatchedCandidate requires an existing active Participant.
- Unknown requires null ParticipantId.
- InsufficientQuality requires null ParticipantId.
- Invalid enum values are rejected.
- Omitted IdentityStatus defaults to Unknown for backward compatibility.

## 2. Admin Revoke API

Tested against the isolated MigrationCheck database.

- Uploaded a temporary test Face Reference: HTTP 201.
- Admin revoke endpoint: HTTP 200.
- IsActive became false.
- Status became Revoked (3).
- Repeated revoke returned HTTP 409.
- Stored image remained on disk after revocation.

Result: PASS.

## 3. AI Image Access After Revocation

Using the configured AI service key locally:

- Enrollment image endpoint returned HTTP 409.
- Gallery image endpoint returned HTTP 409.

Result: PASS - both endpoints rejected the revoked reference.

## 4. Cleanup

- Temporary FaceReferenceMetadata row deleted.
- Temporary Admin account deleted.
- Temporary stored image deleted.
- Temporary image in system Temp deleted.
- Temporary credentials cleared from PowerShell variables.
- Existing reference rows preserved.
- Main database was not modified.

Result: PASS.

## 5. Remaining Work

- Recorded-video identity-link integration with BE-B is pending.
- AI gallery build exclusion of revoked references is not verified.
- No GalleryVersion field or gallery version tracking was found in the inspected backend code.
- ProcessingJob.ModelVersion exists, but no gallery rebuild linkage was found.
- Full revoke-and-rebuild demonstration remains pending because gallery rebuild behavior was not available to test.

## Conclusion

Backend identity validation and protected Face Reference revocation were verified locally.
Revoked references are denied by both AI image-access endpoints, while their stored files are retained.
AI gallery rebuild and recorded-video integration remain external dependencies.
