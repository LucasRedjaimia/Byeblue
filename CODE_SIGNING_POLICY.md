# Code signing policy

**Status**: an application to SignPath Foundation is being prepared. Windows releases published so far are **not signed**. Once the project is accepted, this paragraph will name the first signed version, and the following will apply:

> Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## What is signed

Only `DumpFinder-<version>.exe`, the Windows app, attached to the [releases of this repository](https://github.com/LucasRedjaimia/DumpFinder/releases). The publisher Windows shows will be **SignPath Foundation**.

- The exe is built by [GitHub Actions](.github/workflows/release.yml) on a GitHub-hosted machine, from a version tag that is on the `main` branch. An exe built on a developer's PC is never signed.
- Third-party libraries are embedded unmodified in the exe. They are listed in the [README](README.md#third-party-components).
- Once signing is on, the workflow does not publish a release whose signature is missing or invalid.

Dump Finder for Mac is not covered by this policy.

## Roles

| Role | Who |
|---|---|
| Committers and reviewers | [LucasRedjaimia](https://github.com/LucasRedjaimia) |
| Approvers | [LucasRedjaimia](https://github.com/LucasRedjaimia) |

Changes proposed by anyone else are reviewed by a committer before they are merged. Every signing request is approved by hand. Everyone in this table uses multi-factor authentication on GitHub and on SignPath.

## Privacy

See the [privacy policy](PRIVACY.md).

## Report a problem

If a signed file looks wrong or does something it should not, [open an issue](https://github.com/LucasRedjaimia/DumpFinder/issues).
