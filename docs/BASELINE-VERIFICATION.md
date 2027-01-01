# Baseline verification

Verified on the development Windows machine on 2027-01-01. This run did not install a driver, register an administrator task, modify certificate trust or replace the currently installed application.

The complete managed solution built in Release with zero warnings and zero errors using .NET SDK 10.0.405.

The following nine verification projects passed.

- Auralis.StartupAudioVerification with 37 checks
- Auralis.ElevatedStartupVerification with 12 checks
- Auralis.DriverRecoveryUiVerification with 25 checks
- Auralis.DeviceSettingsUiVerification with 32 checks
- Auralis.Verification with 41 checks
- Auralis.DspVerification with 66 checks
- Auralis.NetworkVerification
- Auralis.SessionsVerification
- Auralis.BusRoutingVerification

Verify-CustomPatch.ps1 passed all 24 simulated install and update scenarios.

The separate local configuration tool passed simulated attachment selection, export, generated-data matching, reconfiguration backup, cancellation and compilation with the optional local generated source. Its UI dialogs and final installer build were replaced with harmless fixtures. The independent production installer build below exercised the real packaging path without personal commands.

The local administrator startup tool passed PowerShell parsing, task-action and principal checks, battery and lifetime settings, custom-path handling and registration/removal plan checks. No actual registration was performed in this run.

The new test-signed installer passed its read-only archive verification. GPLv3, retained upstream notices and the complete first-party corresponding-source archive were present. The archive hash matched package metadata and the source archive contained 570 files. No signing private keys, local configuration tools or personal commands were included.

The validation installer SHA256 is 13558DB496C33D6C081C84372333211EF35DBB280B7C7CA7AFAA83EB351C4CA5. The user's original reference installer remains unchanged and has SHA256 3DFC5B78E4786A4B9C0833A30BD4A1F31B8449094C850CD4A826A41E54B76DEA.

The original third-party driver sources retain their existing whitespace and copyright notices. Windows restart, sleep/resume, other hardware and other supported Windows releases were not newly tested in this workspace initialization.

## Local source selection and version confirmation

The independent tool extension passed on Windows PowerShell 5.1. Directory discovery passed 31 checks covering descendant-only traversal, nested roots, directory links, Auralis identity, multiple source versions, legacy layout, malformed XML and unknown or dynamic version declarations.

The local tool passed 62 checks covering source selection and version confirmation before attachment and command dialogs, single and multiple matches, cancellation without writes, preservation of the unselected source tree, configuration backups, modern and legacy exports, and generated-source compilation with zero warnings or errors. WinForms controls and selection events were real; modal input and the installer build used harmless fixtures. Existing personal commands were not executed.

The original 24 simulated installation and update scenarios also passed. A read-only check through the CMD entry found both real source copies in the workspace, each declaring version 0.4.0. These changes did not modify runtime hook code, the earlier working copy or the installed application.

## Version 1.0.0 installer and update verification

Version 1.0.0 adds optional administrator login startup registration to setup. The managed solution and final installer build passed with no warnings or errors. The following checks passed using Windows PowerShell 5.1 and .NET 10.

| Verification | Passed checks |
| --- | ---: |
| Administrator registration, rollback, disabled preference and version defaults | 44 |
| In-place update and exact file rollback, including a harmless configured-command package | 163 |
| Interrupted update recovery | 179 |
| Existing simulated installation/update hook scenarios | 24 |
| Installer backend and native process wrapper | 59 |
| Local source discovery, identity and versions | 31 |
| Local configuration/export workflow and generated-source compilation | 62 |
| Login audio startup | 37 |
| Startup command selection | 12 |
| Driver recovery presentation | 25 |
| Final offline EXE/archive/transport/WPF checks | 116 |
| Real checkbox default, opt-in and original-user identity | 6 |

The local standalone administrator tool's definition and plan checks also passed. A read-only ACL check accepted the installed Program Files tree. UI snapshots caught a split-token administrator detection issue; setup and the standalone tool now query token elevation type instead of assuming the administrator SID appears in WindowsIdentity.Groups. The final opt-in UI check passed under the actual unelevated administrator account.

Task scheduling and user-registry writes were simulated. Update tests used real temporary filesystem operations with mocked driver, registry and process boundaries. The configured-command update test only wrote a harmless stage trace and exited 1, proving before command, existing-device update, readiness check and after command order without running personal commands. User profile and shared settings bytes were retained.

The final validation EXE is Auralis-Setup-1.0.0-TestSigned-x64.exe, SHA256 D5183D3DFEC5A40A9201D7EB533A17EBC434535DA0272900BB02117981FCD55E, with 614 payload files. It contains the generic administrator registration implementation, retained licenses and corresponding source. This default validation package has no personal injected configuration. The prior installer, installed application and original working copy remain intact. No actual installation, restart, certificate-trust change or startup task registration was performed; other devices and Windows releases still need release validation.
