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
