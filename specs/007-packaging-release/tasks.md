# 007 – Packaging and release: Tasks

**Status:** In progress (Windows Sandbox check, T33 and R9's first tag pending). Amendment R5: done 2026-10-30. Amendment R10: in progress
**Design:** [design.md](design.md)

- [x] **T1.** `Package.appxmanifest` (Anthony.CartonStash, CN=Anthony) + logo set rendered from `AppIcon.svg` (`tools/Render-Logos.ps1`). *(R1.2)*
  - Name, publisher and icon decided.
- [x] **T1b.** `tools/New-SigningCert.ps1`; create the certificate once (PFX kept outside the repo). *(R1.1, R1.5)*
  - Created 2026-10-30: CN=Anthony, valid to 2029-10-30; PFX in `%USERPROFILE%\.cartonstash\`; public `tools/CartonStash.cer` committed.
- [x] **T2.** MSIX build (`-p:PackageMsix=true`) signed with the certificate, via `tools/Publish-Release.ps1`. *(R1.1)*
  - Verify: MSIX installs locally; app starts from Start.
- [x] **T3.** Packaged WinGet check: search / install / uninstall from the MSIX build. *(R1.3)*
  - Verify: manual on the dev PC (see log). Windows Sandbox (clean machine) still to do.
- [x] **T4.** Packaged settings location + one-time copy. *(R4.1)*
  - Verify: `SettingsTests.Packaged_app_copies_the_portable_settings_once`, `Packaged_app_falls_back_to_the_pre_rename_settings`, `Unpackaged_app_keeps_settings_in_local_app_data`; manual (see log).
- [x] **T5.** Tag-based versioning. *(R3.2)*
  - Verify: local build `-Version 0.9.0` → package 0.9.0.0, Settings shows "CartonStash 0.9.0".
- [x] **T6.** `ci.yml` (build + unit tests) and `release.yml` (artifacts, signing, checksums, GitHub Release). *(R1.4, R2.1, R3.1)*
  - Secrets set by the maintainer 2026-10-30. CI green on every push; release run 41032148232 green (4m36s).
  - Verify: test tag produces all artifacts.
- [x] **T7.** First public release (tag `v1.0.0`) with install steps. *(R1.5, R2.1)* winget-pkgs PR deferred (R2.2).
  - https://github.com/anthonyda/CartonStash/releases/tag/v1.0.0
- [ ] **T8.** Mark `Done`.

### Amendment R5: release hardening (approved 2026-10-30)

Before going public:

- [x] **T9.** `nuget.config`, lock file proven on all four builds (x64 and ARM64, MSIX and portable), `.github/dependabot.yml`. *(R5.12)*
  - Verify: locked restore passes on all four; changing a version in `Directory.Packages.props` makes it fail (see log).
- [x] **T10.** Split the scripts: `Publish-Release.ps1` builds only; new `Sign-Release.ps1` signs with timestamps, checks every signature, writes checksums. *(R5.1, R5.5, R5.6, R5.11)*
  - Verify: local run with a throwaway certificate (subject `CN=Anthony`, see design) signs everything with a timestamp; the thumbprint check then fails against `tools/CartonStash.cer`, as it must (see log).
- [x] **T11.** `release.yml` as two jobs and `ci.yml` hardened: `permissions`, `persist-credentials: false`, SHA pins, tag through `env`, tag check first, attestation. *(R5.1–R5.4, R5.7)*
  - Verify: CI green; no `${{ }}` inside any `run:` block; `git check-ref-format` confirms the bad-tag example is a legal ref that the check rejects (see log).
  - `release.yml` itself first runs in T16.
- [x] **T12.** README, release notes and `CLAUDE.md`: thumbprint and check, attestation, accurate signing wording, new script commands. `SECURITY.md`. *(R5.8, R5.13)*
  - Verify: the README steps work as written on a downloaded `.cer` (see log).
- [x] **T13.** `New-SigningCert.ps1` writes no password or base64 file and leaves no key in the store; `.gitignore` additions. *(R5.11)*
  - Verify: run with a throwaway subject and folder, then check the folder and the store (see log).
- [x] **T14. Maintainer.** Save the PFX and password in a password manager, then remove `%USERPROFILE%\.cartonstash\` and the private key in `Cert:\CurrentUser\My`. *(R5.11)*
  - Verify: see design, Testing strategy, and the log.

- [x] **T15a.** The GitHub settings a private repo accepts: Actions limited to GitHub-owned, Dependabot alerts and security updates, immutable releases, `release` environment limited to `v*` tags. *(R5.3, R5.9, R5.10, R5.13)*
  - Verify: read back with `gh api` (see log).
- [x] **T11b.** Move attestation to its own job after publishing, so a release can go out before the repo is public. *(R5.2, R5.7)*
  - Verify: on the private repo, `release` publishes and `attest` fails only on GitHub's refusal (see log).
- [x] **T18.** Portable build includes `CartonStash.pri`, and the release fails without it. *(R1.4, R1.6)*
  - Verify: the release script builds a zip whose app opens its window; without the setting the script stops (see log).
- [x] **T16.** Release `v1.0.2` through the new pipeline. *(R1.6, R5.1–R5.6, R5.8)*
  - Verify: downloaded files have timestamps and the right thumbprint, the portable app opens its window with no crash logged, the `build` job log shows no secrets (see log).

After going public:

- [x] **T15b.** The remaining GitHub settings: required reviewer on `release`, secrets moved there and repo-level ones deleted, rulesets, secret scanning, private reporting, approval for outside contributors. *(R5.9, R5.10, R5.13)*
  - Verify: read back with `gh api` (see log).
- [x] **T17.** Re-run the failed `attest` job for `v1.0.2`, within 7 days. *(R5.7)*
  - Verify: `gh attestation verify` passes on a downloaded file (see log).

### Amendment R6: Microsoft Store (approved 2026-10-30)

- [x] **T20.** `Publish-Release.ps1` builds the Store MSIX per architecture into `store\`. *(R6.1, R6.2)*
  - Verify: a local build's manifests show the Store identity and the tag's version, and the repo's manifest is unchanged afterwards.
  - Done 2026-10-30 for x64, version 1.0.4: the Store and GitHub MSIX each carry their own identity, both unsigned, and `Package.appxmanifest` is unchanged. v1.0.4's `store` artifact confirms x64 and ARM64 with the Store identity, unsigned, and none of these files in the GitHub Release.
- [x] **T21.** Release workflow uploads the `store` artifact from `build`. *(R6.1, R6.3)*
  - Verify: review of the workflow; checked for real on the next tag: the artifact exists, and the GitHub Release has no Store files.
- [x] **T22.** `PRIVACY.md`. *(R6.6)*
  - Verify: compare with 009's logs, 006's settings and the README's connection note.
- [x] **T23.** Run the Windows App Certification Kit on the x64 Store MSIX. *(R6.5)*
  - Done 2026-10-30: overall PASS, 22 of 24 tests. The two failures are optional: "General metadata correctness" (WinUI and Windows App SDK `winmd` files) and "Blocked executables" (mostly text matches in framework DLLs, plus process-launch API references).
- [x] **T24.** Maintainer submits; record the review's outcome. Install from the Store and repeat a search, an install and an uninstall. *(R6.1, R1.3)*
  - Done 2026-10-31: the app passed review and is listed. Version 1.0.4 from the Store did a search and a `jq` install and uninstall, with no crash, and the package family name as `Caller:` in the logs.

### Amendment R7: smaller packages (approved 2026-10-31)

- [x] **T30.** Reference only the Windows App SDK parts in use; regenerate the lock files. *(R7.1)*
  - Verify: `onnxruntime.dll` and `DirectML.dll` are gone from all packages; unit tests pass; the portable app starts; record the sizes.
  - Done 2026-10-31 on x64: references `WinUI`, `DWrite` and `Runtime`. 197 tests pass, and the portable app opens with no crash. MSIX 92.6 → 68.6 MB, unpacked 235 → 176 MB.
- [x] **T31.** Store build with the shared runtime. *(R7.2, R7.3)*
  - Verify: the package declares the framework dependency and holds no `Microsoft.ui.xaml.dll`; .NET is still bundled; record the sizes, and apply the 50 MB rule.
  - Done 2026-10-31 on x64: depends on `Microsoft.WindowsAppRuntime.2` 2.6.4.0. 45.2 MB, unpacked 115.5 MB, a further 60 MB saved, so R7.2 stays.
- [x] **T32.** Run the Windows App Certification Kit on the Store MSIX, and a search, install and uninstall on a real install of each package. *(R7.4, R7.5)*
  - Done 2026-10-31 on x64, with both 1.0.5 builds registered under test names beside the Store app, because the real Store identity was in use. Each did a search, a `jq` install and uninstall, with WinGet's record in both logs and no crash.
  - Kit, overall PASS on the Store build: 22 of 24. "App resources" failed only because of the test name (`resources.pri` has no map for it), and "Blocked executables" is optional as before. "General metadata correctness" now passes.
- [ ] **T33.** Tag a release, submit it, and confirm the Store updates the existing install with settings and logs kept. *(R7.6)*

### Amendment R8: shared runtime on GitHub (approved 2026-10-31)

- [x] **T34.** Build every MSIX on the shared runtime. *(R8.1, R8.3)*
  - Verify: the GitHub MSIX declares the framework dependency and holds no `Microsoft.ui.xaml.dll`; the portable zip still holds it and passes the start check; record the sizes.
  - Done 2026-10-31 on x64: the GitHub MSIX depends on `Microsoft.WindowsAppRuntime.2` 2.6.4.0, with 68.6 → 45.2 MB, unpacked 176 → 115.5 MB, the same as the Store build. The portable zip is 69.4 MB, keeps `Microsoft.ui.xaml.dll`, and opens its window with no crash. 197 tests pass. ARM64 is confirmed by the next tag's build.
- [x] **T35.** Update the README and `tools/release-notes.md`. Add a large Microsoft Store download badge at the top of the README, linking to the listing (Store ID `9MT37M7DBZRK`), as Amendment R6 planned once the listing was live. *(R8.2, R8.6)*
  - Verify: review against R8.2 and R8.6, after T36's answers are in. The badge opens the listing.
- [x] **T36.** On a PC without the runtime, such as Windows Sandbox: record what a user sees when the MSIX can't install, follow the documented steps, then do a search, an install and an uninstall. Run the portable zip there too. *(R8.3, R8.4)*
  - Verify: the open questions in the requirements are answered and recorded.
  - Done 2026-11-01 on x64 in Windows Sandbox, with the 1.0.6 test build signed by a throwaway certificate. Without the runtime, App Installer offers **Install**, then fails with "App Installer failed to install package dependencies", and PowerShell gives `0x80073CF3` naming `Microsoft.WindowsAppRuntime.2` 2.6.4.0. The 119 MB runtime installer then finishes in seconds, the MSIX installs, and `jq` installed and uninstalled. The portable app opens with no runtime installed.
  - Found, not caused by R8: on a PC without WinGet the app crashes at start (`0xc0000409` in `Microsoft.Management.Deployment.dll`). With `msstore` failing, every search fails with an internet message, in the portable app too: search only worked here after `winget source remove msstore`. Both are fixed by spec 011.
- ~~**T37.** Tag a release and update a real GitHub install over the previous version, with settings and logs kept. *(R8.5)*~~ *Dropped by R9: there's no GitHub MSIX any more.*

### Amendment R9: Microsoft Store only (approved 2026-11-01)

- [x] **T40.** Rewrite the notes of v1.0.2 to v1.0.5 as changelog only. *(R9.4)*
  - Done 2026-11-01, on the maintainer's request and ahead of review. The files stayed, because GitHub refuses to remove them (see the requirements' open questions).
- [x] **T41.** Mark the rows in "What amendment R9 replaces" and drop T37. Reword 010 R4.1 and T11. *(all)*
- [x] **T42.** `CHANGELOG.md`, with v1.0.2 to v1.0.5 and the unreleased work, and `tools/Get-Changelog.ps1`. *(R9.3)*
  - Verify: prints a version's section; fails on a missing or empty one.
- [x] **T43.** `Publish-Release.ps1` without the GitHub MSIX and `.cer`. Delete `Sign-Release.ps1`, `New-SigningCert.ps1`, `CartonStash.cer` and `release-notes.md`. *(R9.1, R9.6, R9.9)*
  - Verify: a local run leaves only the portable zip in `artifacts\` and the Store MSIX in `store\`; the portable app opens with no crash logged (R1.6).
  - The first run failed this check, on a bug already on `main`. See "Clean builds" in the design, and the log.
- [x] **T44.** `release.yml`: the two jobs in the design. *(R9.2, R9.3, R9.8, R9.9)*
  - Verify: review against R5.2 to R5.4; no secret, signing or attestation step is left. Checked for real by T46.
- [ ] **T45.** README, `SECURITY.md`, `CLAUDE.md` and the note in `SettingsPage.xaml`. *(R9.5, R9.6, R9.7)*
  - Verify: review; a fresh clone builds and runs from the README alone; the certificate removal command works.
  - Docs and the fresh build are done. Still to check: the certificate removal itself, as administrator, ideally in Windows Sandbox, and `winget install` from a PC without the app.
- [ ] **T46.** With T33's tag: the release has its changelog and no files, and the `store` artifact is there. *(R9.2, R9.9)*
- [ ] **T47.** Delete `SIGNING_PFX_BASE64` and `SIGNING_PFX_PASSWORD` from the `release` environment. *(R9.8)*
  - Verify: `gh secret list --env release` shows neither.
- [ ] **T48. Maintainer.** Decide the private key and carry that out (see the requirements' open questions). *(R5.11)*
- [x] **T49.** Remake v1.0.2 to v1.0.5 on tags `1.0.2` to `1.0.5` with the changelog and no files, the last one marked latest. *(R9.2, R9.4)*
  - Verify: `gh release view` shows the notes and no files, and each tag is on the same commit as its `v` tag.
  - Done 2026-11-01, on the maintainer's approval and ahead of review (see the log).
- [x] **T50. Maintainer.** Delete the releases of v1.0.3 to v1.0.5, keeping the tags, after T49. *(R9.4)*
  - Done 2026-11-01, with v1.0.2's before it. Read back: `gh release list` shows only `1.0.2` to `1.0.5`, `1.0.5` is latest, and every `v` tag remains.

## Amendment R10: .NET 11 (approved 2026-12-14)

- [x] **T51.** Try it first: install SDK 11.0.101 on the PC, add `global.json`, change the target, regenerate the lock files. *(R10.1, R10.2)*
  - Verify: Release build with no warnings; unit tests and live WinGet tests pass; `Publish-Release.ps1` builds x64 and ARM64. If WinUI or WinGet fails on .NET 11, stop and report (see Risks).
  - 2026-12-14: done. SDK 11.0.101 installed (hash matches Microsoft's). Release build: 0 warnings. 1,004 unit tests and 33 live WinGet tests pass. `Publish-Release.ps1` with `CI=true` builds x64 and ARM64. The lock files lose only `DependencyInjection.Abstractions`, now part of .NET.
- [x] **T52.** Read every `Dispose` the DI container calls, and fix any that can throw. Check that a damaged ZIP in `AppInstallerSetup` ends in a clear error. *(R10.1)*
  - Verify: review; a unit test with a damaged ZIP; the app closes in the VM with no crash logged.
  - 2026-12-14: no type in `src` implements `IDisposable` or `IAsyncDisposable`, so the container has nothing of ours to dispose. `AppInstallerSetup` already catches `InvalidDataException`; new test `Reports_a_damaged_dependency`. Closing: see T55.
- [x] **T53.** Runtime version check in `Publish-Release.ps1`. *(R10.3)*
  - Verify: prints 11.0.1 or later for all four builds; a build forced to runtime 11.0.0 fails.
  - 2026-12-14: done. All four builds print 11.0.1. With `TargetLatestRuntimePatch=false`: "Store MSIX x64 contains .NET 11.0.0, older than the SDK's 11.0.1." The same check refuses the released 1.7.1 package: it contains 10.0.15. The script now runs from the repo folder, because `global.json` is only found from there.
- [x] **T54.** `global-json-file` in `ci.yml` and `release.yml`; `dotnet-sdk` in `dependabot.yml`. *(R10.2, R10.4)*
  - Verify: the CI log shows SDK 11.0.101 or later in use, not just installed; CI passes; Dependabot accepts the config.
  - 2026-12-14: run 49394626267 passed: SDK 11.0.101 installed and `net11.0` output, 0 warnings, 1,005 unit tests. Dependabot reads its config from `main`, so that part is checked after merging (T57).
- [x] **T55.** Test VM, x64 Store MSIX on tester's desktop. *(R10.5)*
  - Verify, clean install: opens with no crash logged; search, install, update and uninstall work; a background check runs and is in the history.
  - Verify, update: v1.7.1 from `artifacts\store\1.7.1\` with changed settings, then this build over it: settings, logs and the check schedule are kept.
  - Install the Windows App Runtime that matches SDK 2.7.2 first if the VM's is older. Power the VM off afterwards.
  - 2026-12-14: **Pass.** VM at Windows build 26300.10251, WinGet 1.30, Windows App Runtime 2.7.2, local 1.7.2 build signed in the VM.
    Over v1.7.1 (runtime 10.0.15): settings, the log and both check tasks kept, and the app runs on .NET 11.0.1. Installed, Settings, Search and
    details open; jq uninstalled, installed and updated from 1.7.1 to 1.8.2. The background check ran on .NET 11.0.1 and is in the history.
    Clean install: opens, searches, lists and closes by itself. No crash or .NET error logged.
  - Not checked: ARM64 (built only), a PC without `x86-64-v2`, and the Store's own update.
- [x] **T56.** README, `CLAUDE.md`, constitution stack line, `CHANGELOG.md`, Store "What's new" text and the processor note. *(R10.6)*
- [ ] **T57.** After merging: GitHub's alerts for the .NET 10 runtimes close, and Dependabot shows `dotnet-sdk` with no config error. **Maintainer:** tag v1.7.2, approve the release, upload to Partner Center. *(R10.5)*

## Manual verification log

| Criterion | Date | Result | Notes |
|-----------|------|--------|-------|
| R1.1, R1.4 | 2026-10-30 | Pass | `Publish-Release.ps1 -Version 0.9.0`: signed x64 + arm64 MSIX (~91 MB each, "Successfully signed"), portable zips, `CartonStash.cer`, `SHA256SUMS.txt` |
| R1.5 | 2026-10-30 | Pass | Without the certificate trusted, install fails with 0x800B0109; after `Import-Certificate … LocalMachine\TrustedPeople` (needs admin) the MSIX installs |
| R1.2 | 2026-10-30 | Pass | Installed `Anthony.CartonStash 0.9.0.0` (publisher CN=Anthony); Start entry "CartonStash"; `Remove-AppxPackage` removed package, Start entry and data folder |
| R1.3 | 2026-10-30 | Pass | Launched from Start (runs from `C:\Program Files\WindowsApps\…`): Installed list "119 of 362", jqlang.jq installed and uninstalled from the packaged app |
| R3.2 | 2026-10-30 | Pass | Settings shows "CartonStash 0.9.0 · WinGet 1.29.380" |
| R4.1 | 2026-10-30 | Pass | Package `LocalState\settings.json` created with the portable settings (StartPage Updates); portable file unchanged |
| R2.1, R3.1 | 2026-10-30 | Pass | Tag v1.0.0 → release workflow built, signed and published 2 MSIX, 2 portable zips, CartonStash.cer, SHA256SUMS.txt |
| R1.1, R3.2 (CI build) | 2026-10-30 | Pass | Downloaded x64 MSIX: signature CN=Anthony valid, checksum matches SHA256SUMS.txt; installs as 1.0.0.0, Settings "CartonStash 1.0.0", WinGet search works, uninstalls cleanly |
| Single-file exe | 2026-10-30 | Rejected | 92 MB self-extracting exe crashes at start in Microsoft.UI.Xaml.dll (0xc000027b) |
| R5.12 | 2026-10-30 | Pass | With `CI=true`: Release build, unit tests, MSIX and portable for x64 and ARM64 all restore from the lock files. Changing a version in `Directory.Packages.props` fails with NU1004; the lock files are unchanged afterwards. No SDK-tied package in them, so the floating `10.0.x` is safe. CI itself not run yet |
| R5.5, R5.6, R5.1 | 2026-10-30 | Pass (local) | Real x64 build, throwaway key: `Publish-Release.ps1` leaves it unsigned with no checksums; `Sign-Release.ps1` signs the MSIX and the 3 portable binaries, each with a DigiCert timestamp; 525 files survive the re-zip; checksums match. *Corrected 2026-10-30:* this row also said the signed portable app starts. It didn't: the test only saw a live process, and the app had crashed (see the R1.6 row). Against `tools/CartonStash.cer` the script refuses: "is not signed with certificate 99EE…" |
| R5.11 (script) | 2026-10-30 | Pass | `New-SigningCert.ps1` with a throwaway key: only the PFX in the folder, one ACL rule, certificate store unchanged, `tools/CartonStash.cer` untouched. `.gitignore` covers `*.pfx.*`, `*.p12`, `*.pem`, `*.key`, `*.snk`, `.env.*`, and no tracked file is ignored. Moving the real key is T14 |
| R5.1–R5.4 (review) | 2026-10-30 | Pass | Parsed both workflows: all actions `actions/*` pinned to a full SHA, `persist-credentials: false` on every checkout, no `${{ }}` in any `run:`, secrets only in the `Sign` step, no `dotnet` in the job with the key. `v1';calc;'` is a legal git ref; the tag check rejects it, and `v1.2` and `v1.2.3-test` too |
| R5.11 (key) | 2026-10-30 | Pass | Maintainer saved the PFX and password in KeePass and checked the saved copy's thumbprint before deleting. Checked afterwards: `%USERPROFILE%\.cartonstash\` gone, no `CN=Anthony` certificate in `CurrentUser\My` or `LocalMachine\My`, no key files in Desktop, Downloads, Documents, Temp, OneDrive or `C:\dev`. Public entries remain in `TrustedPeople` |
| R5.2, R5.3, R5.12 (CI) | 2026-10-30 | Pass | First run on GitHub's runner, run 41070202520 on `4166d0e`: hardened `ci.yml` green, restore from the lock files, build, 170 unit tests |
| R5.8 | 2026-10-30 | Pass | `(Get-PfxCertificate tools\CartonStash.cer).Thumbprint` prints the thumbprint in the README, `SECURITY.md` and release notes; the file's SHA-256 equals the v1.0.0 release asset |
| R5.2, R5.7 (T11b) | 2026-10-30 | Pass | `v1.0.1`, run 41080898080: `build` and `release` passed and the release was published; `attest` failed only with "Feature not available for user-owned private repositories" |
| R1.4, R1.6 | 2026-10-30 | Fail, fixed | The `v1.0.1` portable zip crashes at start (`0xc000027b` in `Microsoft.UI.Xaml.dll`) because publish left out `CartonStash.pri`. The `v1.0.0` file list had no such file either, and the zip was never launched before. `v1.0.1` is immutable, so the fix ships as `v1.0.2`. Local test: without the setting no window and a crash; with it the window "CartonStash" opens and no crash is logged. The installed `v1.0.1` MSIX opened its window with no crash |
| R1.4, R1.6 (T18) | 2026-10-30 | Pass (local) | `Publish-Release.ps1` with `CI=true`: the zip has `CartonStash.pri`, the app opens its window "CartonStash", no crash logged, and the MSIX still has `resources.pri`. A copy without the setting stops at the guard and produces no zip. ARM64 can't be run here |
| R1.6, R5.1–R5.6, R5.8 (T16) | 2026-10-30 | Pass | `v1.0.2`, run 41083988419: `build` and `release` passed, secrets seen only by `release`, log has no key material, private address or personal path. Downloaded files: all 6 present, checksums match, `.cer` matches the repo, both MSIX and all 6 portable binaries signed with `99EE…` and timestamped, version 1.0.2.0. x64 portable zip opens its window with no crash logged; ARM64 can't be run here |
| R5.9, R5.10, R5.13 (T15b) | 2026-10-30 | Pass | Repo public 2026-10-30. Read back with `gh api`: required reviewer and `v*` tag limit on `release`, rulesets on `main` and `v*` tags, secret scanning with push protection, private reporting, approval for outside contributors. The maintainer added both secrets to `release` from KeePass, and the repository-level ones were then deleted. The next release is the first to use them |
| R5.7 (T17) | 2026-10-30 | Pass | Re-ran only the `attest` job of run 41083988419: passed. `gh attestation verify` passes on the x64 MSIX, x64 portable zip and `SHA256SUMS.txt`, and rejects a changed file |
| R5.3, R5.9, R5.10, R5.13 (T15a) | 2026-10-30 | Pass | Tried every setting on the private repo. Read back with `gh api`: Actions `selected`, GitHub-owned only; security updates on; immutable releases on; `release` environment limited to `v*` tags. Refused: required reviewer, rulesets, secret scanning, private reporting, outside-contributor approval (T15b) |
| Repo recreated | 2026-10-30 | Done | Fresh repo at the same URL with history rewritten to the GitHub noreply address, so the personal address isn't published. `v1.0.0` and its release stayed in the old repo, so the first release here is `v1.0.1`. Commit SHAs and run IDs earlier in this log refer to the old repo |
| R9.4 (T40) | 2026-11-01 | Pass | `gh release edit --notes-file` on v1.0.2 to v1.0.5. Read back: each body matches its text and has no install steps; titles unchanged, each still immutable with its 6 files, latest still v1.0.5 |
| Immutable files | 2026-11-01 | Refused | `gh release delete-asset v1.0.2 CartonStash.cer`: HTTP 422, "Cannot delete asset from an immutable release". The file is still there. Only this one was tried |
| Remake test | 2026-11-01 | Inconclusive | `gh release create v1.0.1 --verify-tag --draft` was accepted on the tag whose immutable release was deleted. It wasn't published, because that would add a public release nobody asked for, so it doesn't show that publishing works. The empty draft was then removed |
| Remake on the same tag | 2026-11-01 | Refused | The maintainer deleted v1.0.2's release; the tag remains. `gh release create v1.0.2 --verify-tag`: HTTP 422, "tag_name was used by an immutable release". Nothing else changed |
| R9.4 (T49) | 2026-11-01 | Pass | Created `1.0.2` to `1.0.5` with `gh release create --target <sha>`. Read back: each has 0 files, its notes match, and it's immutable and on the same commit as its `v` tag. Latest is `1.0.5`. No workflow ran. They show 2026-11-01 as the publish date. The first try was blocked by the app's permission check, and went through after the maintainer approved the new tags |
| R9.3 (T42) | 2026-11-01 | Pass | `Get-Changelog.ps1` prints 1.0.2 to 1.0.6, with or without the `v`, and the last section of a file. Its text matches the four live releases, headings aside. A missing version and an empty section each stop it with a clear message, and a failure exits 1 |
| R1.6, R9.6 (T43) | 2026-11-01 | Fail, fixed | First run, Store MSIX then portable: no window, `0xc000027b` in `Microsoft.UI.Xaml.dll`, `CartonStash.pri` 39 KB against 2.4 MB in a Debug build. The MSIX build's empty `pri.resfiles` was reused. `main`'s own script gives the same crash (x64, 39,344 bytes), so R9 didn't cause it; v1.0.5's zip is the good size, 72.8 MB, not the broken 72.2 MB. Fixed with a clean build each time and a stronger guard (see design) |
| R1.6, R9.1, R9.6, R9.9 (T43) | 2026-11-01 | Pass (x64) | After the fix, `Publish-Release.ps1 -Version 1.0.6 -Runtimes win-x64` with `CI=true`: `artifacts\` has only the zip, 2.4 MB `CartonStash.pri`, and the app opens its window "CartonStash" with no crash logged. `store\` has only the MSIX: 45.2 MB, Store identity, version 1.0.6.0, unsigned, shared runtime. `Package.appxmanifest` is unchanged. 355 unit tests pass. The MSIX wasn't installed: T33 does that. ARM64 is confirmed by the next tag's build |
| R5.2–R5.4, R9.8, R9.9 (T44) | 2026-11-01 | Pass (review) | Text checks on `release.yml`: no `secrets.`, signing or attestation, no `${{ }}` inside `run:`, all 4 actions pinned to a full SHA, `persist-credentials: false` on both checkouts, `release` environment kept. Not parsed by a YAML tool, because none is on this PC. The change is small and read as a diff. Its first real run is T46 |
| R9.5, R9.6, R9.7 (T45) | 2026-11-01 | Partial | `winget show --id 9MT37M7DBZRK --source msstore` finds the listing. From a fresh worktree, `dotnet build` gives no warnings or errors, and `dotnet run` opens its window with no crash logged. The removal command's selection finds exactly the 1 certificate on this PC. The removal itself wasn't run, because it changes this PC's trusted certificates |
| v1.0.1 release | 2026-11-01 | Note | `gh release view v1.0.1` says "release not found"; the tag remains. So `v1.0.2` is the oldest release page, and the design's rollout note that `v1.0.1` stays published is out of date |
