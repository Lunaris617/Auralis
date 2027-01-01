# Project overview

Auralis is a Windows x64 virtual audio workstation built with .NET 10, WPF, native ASIO components and a WaveRT driver derived from SysVAD.

| Area | Main locations | Responsibility |
| --- | --- | --- |
| Desktop | src/Auralis.App | WPF workspaces, per-user profiles, tray and startup orchestration |
| Audio | src/Auralis.Core | WASAPI clients, private KS PCM bridge, mixing, DSP, media and network routing |
| Driver | driver | Virtual playback inputs and recording buses, transport protocol and INF generation |
| Installation | installer and scripts | Receipt-scoped device management, verified payloads, transactional install and update |
| Optional ASIO | src/Auralis.Asio and src/Auralis.Asio.Verification | Native driver and host integration with their retained licenses |
| Verification | tests and installer tests | Managed checks, UI fixtures, transport, recovery and native verification |

## Improvement priorities

1. Expand startup verification to real restart, fast startup, sleep and resume, delayed AudioEndpointBuilder and temporary endpoint removal. Current automated checks simulate most of these transitions and the latest local deployment test did not restart Windows.
2. Define readiness for the audio routes currently in use. Waiting for every installed endpoint can unnecessarily block a smaller active scene. Keep PnP state, Windows endpoint publication and private bridge connection as separate diagnostics.
3. Add one integration harness for the entire configuration tool and resulting installer. The local smoke check currently replaces dialogs and the final build with a harmless fixture, while source tests cover hook execution separately.
4. Keep elevated work limited to receipt-scoped device operations. The optional local startup task currently elevates the whole console. A dedicated authenticated helper would reduce that scope.
5. Improve release traceability by writing the source commit, SDK version, configuration schema and test results into package metadata. Record installer provenance separately from the current source so older packages cannot silently replace newer fixes.
6. Extend CI to native driver builds and transport tests on appropriate Windows build agents. Test-signed installation and real audio loopback still require a suitable validation machine.
7. Align source license notices, package notices and complete corresponding source for every distribution. The initial workspace adds GPLv3 packaging and preserves the upstream notices.
