using Microsoft.Management.Deployment;
using CartonStash.Core.Models;
using CartonStash.Core.Services;

namespace CartonStash.Core.Tests;

public class WinGetErrorMessageTests
{
    [Theory] // R3.4: readable messages, never a raw HRESULT
    [InlineData(ConnectResultStatus.CatalogError, "internet connection")]
    [InlineData(ConnectResultStatus.SourceAgreementsNotAccepted, "Settings")]
    public void Connect_failures_are_readable(ConnectResultStatus status, string expected)
    {
        Assert.Contains(expected, WinGetPackageService.DescribeConnectFailure(status));
    }

    [Theory]
    [InlineData(FindPackagesResultStatus.CatalogError, "internet connection")]
    [InlineData(FindPackagesResultStatus.BlockedByPolicy, "policy")]
    [InlineData(FindPackagesResultStatus.InternalError, "InternalError")]
    public void Find_failures_are_readable(FindPackagesResultStatus status, string expected)
    {
        Assert.Contains(expected, WinGetPackageService.DescribeFindFailure(status));
    }

    [Theory] // 003 R5.2, 004 NoApplicableUpgrade
    [InlineData(InstallResultStatus.Ok, OperationResult.Succeeded, "Installed successfully")]
    [InlineData(InstallResultStatus.DownloadError, OperationResult.Failed, "download failed")]
    [InlineData(InstallResultStatus.InstallError, OperationResult.Failed, "error code 1603")]
    [InlineData(InstallResultStatus.BlockedByPolicy, OperationResult.Failed, "group policy")]
    [InlineData(InstallResultStatus.NoApplicableInstallers, OperationResult.Failed, "No installer for this PC")]
    [InlineData(InstallResultStatus.NoApplicableUpgrade, OperationResult.Failed, "No applicable update")]
    [InlineData(InstallResultStatus.PackageAgreementsNotAccepted, OperationResult.Failed, "license agreement")]
    [InlineData(InstallResultStatus.InternalError, OperationResult.Failed, "InternalError")]
    public void Install_results_are_readable(InstallResultStatus status, OperationResult result, string expected)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, status, 1603, false, InstallScope.Any);

        Assert.Equal(result, outcome.Result);
        Assert.Contains(expected, outcome.Message);
    }

    [Theory] // 002 R6.5: uninstall the row's own program; install / upgrade by WinGet ID
    [InlineData(OperationKind.Uninstall, "MSIX-WSL-3.0.4.0", true)]
    [InlineData(OperationKind.Uninstall, null, false)]
    [InlineData(OperationKind.Upgrade, "ARP-WSL-Update", false)]
    [InlineData(OperationKind.Install, null, false)]
    public void Uninstall_targets_the_installed_entry_when_known(OperationKind kind, string? installedId, bool expected)
    {
        var package = new PackageInfo("Microsoft.WSL", "WSL", "3.0.4.0", "2.7.14", "winget") { InstalledId = installedId };

        Assert.Equal(expected, WinGetPackageInstaller.UninstallsInstalledEntry(kind, package));
    }

    [Theory] // 003 R1.2: the row's source, never the same ID from another one
    [InlineData("winget", "winget", true)]
    [InlineData("winget", "other", false)]
    [InlineData("winget", null, false)]
    [InlineData("", "other", true)]
    [InlineData(null, "other", true)]
    public void Only_the_requested_source_counts(string? requested, string? actual, bool expected)
    {
        Assert.Equal(expected, CatalogConnection.IsFromSource(requested, actual));
    }

    [Fact] // 003 R5.3
    public void Restart_required_is_a_success_that_says_so()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.Ok, 0, true, InstallScope.Any);

        Assert.Equal(OperationResult.SucceededRestartRequired, outcome.Result);
        Assert.Equal("Updated. Restart your PC to finish.", outcome.Message);
    }

    [Fact] // 003 R5.2: seen live with JernejSimoncic.Wget (host served HTML instead of the exe)
    public void Hash_mismatch_is_not_blamed_on_the_connection()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.DownloadError, 0, false,
            InstallScope.Any, WinGetPackageInstaller.HashMismatch);

        Assert.Contains("checksum", outcome.Message);
        Assert.DoesNotContain("internet", outcome.Message);
    }

    [Fact] // 006: wrong scope hints at Settings
    public void No_installer_for_a_chosen_scope_suggests_changing_it()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.NoApplicableInstallers, 0, false, InstallScope.User);

        Assert.Contains("changing it in Settings", outcome.Message);
    }

    [Theory] // BR-23 (006 R2.1): the scope setting applies to updates too
    [InlineData(InstallScope.User, "No installer for this PC with the selected install scope. Try changing it in Settings.")]
    [InlineData(InstallScope.Any, "No applicable update for this PC.")]
    public void No_applicable_update_names_the_scope_setting_when_one_is_set(InstallScope scope, string message)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.NoApplicableUpgrade, 0, false, scope);

        Assert.Equal(message, outcome.Message);
    }

    [Theory]
    [InlineData(UninstallResultStatus.Ok, OperationResult.Succeeded, "Uninstalled successfully")]
    [InlineData(UninstallResultStatus.UninstallError, OperationResult.Failed, "error code 0x80070005")]
    [InlineData(UninstallResultStatus.BlockedByPolicy, OperationResult.Failed, "group policy")]
    public void Uninstall_results_are_readable(UninstallResultStatus status, OperationResult result, string expected)
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(status, 0x80070005, false);

        Assert.Equal(result, outcome.Result);
        Assert.Contains(expected, outcome.Message);
    }

    [Theory] // 003 R7.1
    [InlineData(OperationKind.Install, 0x8A150101u, "Claude Code is running, so it couldn't be installed. Close it, then press Retry.")]
    [InlineData(OperationKind.Upgrade, 0x8A150103u, "Claude Code is running, so it couldn't be updated. Close it, then press Retry.")]
    [InlineData(OperationKind.Upgrade, 0x8A150111u,
        "Claude Code is in use by another program, so it couldn't be updated. Close that program, then press Retry.")]
    public void In_use_codes_ask_to_close_the_program(OperationKind kind, uint code, string expected)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(kind, InstallResultStatus.InstallError, 2316632067, false, InstallScope.Any,
            unchecked((int)code), "Claude Code");

        Assert.Equal(OperationResult.Failed, outcome.Result);
        Assert.Equal(expected, outcome.Message);
    }

    [Theory] // 003 R7.1
    [InlineData(0x8A150101u, "Claude Code is running, so it couldn't be uninstalled. Close it, then press Retry.")]
    [InlineData(0x8A150111u, "Claude Code is in use by another program, so it couldn't be uninstalled. Close that program, then press Retry.")]
    public void In_use_codes_ask_to_close_the_program_on_uninstall(uint code, string expected)
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1, false, unchecked((int)code), "Claude Code");

        Assert.Equal(expected, outcome.Message);
    }

    [Fact] // 003 R7.2: the update seen on 2026-11-06, with claude.exe running
    public void Portable_update_names_the_running_file()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 2316632067, false,
            InstallScope.Any, WinGetPackageInstaller.PortableInstallFailed, "Claude Code", ["claude.exe"]);

        Assert.Equal(OperationResult.Failed, outcome.Result);
        Assert.Equal("Claude Code is running (claude.exe), so it couldn't be updated. Close it, then press Retry.", outcome.Message);
    }

    [Fact] // 003 R7.2
    public void Portable_uninstall_names_every_running_file()
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1, false,
            WinGetPackageInstaller.PortableUninstallFailed, "Tools", ["a.exe", "b.exe"]);

        Assert.Equal("Tools is running (a.exe, b.exe), so it couldn't be uninstalled. Close it, then press Retry.", outcome.Message);
    }

    [Theory] // 003 R7.3: nothing found, so today's message
    [InlineData(false)]
    [InlineData(true)]
    public void Portable_failure_without_a_running_file_keeps_the_error_code(bool emptyList)
    {
        var install = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 2316632067, false,
            InstallScope.Any, WinGetPackageInstaller.PortableInstallFailed, "Claude Code", emptyList ? [] : null);
        var uninstall = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1, false,
            WinGetPackageInstaller.PortableUninstallFailed, "Claude Code", emptyList ? [] : null);

        Assert.Equal("The installer failed with error code 0x8A150003.", install.Message);
        Assert.Equal("The uninstaller failed with error code 1.", uninstall.Message);
    }

    [Fact] // 003 R7.3: running files only count after a portable failure
    public void Running_files_alone_change_nothing()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 1603, false,
            InstallScope.Any, 0, "Claude Code", ["claude.exe"]);

        Assert.Equal("The installer failed with error code 1603.", outcome.Message);
    }

    [Fact] // 003 R7.1: a name is always shown, even when the row has none
    public void In_use_message_without_a_name_says_the_package()
    {
        Assert.StartsWith("The package is running",
            WinGetPackageInstaller.InUseMessage(OperationKind.Upgrade, WinGetPackageInstaller.PackageInUse, "", null));
    }

    [Fact] // 003 R7.5: the log keeps WinGet's codes as they are (the Claude Code log of 2026-11-06)
    public void Details_are_unchanged_for_an_in_use_failure()
    {
        var details = WinGetPackageInstaller.FormatDetails("InstallError", 2316632067,
            new System.Runtime.InteropServices.COMException("", WinGetPackageInstaller.PortableInstallFailed));

        Assert.Equal("WinGet status: InstallError\nInstaller exit code: 2316632067\nExtended error: 0x8A150052", details);
    }

    private sealed class FakeRunningPrograms(Func<string, IReadOnlyList<string>> find) : IRunningPrograms
    {
        public List<string> Asked { get; } = [];

        public IReadOnlyList<string> FileNamesIn(string folder)
        {
            Asked.Add(folder);
            return find(folder);
        }
    }

    private const string ClaudeFolder = @"C:\Users\t\AppData\Local\Microsoft\WinGet\Packages\Anthropic.ClaudeCode_Microsoft.Winget.Source_8wekyb3d8bbwe";

    [Theory] // 003 R7.2: both portable codes look in the install folder
    [InlineData(0x8A150052u)]
    [InlineData(0x8A150057u)]
    public void Running_files_come_from_the_install_folder(uint code)
    {
        var programs = new FakeRunningPrograms(_ => ["claude.exe"]);

        var files = WinGetPackageInstaller.RunningFilesAfter(unchecked((int)code), () => ClaudeFolder, programs);

        Assert.Equal(["claude.exe"], files);
        Assert.Equal([ClaudeFolder], programs.Asked);
    }

    [Theory] // 003 R7.2: any other result reads nothing
    [InlineData(0u)]
    [InlineData(0x8A150003u)]
    [InlineData(0x8A150101u)]
    public void Running_files_fallback_reads_nothing_after_other_codes(uint code)
    {
        var programs = new FakeRunningPrograms(_ => ["claude.exe"]);
        var folderRead = false;

        var files = WinGetPackageInstaller.RunningFilesAfter(unchecked((int)code), () => { folderRead = true; return ClaudeFolder; }, programs);

        Assert.Null(files);
        Assert.False(folderRead);
        Assert.Empty(programs.Asked);
    }

    [Theory] // 003 R7.3: no folder
    [InlineData(null)]
    [InlineData("")]
    public void Running_files_fallback_without_a_folder(string? folder)
    {
        var programs = new FakeRunningPrograms(_ => ["claude.exe"]);

        Assert.Null(WinGetPackageInstaller.RunningFilesAfter(WinGetPackageInstaller.PortableInstallFailed, () => folder, programs));
        Assert.Empty(programs.Asked);
    }

    [Fact] // 003 R7.3: a COM error reading the folder, or the process list throwing, gives today's message
    public void Running_files_fallback_when_a_read_throws()
    {
        var throwing = new FakeRunningPrograms(_ => throw new InvalidOperationException("process list"));

        Assert.Null(WinGetPackageInstaller.RunningFilesAfter(WinGetPackageInstaller.PortableInstallFailed,
            () => throw new System.Runtime.InteropServices.COMException("gone"), new FakeRunningPrograms(_ => ["claude.exe"])));
        Assert.Null(WinGetPackageInstaller.RunningFilesAfter(WinGetPackageInstaller.PortableInstallFailed, () => ClaudeFolder, throwing));

        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 2316632067, false,
            InstallScope.Any, WinGetPackageInstaller.PortableInstallFailed, "Claude Code",
            WinGetPackageInstaller.RunningFilesAfter(WinGetPackageInstaller.PortableInstallFailed, () => ClaudeFolder, throwing));
        Assert.Equal("The installer failed with error code 0x8A150003.", outcome.Message);
    }

    [Fact] // 003 R7.3: nothing running from the folder
    public void Running_files_fallback_when_nothing_runs()
    {
        var files = WinGetPackageInstaller.RunningFilesAfter(WinGetPackageInstaller.PortableInstallFailed, () => ClaudeFolder,
            new FakeRunningPrograms(_ => []));

        Assert.NotNull(files);
        Assert.Empty(files);
    }

    [Theory] // 004 R6.1: WinGet's Ok, then its installed list read again
    [InlineData(true, OperationResult.SucceededAppRestartRequired, "Restart CartonStash to finish")]
    [InlineData(false, OperationResult.Succeeded, "Updated successfully.")]
    [InlineData(null, OperationResult.Succeeded, "Updated successfully.")]
    public void App_Installer_update_waits_for_a_restart_while_the_old_version_is_installed(bool? stillInstalled, OperationResult result, string message)
    {
        var ok = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.Ok, 0, false, InstallScope.Any) with { Details = "WinGet status: Ok" };

        var outcome = WinGetPackageInstaller.AfterAppInstallerUpdate(ok, stillInstalled);

        Assert.Equal(result, outcome.Result);
        Assert.Contains(message, outcome.Message);
        Assert.DoesNotContain(stillInstalled == true ? "successfully" : "Restart CartonStash", outcome.Message);
        Assert.Equal("WinGet status: Ok", outcome.Details);
    }

    private static string? Describe(int hresult) => hresult == unchecked((int)0x80070005) ? "Access is denied." : null;

    [Theory] // 013 R1.1: no exit code, so WinGet's error is shown instead of "error code 0"
    [InlineData(OperationKind.Install, "The install failed")]
    [InlineData(OperationKind.Upgrade, "The update failed")]
    public void An_install_error_without_exit_code_shows_WinGets_error(OperationKind kind, string start)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(kind, InstallResultStatus.InstallError, 0, false, InstallScope.Any,
            unchecked((int)0x80070005), "EA app", describe: Describe);

        Assert.Equal(OperationResult.Failed, outcome.Result);
        Assert.Equal($"{start}: WinGet reported \"Access is denied.\" (0x80070005).", outcome.Message);
        Assert.DoesNotContain("error code 0", outcome.Message);
    }

    [Fact] // 013 R1.1: WinGet's own codes have no description
    public void Without_a_description_the_code_is_shown_alone()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 0, false, InstallScope.Any,
            unchecked((int)0x8A150006), "EA app", describe: Describe);

        Assert.Equal("The update failed: WinGet reported error 0x8A150006.", outcome.Message);
    }

    [Fact] // 013 R1.1
    public void A_describer_that_throws_falls_back_to_the_code()
    {
        var message = WinGetPackageInstaller.NoExitCodeMessage(OperationKind.Install, unchecked((int)0x80070005), "A",
            _ => throw new InvalidOperationException());

        Assert.Equal("The install failed: WinGet reported error 0x80070005.", message);
    }

    [Fact] // 013 R1.1, for uninstalls
    public void An_uninstall_error_without_exit_code_shows_WinGets_error()
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 0, false,
            unchecked((int)0x80070005), "EA app", describe: Describe);

        Assert.Equal("The uninstall failed: WinGet reported \"Access is denied.\" (0x80070005).", outcome.Message);
    }

    [Theory] // 013 R1.2: a program WinGet needed wasn't found (the EA app's missing uninstaller, 2026-11-05 to 07); 020 R5 withdrawn
    [InlineData(OperationKind.Upgrade, unchecked((int)0x800401F5), "to update EA app: it wasn't found (0x800401F5)")]
    [InlineData(OperationKind.Install, unchecked((int)0x80070002), "to install EA app: it wasn't found (0x80070002)")]
    public void A_missing_program_says_so(OperationKind kind, int extendedError, string expected)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(kind, InstallResultStatus.InstallError, 0, false, InstallScope.Any,
            extendedError, "EA app", describe: Describe);

        Assert.Contains("WinGet couldn't start a program needed " + expected, outcome.Message);
        Assert.Contains("Repairing or reinstalling EA app from its publisher may fix this.", outcome.Message);
    }

    [Fact] // 013 R1.2, for uninstalls
    public void A_missing_uninstaller_says_so()
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 0, false,
            unchecked((int)0x800401F5), "EA app", describe: Describe);

        Assert.StartsWith("WinGet couldn't start a program needed to uninstall EA app", outcome.Message);
    }

    [Fact] // 013 R1.3: a real exit code keeps today's message
    public void A_real_exit_code_keeps_the_usual_message()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 1603, false, InstallScope.Any,
            unchecked((int)0x800401F5), "EA app", describe: Describe);

        Assert.Equal("The installer failed with error code 1603.", outcome.Message);
    }

    [Fact] // 013 R1.3: the in-use messages (003 R7) still come first
    public void In_use_still_comes_first_without_exit_code()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 0, false, InstallScope.Any,
            WinGetPackageInstaller.PackageInUse, "EA app", describe: Describe);

        Assert.Contains("is running", outcome.Message);
    }

    [Fact] // 013 R1.1: no extended error either: today's message
    public void No_extended_error_keeps_the_usual_message()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.InstallError, 0, false, InstallScope.Any,
            0, "A", describe: Describe);

        Assert.Equal("The installer failed with error code 0.", outcome.Message);
    }

    [Theory] // 013 R3.1: Miniconda3, 2026-11-03 to 07, reported as CatalogError
    [InlineData(InstallResultStatus.CatalogError)]
    [InlineData(InstallResultStatus.InstallError)]
    public void An_update_denied_in_place_says_what_to_do(InstallResultStatus status)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, status, 0, false, InstallScope.Any,
            WinGetPackageInstaller.UpgradeNotSupported, "Miniconda3");

        Assert.Equal(OperationResult.Failed, outcome.Result);
        Assert.False(outcome.Retryable);
        Assert.Equal("Miniconda3 can't be updated in place: its publisher asks for it to be uninstalled first. "
            + "To get the new version, uninstall it, then install it again. Uninstall, then update does both.", outcome.Message); // 020 R1.3
        Assert.True(outcome.OffersUninstallFirst); // 020 R1.1
        Assert.DoesNotContain("internet", outcome.Message);
    }

    [Fact] // 013 R4.2: other catalog errors keep the internet message, and Retry
    public void Other_catalog_errors_keep_the_internet_message()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.CatalogError, 0, false, InstallScope.Any,
            unchecked((int)0x80072EE7), "A");

        Assert.Contains("internet connection", outcome.Message);
        Assert.True(outcome.Retryable);
    }

    [Fact] // 013 R3.1 is for updates only
    public void An_install_with_that_code_is_not_called_an_update()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.CatalogError, 0, false, InstallScope.Any,
            WinGetPackageInstaller.UpgradeNotSupported, "A");

        Assert.DoesNotContain("in place", outcome.Message);
        Assert.True(outcome.Retryable);
    }

    // --- 013 R5: an MSIX refused because a different copy of that version was already on the PC (0x80073CFB)

    private const uint PackageAlreadyExists = 0x80073CFB;

    private const int AlreadyInstalled = unchecked((int)0x8A15010D);

    [Fact] // R5.1, R5.2: Intelligent Terminal, the maintainer's PC, 2026-12-18
    public void A_leftover_copy_says_what_happened_and_what_to_do()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, PackageAlreadyExists, false,
            InstallScope.Any, AlreadyInstalled, "Intelligent Terminal", targetVersion: "0.3.3491.0");

        Assert.Equal("Windows refused Intelligent Terminal 0.3.3491.0: a different copy of that same version was already on this PC, "
            + "left by an earlier install or update that didn't finish. WinGet removed that copy afterwards, so Retry should get past this. "
            + "Close Intelligent Terminal first: Windows finishes the update only while Intelligent Terminal isn't running.", outcome.Message);
        Assert.Equal(OperationResult.Failed, outcome.Result);
        Assert.True(outcome.Retryable); // R5.3
    }

    [Fact] // R5.1: an install, no version known
    public void An_install_without_a_version_says_the_install()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.InstallError, PackageAlreadyExists, false,
            InstallScope.Any, AlreadyInstalled, "Intelligent Terminal");

        Assert.StartsWith("Windows refused Intelligent Terminal: a different copy of the version it was installing was already on this PC", outcome.Message);
        Assert.Contains("Windows finishes the install only while", outcome.Message);
    }

    [Fact] // R5.1: a name that already carries the version doesn't repeat it (020 T11's rule)
    public void A_name_with_the_version_is_not_repeated()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, PackageAlreadyExists, false,
            InstallScope.Any, AlreadyInstalled, "Tool 2.0 (x64)", targetVersion: "2.0");

        Assert.StartsWith("Windows refused Tool 2.0 (x64): a different copy", outcome.Message);
    }

    [Fact] // design: before going back's arm, whose advice to uninstall first doesn't fit
    public void Going_back_with_that_code_gets_the_leftover_message()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Install, InstallResultStatus.InstallError, PackageAlreadyExists, false,
            InstallScope.Any, AlreadyInstalled, "Tool", goingBackTo: "1.0", installedVersion: "2.0");

        Assert.StartsWith("Windows refused Tool 1.0: a different copy of that same version", outcome.Message);
        Assert.False(outcome.OffersUninstallFirst);
    }

    [Fact] // R5.4: only the measured code
    public void Another_msix_code_keeps_the_usual_message()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 0x80073CF0, false,
            InstallScope.Any, AlreadyInstalled, "Tool", targetVersion: "2.0");

        Assert.Equal("The installer failed with error code 0x80073CF0.", outcome.Message);
    }

    // --- 003 R8.4: WinGet couldn't uninstall the installed version (0x8A150030)

    private const int UninstallCommandFailed = unchecked((int)0x8A150030);

    [Theory] // the VM: Pandoc's update from the Updates page said "The installer failed with error code 1603."
    [InlineData(1603u)]
    [InlineData(1730u)]
    public void An_update_whose_uninstall_failed_says_so_with_the_admin_hint_R8_4(uint code)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, code, false, InstallScope.Any,
            UninstallCommandFailed, "Pandoc", installedVersion: "3.12");

        Assert.Equal($"WinGet couldn't uninstall Pandoc 3.12 (exit code {code}). Pandoc may be installed for all users, which needs "
            + "administrator rights. Retry, and accept Windows' prompt if it appears.", outcome.Message);
        Assert.DoesNotContain("installer failed", outcome.Message);
        Assert.True(outcome.Retryable);
    }

    [Fact]
    public void An_uninstall_that_failed_says_so_too_R8_4()
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1603, false, UninstallCommandFailed, "Pandoc",
            installedVersion: "3.12");

        Assert.StartsWith("WinGet couldn't uninstall Pandoc 3.12 (exit code 1603). Pandoc may be installed for all users", outcome.Message);
        Assert.True(outcome.Retryable);
    }

    [Fact] // the prompt was offered already: no hint
    public void After_a_Default_mode_run_there_is_no_hint_R8_4()
    {
        var update = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 1603, false, InstallScope.Any,
            UninstallCommandFailed, "Pandoc", installedVersion: "3.12", mode: OperationMode.DefaultForAllUsersMsi);
        var uninstall = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1730, false, UninstallCommandFailed, "Pandoc",
            installedVersion: "3.12", mode: OperationMode.DefaultForAllUsersMsi);

        Assert.Equal("WinGet couldn't uninstall Pandoc 3.12 (exit code 1603).", update.Message);
        Assert.Equal("WinGet couldn't uninstall Pandoc 3.12 (exit code 1730).", uninstall.Message);
    }

    [Theory] // another exit code: what happened, without guessing the cause (P1)
    [InlineData(1605u, "WinGet couldn't uninstall Pandoc 3.12 (exit code 1605).")]
    [InlineData(2147942405u, "WinGet couldn't uninstall Pandoc 3.12 (exit code 0x80070005).")]
    public void Other_exit_codes_get_no_hint_R8_4(uint code, string message)
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, code, false, InstallScope.Any,
            UninstallCommandFailed, "Pandoc", installedVersion: "3.12");

        Assert.Equal(message, outcome.Message);
    }

    [Fact] // no installed version known: the name alone
    public void Without_a_version_the_name_alone_R8_4()
    {
        var outcome = WinGetPackageInstaller.MapUninstallResult(UninstallResultStatus.UninstallError, 1605, false, UninstallCommandFailed, "Pandoc");

        Assert.Equal("WinGet couldn't uninstall Pandoc (exit code 1605).", outcome.Message);
    }

    [Fact] // 003 R7 still wins: the program is running
    public void In_use_still_comes_first_R8_4()
    {
        var outcome = WinGetPackageInstaller.MapInstallResult(OperationKind.Upgrade, InstallResultStatus.InstallError, 1603, false, InstallScope.Any,
            unchecked((int)0x8A150101), "Pandoc", installedVersion: "3.12");

        Assert.StartsWith("Pandoc is running", outcome.Message);
    }
}
