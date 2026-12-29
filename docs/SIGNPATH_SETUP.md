# SignPath Foundation onboarding

Development can continue while the application is being reviewed. Never claim
that builds are signed before signing is actually enabled and verified.

## Before applying
- Public source repository: https://github.com/tut001/GTA-Asset-Browser
- Project license: GPL-3.0-only. See LICENSE and SmartSearch/THIRD-PARTY.txt.
- GitHub-hosted Windows test/build workflow: .github/workflows/build.yml.
- Enable MFA on the owner account and confirm who is authorized to review
  and approve signing requests.
- Verify the Foundation's eligibility requirements at
  https://signpath.org/terms.html. An actual existing release in the form
  to be signed is required; confirm that a beta release qualifies.
- After Windows smoke testing, publish an explicitly unsigned public beta
  (not v1.0 final) from the successful GitHub Actions artifact, with its
  checksum and matching reviewed source tag. The RC8 executable's product
  and file version is 1.0.0.8, so the corresponding tag is v1.0.0.8.

## Application information
- Apply at https://signpath.org/apply.html.
- Project name: GTA Asset Browser (By Thor).
- Repository: https://github.com/tut001/GTA-Asset-Browser
- Description: A portable, independent Windows utility for browsing, searching,
  previewing and organizing textures and 3D models from a user's own GTA San
  Andreas installation or asset folders. The app includes optional local AI
  search, does not bundle game assets, and does not need a separate AI service.
- Proposed signed artifact: GTA Asset Browser.exe inside the portable ZIP.
- Public policy: SIGNING.md (pending review).
- Provide the actual public release URL and successful GitHub Actions build
  when submitted. Explain third-party runtime/model downloads and calibration
  data provenance; verify rights for distributed components. Confirm that
  single-maintainer review and approval satisfy the Foundation's requirements.
- Acceptance is not guaranteed. Wait for onboarding instructions.

## After acceptance
1. Add the required public policy and SignPath Foundation attribution.
2. Install the authorized SignPath GitHub App and set up organization,
   project, artifact configuration and manual signing approval policy.
3. Configure the GitHub environment and organization/project/policy values
   and signing API token in Actions; enable the release workflow template
   only after checking it against current official integration instructions.
   Pin third-party Actions to reviewed commit hashes.
4. Build a reviewed tag, have SignPath sign the EXE, verify the signature,
   package the signed file and manually publish the resulting ZIP/checksum.
   Each release needs a new signature. Do not modify the EXE after signing.

Official integration: https://docs.signpath.io/trusted-build-systems/github

The example workflow is inactive and its configuration values are placeholders
until approval. Use an artifact configuration that signs only GTA Asset
Browser.exe in the uploaded artifact; apply product name/version constraints
in SignPath and validate the metadata in the built executable.
