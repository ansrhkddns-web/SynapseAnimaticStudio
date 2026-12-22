# Synapse Animatic Studio

A video editor whose main job is to **receive an animatic from Claude, let the user change it, and give the changes back**. For everyone, not for one production. Read `docs/DESIGN.md` first, `docs/ANIMATIC.md` for the format.

- Every change goes through `apply()` in `plugin/studio/core/model.js`. Never write `project.json` another way.
- Loading an animatic must never lose a hand edit silently. `tests/animatic.test.mjs` holds the rules.
- No dependencies. Node's own modules, the browser, and the one vendored library.
- Screen text is written in Korean and looked up in `ui/i18n.js`. A test fails when an English text is missing. Messages of the core and the tools are English.
- Nothing private in the repository: no user names, personal paths, project names, footage or keys. `tests/privacy.test.mjs` checks the common cases.
- `docs/ANIMATIC.md` and `plugin/skills/animatic-studio/animatic.md` are the same text. A test checks it.
- Tests: `npm test`. Windows shell: `windows/build.cmd`, checked off-screen with `windows/tools/test.ps1` and `windows/tools/drive.mjs`. Never steal the user's screen.
- Raise the version in `plugin/.claude-plugin/plugin.json` and `package.json` for each release.
