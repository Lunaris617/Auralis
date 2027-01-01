# Development coordination

The shared workspace communication file is ../noti.md. Read it before beginning work and append your scope, touched files, verification and handoff notes. Preserve entries written by the other main development session.

Use separate task branches when work may overlap. Do not discard another session's changes. Keep the startup, tray and optional configuration behavior documented in docs/DEVELOPMENT-BASELINE.md intact.

The adjacent ../local-tools directory is local only. When changing build, install, recovery or configuration integration, run its custom-patch compatibility verification. Personal commands, attachments and generated local configuration must stay outside published commits. The ordinary source tests must also work from a fresh clone without local tools.

The project is GPL-3.0-only with retained upstream notices. Private signing material must remain local.
