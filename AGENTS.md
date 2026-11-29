# Repository instructions

- Keep package source in Package, optional Python tools in Tools/Python and Unity QA fixtures in Sandbox. Keep fixtures, test evidence and tooling outside production Unity assets or Xcode targets.
- Do not alter existing game projects to install or exercise this package without approval. Validate changes in Sandbox.
- Keep the Dashboard and its scanners usable without Python. Gate Runtime with LTA_QA_RUNTIME and keep Editor and Test assemblies out of release players.
- Use documented Apple identifiers with provenance. Leave unknown hardware and OS values empty. Catalog entries and similar resolutions prove no runtime coverage.
- Bind evidence to artifact SHA-256, exact destination, OS, channel and configuration. Keep editor, fixture, simulator and physical evidence distinct.
- Declare platform support. Use NOT_APPLICABLE for unsupported suites, MANUAL_REQUIRED for Device Hub or human workflows, and BLOCKED for unavailable tooling or missing required evidence.
- Run commerce scenarios only with StoreKit Testing, Apple Sandbox or TestFlight. Use ad-disabled QA fixtures. Never create real purchases or production ad impressions.
- Run the unit suite before packaging. Report what ran on Windows and what remains for macOS or hardware.
