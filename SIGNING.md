# Code signing policy and status

**Pending SignPath Foundation review.** This project is not yet a SignPath
Foundation beneficiary. No certificate, endorsement or signing access has
been granted. Until then, release candidates are unsigned.

## Proposed maintainer policy

- Project owner and maintainer: Thor (GitHub: tut001). The maintainer reviews
  changes and approves releases. The exact author, reviewer and approver roles
  will be confirmed with SignPath for this single-maintainer project.
- Use GitHub account MFA, least-privilege workflow permissions and reviewed
  versioned source tags.
- Build on GitHub-hosted Windows runners from reviewed source. Run automated
  tests; smoke-test the portable ZIP on Windows before publishing it.
- Signing requests require approval; signing keys remain with the signing
  service, never in the repository. Any required API token is an Actions secret.
- Sign the executable from the reviewed build artifact, then verify its
  Authenticode signature and version metadata before packaging and publishing.
  Publish the package's SHA-256 checksum and matching source tag.
- Each new binary requires its own signature.
- This program reads local assets and does not bundle original GTA files.
  Optional AI dependencies are downloaded separately; see PRIVACY.md and
  SmartSearch/THIRD-PARTY.txt.

See docs/SIGNPATH_SETUP.md. After acceptance, update this policy and add the
Foundation's required attribution according to its onboarding instructions.
