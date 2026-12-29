# Code signing status
This project is preparing to apply to the SignPath Foundation. **No endorsement, certificate or signing access has been granted.** Until accepted, builds are unsigned; check the release notes and SHA-256 checksum. Do not disable Windows security tools.

## Proposed maintainer policy (pending review)
- Maintainer: Thor (project owner).
- Changes are reviewed by the maintainer, who also reviews and approves releases. Confirm the Foundation's role requirements for a single-maintainer project.
- Use GitHub account MFA, restricted workflow permissions and protected release tags.
- Release artifacts are built from a reviewed version tag by a GitHub-hosted runner, with automated tests before packaging. The maintainer verifies the candidate before approving signing.
- No signing keys are stored in the repository. Signing credentials are held by the signing service; an API token is stored as a GitHub Actions secret.
- Only publish signed releases after checking Authenticode and the expected source version. Publish SHA-256 checksums alongside the ZIP.

See docs/SIGNPATH_SETUP.md. Replace this pending policy with the Foundation's required public policy and attribution only after approval.
