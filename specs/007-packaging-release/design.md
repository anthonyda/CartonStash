# 007 – Packaging and release: Design

**Status:** Approved (2026-10-30). Amendment R5 (release hardening) approved 2026-10-30. Amendment R10 (.NET 11) approved 2026-12-14
**Requirements:** [requirements.md](requirements.md)

## Overview

Use **single-project MSIX** (`WindowsPackageType=MSIX` in a Release-only build configuration), so day-to-day
development stays unpackaged and F5-friendly. A GitHub Actions workflow builds both flavours, signs the MSIX,
and attaches everything to a GitHub Release.

## Components

| Area | Item | Responsibility |
|------|------|----------------|
| App | `Package.appxmanifest` | Identity `Name="Anthony.CartonStash"`, `Publisher="CN=Anthony"`, `PublisherDisplayName="Anthony"`, display name "CartonStash", description "An app manager for WinGet", logos, `runFullTrust`, `uap:VisualElements` |
| App | `Assets/` | App icon set (Square44, Square150, Wide310, StoreLogo, SplashScreen) at required scales, rendered from `AppIcon.svg` by `tools/Render-Logos.ps1` (headless Edge, as for `AppIcon.ico`) and committed |
| Build | `CartonStash.App.csproj` | *Amended:* a `PackageMsix=true` property (not a separate configuration) switches a Release publish to MSIX: `WindowsPackageType=MSIX`, `EnableMsixTooling`, self-contained .NET + Windows App SDK, unsigned output in `AppPackages\` |
| Tools | `tools/Publish-Release.ps1` | *Amended by R5:* the one build script for CI and local builds: stamps the manifest version from the tag, builds unsigned MSIX + portable zip per architecture, copies the `.cer` into `artifacts\` |
| Tools | `tools/Sign-Release.ps1` | *Added by R5:* signs the MSIX and portable binaries with timestamps, checks every signature, writes `SHA256SUMS.txt` |
| Build | `Version` | *Decided:* tag-derived `-p:Version` (assembly, shown in Settings) and the manifest `Version` stamped by `Publish-Release.ps1` (R3.2) |
| Core | `JsonSettingsStore` + `AppPackage` | *Amended:* same JSON store, path chosen by `AppPackage.IsPackaged` (`GetCurrentPackageFullName`): the package's `ApplicationData.LocalFolder` when packaged, `%LOCALAPPDATA%\CartonStash` otherwise; the earlier file is copied once (R4.1) |
| Tools | `tools/New-SigningCert.ps1` | *Amended by R5:* creates the self-signed `CN=Anthony` certificate (3-year validity), only needed to replace the key: exports `CartonStash.pfx` (to a path outside the repo) and `CartonStash.cer`, and leaves no key in the store |
| CI | `.github/workflows/release.yml` | *Amended by R5:* on `v*` tag, a `build` job (unit tests, x64 + ARM64 MSIX and portable zips) then a `release` job (sign, GitHub Release with `.msix` ×2, `.zip` ×2, `CartonStash.cer`, `SHA256SUMS.txt`, install steps in the release notes) and an `attest` job |
| CI | `.github/workflows/ci.yml` | On PR/push: build + unit tests (integration tests excluded; they need WinGet with network) |

## WinGet COM in a packaged app (R1.3)

Packaged apps can activate the WinGet server through normal packaged COM. The static factory DLL from ComInterop
works in both modes, so **no service code changes** are expected. Verify by running the integration tests
against a packaged build (manual, documented in tasks). Keep W1 (winmd next to the exe) in the package layout.

## Signing (decided: self-signed for now)

- One certificate: `CN=Anthony`, code-signing EKU, 3 years. The PFX is never committed; CI gets it from two encrypted
  GitHub secrets (see amendment R5). `CartonStash.cer` (public part) is attached to every release.
- **User install steps (R1.5)**, in the release notes and README: trust the certificate once, as administrator,
  `Import-Certificate -FilePath CartonStash.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople`; then double-click the
  `.msix`. Updates install over the top the same way (same identity and publisher).
- Moving to a trusted certificate later: change the manifest `Publisher` to the new subject and the CI signing step. Users
  then uninstall the self-signed build once (different publisher = different package identity).

## Portable flavour (R1.4)

*Decided:* a zip of the self-contained app folder. A single-file `.exe` was tried (see requirements, Decisions) and crashes in WinUI.


`dotnet publish -c Release -r win-x64 --self-contained -p:EnableMsixTooling=true`
→ zip. Includes the WinGet `.winmd` / factory DLL (W1). Settings use JSON (006).

`EnableMsixTooling` makes publish include `CartonStash.pri`, which holds the compiled XAML. Without it the app crashes at
start (`0xc000027b` in `Microsoft.UI.Xaml.dll`), so `Publish-Release.ps1` fails if the file is missing (R1.6). "Starts" means
the window opens and no crash is logged: a process that's still running proves nothing, because Windows Error Reporting
keeps a crashed process alive while it writes its report.

## winget-pkgs submission (R2.2): deferred until a trusted certificate

After the first release: create a manifest with `wingetcreate new <msix-url>`, open a PR to `microsoft/winget-pkgs`.
Later releases: `wingetcreate update` in the release workflow (needs a GitHub token secret).

## Amendment R5: release hardening (approved 2026-10-30)

The certificate and key stay the same (see requirements, Decisions).

### Release workflow (R5.1–R5.4, R5.7, R5.9)

Three jobs, so build code and the key never run together, and attesting needs neither. The workflow sets `permissions: {}`; each job asks for what it needs.

| Job | Token | Secrets | Steps |
|-----|-------|---------|-------|
| `build` | `contents: read` | None | Check the tag format, restore from the lock file, unit tests, `Publish-Release.ps1`, upload the unsigned `artifacts\` (kept 1 day) |
| `release` | `contents: write` | Signing key, from the `release` environment | Download the artifacts, `Sign-Release.ps1`, remove the key, upload the signed files (kept 7 days), `gh release create` |
| `attest` | `contents: read`, `id-token: write`, `attestations: write` | None | Download the signed files, attest every file |

- The `release` job never runs `dotnet`, so no NuGet package code runs near the key. `signtool` comes from the Windows SDK on the runner, not from a NuGet package.
- `attest` runs after publishing as its own job. GitHub refuses attestations on a private repo on the free plan, so a release made before going public shows that job as failed. Re-running only `attest` after the visibility change attests the same signed files, as long as they're still kept. Once public, it passes in the normal run.
- The key and password are in the environment of the signing step only.
- Every `actions/checkout` uses `persist-credentials: false`. All actions are `actions/*`, pinned to a full SHA with the version in a comment. `ci.yml` gets `permissions: contents: read` and the same pins.
- The tag reaches scripts only as `env: TAG: ${{ github.ref_name }}`, read as `$env:TAG`. No `${{ }}` inside any `run:` block.

### Scripts (R5.1, R5.5, R5.6, R5.11)

- `tools/Publish-Release.ps1` builds only: unsigned MSIX, portable zip and the `.cer`. Its signing parameters and the certificate-store path go away.
- New `tools/Sign-Release.ps1 -PfxPath -PfxPassword`: signs each MSIX, signs the three first-party binaries inside each portable zip (expand, sign, zip again), then writes `SHA256SUMS.txt`.
- Every signature uses `/fd SHA256 /tr http://timestamp.digicert.com /td SHA256`.
- After signing, the script checks every signed file with `Get-AuthenticodeSignature`: the signer thumbprint must equal `tools/CartonStash.cer` and a timestamp must be present, otherwise the release fails. It checks the thumbprint rather than trust because the runner doesn't trust the certificate.
- `signtool` refuses an MSIX unless the certificate's subject equals the manifest `Publisher` (it reports only "unexpected internal error"), so a test key needs the subject `CN=Anthony` and `-Certificate` pointing at its own `.cer`.
- `tools/New-SigningCert.ps1` (only needed to replace the key): asks for the password instead of generating one, writes no password or base64 file, and removes the key from the certificate store after exporting the PFX.

### What users can check (R5.7, R5.8)

- README and release notes publish the thumbprint `99EE388A0F4388D0118678B7043D8626AA904441` and a check to run before the import step: `(Get-PfxCertificate .\CartonStash.cer).Thumbprint`. The README is a second channel: replacing a release file doesn't change it.
- `gh attestation verify <file> --repo anthonyda/CartonStash` shows a file was built by this repository's workflow.
- The README says what signing means here: signed with the project's own certificate, which Windows doesn't trust by default.

### GitHub settings (R5.9, R5.10, R5.13)

A private repo on the free plan accepts some of these, tested 2026-10-30.

Accepted while private:

- Environment `release` limited to `v*` tags.
- Immutable releases, Dependabot alerts and security updates.
- Actions limited to GitHub-owned actions.

Refused until the repo is public:

- The maintainer as required reviewer on `release`. `SIGNING_PFX_BASE64` and `SIGNING_PFX_PASSWORD` then move there and the repo-level secrets are deleted.
- Rulesets: `main`, no force-push or deletion; `v*` tags, no update or deletion.
- Secret scanning with push protection, private vulnerability reporting.
- Approval required for workflows from outside contributors.

### Key custody (R5.11)

The maintainer saves the PFX and password in a password manager, then removes from the PC: `%USERPROFILE%\.cartonstash\` and the
private key in `Cert:\CurrentUser\My`. The public `tools/CartonStash.cer` and the trust entries in `TrustedPeople` stay. `.gitignore`
also covers `*.p12`, `*.pem`, `*.key`, `*.snk`, `*.pfx.*` and `.env.*`.

### Dependencies (R5.12)

- `nuget.config` with `<clear/>` and nuget.org only.
- `RestorePackagesWithLockFile`, with `RuntimeIdentifiers` covering `win-x64` and `win-arm64` so one lock file fits both. CI restores in locked mode.
- `.github/dependabot.yml`: weekly, for `nuget` and `github-actions`.
- *Kept floating on purpose:* `dotnet-version: 10.0.x` and `windows-latest`. The app bundles .NET, so a rebuild picking up the newest patch is how .NET security fixes reach users.

### Rollout order

1. Before going public: workflows, scripts, docs, lock file, Dependabot config, `SECURITY.md`, key moved off the PC, and the settings a private repo accepts.
2. Release `v1.0.2` through the new pipeline and check it, so the repo goes public with a release to download. Its `attest` job fails, as expected. `v1.0.1` stays published but isn't attested, and its portable zip crashes at start, so `v1.0.2` is the first good release.
3. Make the repo public.
4. Right after: the remaining GitHub settings, then re-run the failed `attest` job within 7 days.

## Amendment R6: Microsoft Store (approved 2026-10-30)

- **Partner Center product.** Type *MSIX or PWA app*. Store ID `9MT37M7DBZRK`, package family name `51376anthonydapps.CartonStash_zq0btdd4d5nd6`. These values are public, so they live in the script, not in secrets.
- **Build.** `Publish-Release.ps1` gets a third build per architecture: it swaps `Identity Name`, `Publisher` and `PublisherDisplayName` in the manifest, as it already does for the version, and restores the file afterwards.
  `Package.appxmanifest` itself keeps the `CN=Anthony` identity.
- **Output.** `store\CartonStash_<version>_<arch>.msix`, a folder apart from `artifacts\`, so `Sign-Release.ps1` and the GitHub Release never see these files (R6.3). `Sign-Release.ps1` would fail on them anyway, because their publisher isn't `CN=Anthony`.
- **Workflow.** The `build` job uploads `store` with 7-day retention and no secrets (R5.1). `release` and `attest` don't change.
- **Submitting.** The maintainer approves the release, downloads the `store` artifact and uploads both files in Partner Center. The `runFullTrust` justification: the app runs as a desktop app and uses WinGet's COM API to install and manage software at the user's request.
- **App behaviour.** No code changes expected: settings, logs and the `Caller:` match (009 R2.9) already come from the running package. Store and GitHub installs keep separate settings and logs.
- **Docs.** `PRIVACY.md` holds the policy text. The README adds a Store link only once the listing is live.

## Amendment R7: smaller packages (approved 2026-10-31)

- **Today (v1.0.4 x64 Store MSIX).** 92.6 MB download, 235 MB unpacked: about 92 MB WinUI and Windows App SDK, 75 MB .NET, 50 MB AI libraries, 19 MB other. The groups are by file name, so they're approximate.
- **R7.1, SDK parts.** `Microsoft.WindowsAppSDK` 2.6.4 is a metapackage of `AI`, `Base`, `DWrite`, `Foundation`, `InteractiveExperiences`, `ML`, `Runtime`, `Search`, `Widgets` and `WinUI`.
  Replace it with the parts in use: `WinUI` and whatever it needs, adding others only if the build or a run shows they're required. Versions stay in `Directory.Packages.props`, and the `packages.lock.json` files are regenerated.
  T30 checks that the removed parts aren't pulled back in by another package.
- **R7.2, shared runtime.** `Publish-Release.ps1` passes `-p:WindowsAppSDKSelfContained=false` for the Store build only. The MSIX then declares a dependency on the `Microsoft.WindowsAppRuntime` framework package, which the Store installs. `SelfContained` stays true, because .NET is still bundled (R7.3).
- **GitHub files (R7.4).** No flag changes; they gain only R7.1's saving.
- **Local test of the Store build.** The kit and a sideloaded install need the framework package on the PC. If it's missing, T32 installs the matching runtime from Microsoft first.
- **Rollout.** One tagged release. The Store identity and package family don't change, so this is a normal update (R7.6).

## Amendment R8: shared runtime on GitHub (approved 2026-10-31)

- **Why.** Spec 010's T1: with the Windows App SDK bundled, `backgroundTaskHost.exe` crashes (`0xc000027b` in `biwinrt.dll`). On the shared runtime, background tasks work. See 010's design.
- **Build.** `WindowsAppSDKSelfContained=false` moves from the Store build's flag into the csproj's `PackageMsix` group, so every MSIX gets it. `Publish-Release.ps1` drops `$Extra`. The portable build isn't an MSIX build, so it stays bundled (R8.3), and `SelfContained` stays true (R7.3).
- **Size.** The GitHub MSIX should match the Store one, about 46 MB against 69 MB on x64. T34 records it.
- **Docs.** The README's Requirements line and install steps, and `tools/release-notes.md`, link to Microsoft's [Windows App SDK downloads](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads) and name the version. Install order: runtime, certificate, MSIX. The portable zip needs neither.
- **Runtime version.** It's the SDK version in `Directory.Packages.props`, so an SDK update can change what users need. Each release's notes state it (R8.2).
- **Spec 010.** The manifest gains the background task and COM server entries, and every MSIX sets `WindowsAppSDKBackgroundTask`. `PRIVACY.md` covers the checks and their 7-day history.
- **Rollout.** The first R8 release needs a note for existing users at the top of its release notes (R8.6). Without the runtime, the update fails and the installed version keeps working.

## Amendment R9: Microsoft Store only (approved 2026-11-01)

- **Why.** The Store build is signed by Microsoft and updates itself. The GitHub files need a certificate trusted by hand and, since R8, a runtime installed first, and they never update themselves. They were barely used: 0 to 4 downloads per file across v1.0.2 to v1.0.5 on 2026-11-01.
- **Release workflow.** Two jobs. `attest` goes, with its `id-token` and `attestations` permissions, and so do the `unsigned` and `signed` artifacts. No job holds a secret. R5.2 to R5.4 still apply.

| Job | Token | Secrets | Steps |
|-----|-------|---------|-------|
| `build` | `contents: read` | None | Check the tag format, check `CHANGELOG.md` has the version, unit tests, `Publish-Release.ps1`, upload `store\` (kept 7 days) |
| `release` | `contents: write` | None. The `release` environment asks for the maintainer's approval | Read the version's section, `gh release create` with those notes and no files |

- **Changelog.** `CHANGELOG.md`, newest first, one `## 1.2.3` heading per version, written for users. New `tools/Get-Changelog.ps1 -Version` prints a version's section and fails if it's missing or empty. `build` runs it first, so a missing entry stops the release before anything builds, and `release` uses it for the notes. v1.0.2 to v1.0.5 are copied from their release notes.
- **Scripts.** `Publish-Release.ps1` drops the GitHub MSIX build and the `.cer` copy, and still builds the portable zip, so every tag still runs R1.6's guard and developers keep one command for a local build. `Package.appxmanifest` keeps the `CN=Anthony` identity: the script swaps in the Store's (R6). Deleted: `tools/Sign-Release.ps1`, `tools/New-SigningCert.ps1`, `tools/CartonStash.cer`, `tools/release-notes.md`.
- **Clean builds (found in T43).** `Publish-Release.ps1` clears the App project's `bin\Release` and `obj\Release` before each build. An MSIX build leaves `pri.resfiles` empty, because the shared runtime supplies WinUI's resources. A portable build straight after it reuses that list, so `CartonStash.pri` is 39 KB instead of 2.4 MB, and the app crashes at start (`0xc000027b` in `Microsoft.UI.Xaml.dll`). R1.6's guard only checked that the file existed, so it now also fails below 1 MB.
- **README.**
  - *Download and install* keeps the Store link, `winget install 9MT37M7DBZRK --source msstore` and the requirements. The MSIX, portable, runtime, certificate and checksum text goes.
  - The release badge says `version`, not `download`.
  - *Build from source* stays, and says `Publish-Release.ps1` gives a portable zip with no background checks.
  - The features list, the settings FAQ and "How it's built" stop mentioning GitHub files and our certificate.
- **App text.** The note at `SettingsPage.xaml` becomes "Background update checks need the Microsoft Store version of CartonStash.", and 010 R4.1 and T11 are reworded to match.
- **`SECURITY.md`.** Keeps the thumbprint and says v1.0.5 was the last release signed with it, so a newer file signed with it isn't ours. It gives the steps below for GitHub installs.
- **Existing GitHub installs.** They keep working, with no more updates. The Store and GitHub builds have different identities (R6), so the move is: uninstall the GitHub build, install from the Store, then remove the certificate as administrator. Settings and logs don't carry over.

```powershell
Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -eq 99EE388A0F4388D0118678B7043D8626AA904441 | Remove-Item
```

- **GitHub settings.** `SIGNING_PFX_BASE64` and `SIGNING_PFX_PASSWORD` are deleted from `release` after the first R9 tag passes. The environment, required reviewer, rulesets and immutable releases all stay.
- **Old release notes.** R9.4 was done on the maintainer's request, ahead of this review. Until T45, the README is the only place with the thumbprint and install steps for those files (R5.8).
- **Rollout.** 1. Merge the code and docs. 2. Tag the next release: notes only on GitHub, and the `store` artifact goes to Partner Center (T33). 3. Delete the secrets. 4. Carry out the decisions on the old files and the key.

## Amendment R10: .NET 11 (approved 2026-12-14)

- **Target (R10.1).** `TargetFramework` in `Directory.Build.props`, the only place it's set. The three `packages.lock.json` files name the framework, so they're regenerated with `dotnet restore --force-evaluate`.
- **SDK (R10.2).** A `global.json` at the root:

  ```json
  { "sdk": { "version": "11.0.101", "rollForward": "latestMinor" } }
  ```

  `latestMinor` takes the highest installed 11.x SDK from 11.0.101 up, and fails if there's none. GitHub's preinstalled 11.0.100 is too old to be picked.
- **Workflows (R10.2).** Both replace `dotnet-version: 10.0.x` with `global-json-file: global.json`. The pinned `setup-dotnet` v6.1.0 documents that it follows `rollForward` and takes the highest SDK the policy allows. This keeps R5.12's intent, that a rebuild picks up the newest patch, and replaces its floating `10.0.x`.
- **Guard (R10.3).** After each publish, `Publish-Release.ps1` reads `includedFrameworks` in `CartonStash.runtimeconfig.json` (from inside the MSIX for the Store build), compares it with the SDK's `BundledNETCoreAppPackageVersion`, and prints it.
- **Dependabot (R10.4).** A `dotnet-sdk` entry, weekly. It raises the minimum in `global.json`; the newest patch is used even before that.
- **Packages.** `Microsoft.Extensions.DependencyInjection` 11.0.1 stays: .NET 11 includes only its `Abstractions`, which the app doesn't reference directly. The Windows App SDK (2.7.2) and WinGet interop (1.29.380) versions don't change. Nothing read so far confirms they work on .NET 11, so T51 tries them before the rest is done.
- **Docs.** README (badge, requirements, built with), `CLAUDE.md`, and the constitution's stack line, which also still says Windows App SDK 2.6. `CHANGELOG.md` gets 1.7.2.

**.NET 11 breaking changes checked against the code** ([Microsoft's list](https://learn.microsoft.com/dotnet/core/compatibility/11), which says it isn't complete):

| Change | Effect here |
|---|---|
| x64 needs `x86-64-v2` | Some old Windows 10 PCs can't run the app (R10.6). On processors without AVX2, startup may be slower |
| Stricter `Uri` parsing | The app parses web addresses from packages and release notes. The change is about malformed IPv6 hosts and relative addresses with escaped letters. The unit tests cover the parsers |
| Nine `Microsoft.Extensions` libraries are built in | None is referenced directly, so no warning NU1510 is expected |
| ZIP entries are checked against their CRC32 when read | `AppInstallerSetup` unzips App Installer's dependencies. A damaged download now fails instead of being unpacked, so its failure message needs checking (T52) |
| `DateOnly`/`TimeOnly` `TryParse`, `GetCommandLineArgs`, `TickCount`, `Math.Round` | Not used in `src` |
| DI disposes every service even after an error | Matters only if a service's `Dispose` throws. Checked in T52 |

## Testing strategy

*Amendment R10:* unit tests and the live WinGet tests on .NET 11. Then the Store MSIX in the test VM (`TEST-ENV.local.md`), never on the PC: a clean install, and an update over the v1.7.1 package. ARM64 is built but can't be run here.


| Criteria | How |
|----------|-----|
| R1.1, R1.4, R3.1, R2.1 | CI run on a test tag (`v0.0.1-test`) produces all artifacts |
| R1.2, R1.3, R1.5 | Manual: on this PC and in Windows Sandbox, import the `.cer`, install the MSIX, check Start entry and icon, search + install + uninstall a small package, then uninstall the app |
| R4.1 | Unit test on migration logic (fake stores) |
| R3.2 | Manual: version shown in Settings matches the tag |
| R1.6 | Manual: run `CartonStash.exe` from the downloaded zip: the main window opens and no crash appears in the Application event log. `Publish-Release.ps1` fails without `CartonStash.pri` |
| R5.1–R5.4 | Review of the workflows, plus the `v1.0.2` run: the `build` job has no secrets in its environment, and a tag such as `v1';calc;'` is rejected without running anything |
| R5.5, R5.6 | `Sign-Release.ps1` checks itself in CI; manual `Get-AuthenticodeSignature` on the downloaded `v1.0.2` files, and a local run with a throwaway certificate must fail the thumbprint check |
| R5.7, R5.8 | Manual: `gh attestation verify` and the README's thumbprint check on downloaded files |
| R5.9, R5.10, R5.13 | Manual: read the settings with `gh api`; pushing a `v*` tag waits for approval |
| R5.11 | Manual: the key folder is gone and `Cert:\CurrentUser\My` has no `CN=Anthony` private key |
| R5.12 | Locked restore passes on all four builds; changing a version in `Directory.Packages.props` makes it fail |

*Amendment R6:* R6.1–R6.3 by reading the built packages' manifests and running `Sign-Release.ps1` on a test release; R6.5 with the Windows App Certification Kit; R6.1 end to end when Partner Center accepts the upload and the Store build installs.

*Amendment R7:* R7.1 and R7.2 by listing the built packages' contents and sizes; R7.4 and R7.5 with the unit tests, the portable start check and a real install of each package; R7.6 by updating the Store version on a real PC.

*Amendment R8:* R8.1 by reading the built package's dependencies and contents; R8.2 and R8.6 by review of the docs and following them; R8.3 with the portable start check on a PC without the runtime; R8.4 with a search, an install and an uninstall after installing the runtime in Windows Sandbox; R8.5 by updating a real GitHub install.

*Amendment R9:* R9.2 and R9.3 on the next tag: `gh release view` shows the notes and no files, and `Get-Changelog.ps1` fails on a version with no section. R9.4 by reading back all four releases. R9.5 and R9.7 by review and by following the steps. R9.6 from a fresh clone, using only the README: `dotnet run` works, and the zip's app opens with no crash logged. R9.8 and R9.9 by review of `release.yml` and `gh secret list --env release`.

## Risks and alternatives considered

- **WinUI or WinGet's COM interop fails on .NET 11 (amendment R10).** T51 finds out first. If one does, stop and fall back to .NET 10.0.16 with the same `global.json` approach, so the security fix still ships.
- **A floating SDK with lock files (amendment R10).** Microsoft's docs advise `rollForward: disable` when using lock files, because an SDK can add packages tied to its version. R5.12's check found none in ours. If one appears, CI stops with NU1004 instead of building something else. A fixed version was rejected: every security patch would wait for a merged pull request.

- **The Store as the only route (amendment R9).** A rejected or slow certification holds up every fix, with no GitHub build to fall back on, and PCs that block the Store can only build from source. Accepted by the maintainer's decision.
- **Links to old files (amendment R9).** Deleting the old releases breaks any link to their files. The README's GitHub install steps describe files that no longer exist until T45 replaces them.

- **Missing SDK parts (amendment R7).** A removed part might only fail at runtime, so R7.5's real installs are required, not just a build.
- **Alternative: trimming .NET (amendment R7).** Rejected by R7.3: it can break WinUI and the WinGet COM calls in ways that only show at runtime.

- **Store review (amendment R6).** An app that installs other software with `runFullTrust` may get questions or be refused, and how review treats it is unknown until the first submission. The GitHub files don't depend on the outcome.

- **Windows Sandbox lacks WinGet by default:** install App Installer in the sandbox first (script it).
- **MSIX + WinGet server activation regressions:** caught by R1.3 manual check before each release.
- **Sparse packages / unpackaged-only:** rejected; MSIX gives clean install/uninstall and identity.
- **Single-file exe:** rejected after a test build crashed in `Microsoft.UI.Xaml.dll` at start.
- **Self-signed friction:** users must import a certificate as admin once. Accepted for now; trusted signing removes it later.
- **Settings move (R4.1)** changes where settings live for MSIX users only; the portable zip keeps JSON in `%LOCALAPPDATA%\CartonStash`.
- **Full account takeover (R5):** a stolen token with `repo` scope can approve its own deployment, so the `release` environment stops outsiders and accidents, not that. Only a hardware key or a signing service would, which belongs with a trusted certificate later.
- **A compromised build dependency (R5):** it can no longer take the key, but it can still alter the app before signing. The lock file makes that harder; an attestation shows where a file was built, not that it's safe.
- **Timestamp server down (R5.5):** the release fails and is run again. Accepted: an unstamped release is worse than a late one.
- **Lock file across architectures and MSIX (R5.12):** unproven, because `PackageMsix` changes what gets restored. T9 proves it first. If it can't work, keep `nuget.config` and NuGet audit, and update this spec.
- **Attestations need a public repo on the free plan (R5.7):** `v1.0.2` is published before its attestation exists. If the signed files expire before the `attest` job is re-run, it can't be attested and the next release is the first that is.
- **Publishing before attesting (R5.7):** once public too, a release is visible for a moment before its attestation. Accepted: it costs nothing, and a failed `attest` job can be re-run alone.
