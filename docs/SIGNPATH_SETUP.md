# Apply to SignPath Foundation
1. Create a public GitHub repository, publish reviewed source and license, and enable account MFA.
2. Run the Windows build workflow, review test output and smoke-test the portable ZIP on Windows. Publish the initial unsigned release with checksum, matching source tag and documentation. Do not claim it is signed.
3. Apply at https://signpath.org/apply.html using the public repository URL. See https://signpath.org/terms.html for the requirements. Acceptance is not guaranteed. Confirm handling of the local AI runtime, dependency and data provenance, and single-maintainer roles.
4. After approval: add the Foundation's required public policy and attribution. Create the SignPath project, artifact configuration and signing policy as directed by the onboarding team.
5. Configure the GitHub environment and organization/project/policy values and signing API token in Actions; enable the release workflow template only after checking it against the current official integration instructions. Require manually approved signing requests.
6. Build a reviewed tag, have SignPath sign the EXE, verify the signature, package the signed file and manually publish the resulting ZIP/checksum. Each release needs a new signature. Do not recompile or modify the executable after signing.

Official integration: https://docs.signpath.io/trusted-build-systems/github
The example workflow is inactive and its configuration values are placeholders until approval. Pin third-party Actions to reviewed commit hashes before enabling signing. Use an artifact configuration that signs only GTA Asset Browser.exe in the uploaded artifact; apply product name/version constraints in SignPath and validate the metadata in the built executable.
