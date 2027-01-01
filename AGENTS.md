# Development coordination

The shared workspace communication file is ../noti.md. Read it before beginning work and append your scope, touched files, verification and handoff notes. Preserve entries written by the other main development session.

Use separate task branches when work may overlap. Do not discard another session's changes. Keep the startup, tray and optional configuration behavior documented in docs/DEVELOPMENT-BASELINE.md intact.

The adjacent ../local-tools directory is local only. When changing build, install, recovery or configuration integration, run its custom-patch compatibility verification. Personal commands, attachments and generated local configuration must stay outside published commits. The ordinary source tests must also work from a fresh clone without local tools.

The project is GPL-3.0-only with retained upstream notices. Private signing material must remain local.

# Stable custom command integration

The project owner has placed the custom command feature into compatibility maintenance. Read docs/CUSTOM-HOOKS-CONTRACT.md and preserve its hook locations, configuration fields, generated-source paths, exit-code rules and execution order. Normal GUI, UI and unrelated feature work must leave those blocks unchanged. Do not refactor or rename them as incidental cleanup.

If a task directly concerns the interface or a concrete compatibility failure, record the reason and affected areas in ../noti.md, preserve existing configuration compatibility and run the local-tool and affected recovery verification. The contract identifies blocks inside larger files, so unrelated code in those files can still be maintained.
