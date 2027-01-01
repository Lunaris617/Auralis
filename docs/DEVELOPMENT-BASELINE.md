# Development baseline

The source baseline includes the changes verified on 2027-01-01. The user-provided reference installer is Auralis-Setup-TestSigned-x64.exe, SHA256 3DFC5B78E4786A4B9C0833A30BD4A1F31B8449094C850CD4A826A41E54B76DEA. Its original timestamp precedes the later startup and tray fixes. The installer is retained as a local reference and is not a substitute for the current source.

The initial source was imported from the user's existing working copy, based on commit 269afc7, including the later local changes. The original working copy remains available outside this Git repository.

## Behavior to retain

- Both installation hooks retain their common command runner and exact success code checks. No machine-specific command is built into a fresh clone.
- The optional configuration tool creates ignored CustomHooksData.local.g.cs. The checked-in CustomHooksData.cs provides an empty default. Only one definition is compiled.
- Login startup uses --startup, avoids foreground activation, and keeps the console in the system tray.
- Startup checks the installed driver's receipt, waits for audio endpoint publication, refreshes the device list, and performs at most one engine reconnect.
- Manual console launch keeps the normal window presentation.
- Startup diagnostics record actual endpoint discovery, engine state, tray state and reconnect count.
- Setup offers explicit per-user administrator login startup registration. Existing tasks and the user startup switch survive in-place updates. Standalone registration launchers remain available as local tools.

## Local tool compatibility

Every package includes the GPLv3 text, retained notices and a corresponding-source archive. Development signing uses the existing test certificate workflow, with private keys excluded.

The standalone Configure-Custom-Patch.cmd lives in the adjacent local-tools/custom-patch directory. Its PowerShell script accepts -RepositoryRoot and supports a noninteractive -Check mode. Changes to packaging, generated configuration, hook phases or startup must run the local compatibility verification as well as the affected source tests.

The source repository does not contain local attachments, configured command strings, signing private keys or standalone local task-registration launchers. The generic installer registration implementation is scripts/Auralis.Startup.ps1. Existing personal settings in the original workspace are preserved there.

## Focused verification

Use the .NET 10 SDK to run tests/Auralis.StartupAudioVerification, tests/Auralis.ElevatedStartupVerification and tests/Auralis.DriverRecoveryUiVerification. Run tests/Verify-CustomPatch.ps1 for simulated install and update hook behavior. The local tool's own verification also runs a harmless synthetic package build. None of those checks installs a driver or changes certificate trust.

## Stable custom command interface

The project owner has placed the custom command feature into compatibility maintenance. See [the long-term compatibility contract](CUSTOM-HOOKS-CONTRACT.md) for the exact paths, hook locations and behavior to preserve. Normal GUI and unrelated feature work leaves those blocks unchanged.
