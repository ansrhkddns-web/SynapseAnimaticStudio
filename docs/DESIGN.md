# How it is built

```
.claude-plugin/marketplace.json   this repository is a Claude Code marketplace
plugin/                           the product: what users install
  .claude-plugin/plugin.json      name and version
  .mcp.json                       starts studio/mcp/server.js
  skills/animatic-studio/         how Claude should work with the user
  studio/core/                    model.js (operations), animatic.js (load, merge, read back, pack), store.js (files), media.js (ffmpeg)
  studio/server/main.js           local web server for the editor window
  studio/mcp/server.js            the tools Claude uses
  studio/ui/                      the editor in a browser (macOS, Linux). engine.js draws, mixes and exports
  studio/vendor/                  mediabunny (MPL-2.0)
windows/                          the Windows program, native; a web view only shows Claude artifacts (`Page.cs`) and copies them into a project (`Reader.cs`)
  engine/                         C++ DLL: decoding, drawing (Direct3D 11), text, sound, encoding
  app/                            WPF: the whole editor. Model.cs reads projects, Commands.cs is the one table of commands
  tools/                          off-screen test driver, comparison with the web engine
examples/                         an animatic to try
assets/                           app icon
tests/  docs/
```

No package needs installing: Node's own modules, the browser, and one vendored library.

## The main path

The product exists to apply an animatic and give the changes back. The format is in [ANIMATIC.md](ANIMATIC.md).

- `animatic_load` / the load button → `core/animatic.js` compares the last version, the new version and the project, field by field, and turns the difference into one list of operations.
- `animatic_read` → the current film in the same format, or only what changed since a revision and who changed it.
- `.studio/animatic.json` keeps the last version both sides agreed on.
- A load that would make shots overlap changes nothing and says where.

## Decisions

1. **One list of operations.** The window and Claude both change a project only through `apply()` in `core/model.js`. All operations in a list succeed or none do. The difference is saved, so undo is exact for both.
2. **The folder is the project.** `project.json` is plain, and media paths inside the folder are relative. No database, no account.
3. **Whole frames.** Every position is an integer frame. Rounding cannot open one-frame gaps.
4. **One renderer per program.** The monitor, the stills Claude looks at and the exported file come from the same compositor and mixer. Something that looks right to Claude is right in the file. The browser editor and the Windows program each have one; `windows/tools/parity.mjs` compares their pictures.
5. **Requests are talk, not edits.** Undo never removes them, and only the user can mark one done. The tools refuse it for Claude.
6. **Two writers.** The server and the tools may write at the same moment. A lock folder orders them, and each change is based on the newest file.
7. **Local only.** The server listens on 127.0.0.1, needs a random token, and refuses other hosts and origins. It serves only media registered in the project.
8. **Few connections, few processes.** A browser allows six connections to one host. Media is read in bounded ranges, and thumbnails load two at a time so playback never waits. Two ffmpeg jobs run at once. Short jobs keep normal priority: on hybrid processors a low-priority job can wait forever on busy slow cores.

9. **The Windows program never writes a project itself.** It reads the model and sends operations to the same local server the browser uses, so the rules above exist once. Menus, buttons and shortcuts all come from the table in `Commands.cs`.

## Building and testing the Windows program

`windows\build.cmd` builds the engine and the program into `dist\`. It needs the .NET SDK and Visual Studio (or its Build Tools) with the C++ workload. `windows\tools\test.ps1` starts it off-screen and `windows/tools/drive.mjs` works it: one JSON command per argument, for example `node windows/tools/drive.mjs '{"do":"state"}'`.

## Releasing

1. Raise the version in `plugin/.claude-plugin/plugin.json` and `package.json`. Users get nothing new while the number stays the same.
2. `npm test` and `claude plugin validate . --strict`.
3. Push a tag `v<version>`. GitHub Actions tests it, builds the Windows zip and publishes the release.
