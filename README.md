# Synapse Animatic Studio

**You edit. Claude edits. One timeline.** · [한국어](README.ko.md)

The editor for people who let Claude cut their film. Claude writes an **animatic**: one file with the shots, their lengths, pictures and notes. The studio lays it out on a real timeline. You trim it by hand and pin requests to a shot, a frame or a spot in the picture, and Claude reads all of that back for the next version.

```
Claude writes the animatic  ->  the studio lays it out  ->  you trim and leave requests
          ^                                                          |
          +---------- Claude reads your changes and requests <-------+
```

The animatic can live in a Claude artifact: in the Windows app choose **Load animatic** and paste its address (`https://claude.ai/artifact/...`). The artifact opens inside the program as it is, and what you choose and change there stays in the artifact. To edit on your own computer, choose **Copy to my project**: shots, films and sound land on the timeline, and copying again brings only what changed. A private artifact asks for your Claude sign-in once.

A new version never wipes out your hand edits. If you both changed the same thing, yours stays and the studio says so.

Everything stays on your computer. Your footage is never uploaded by the studio. To hand a film to someone else, use **Project → Export animatic**: it copies only the files on the timeline, under new names, and leaves out folder paths, history and requests. Prompts are included only if you tick the box.

## Install

**With Claude Code** (Windows, macOS, Linux). Needs [Node.js 20.11+](https://nodejs.org) and ffmpeg (`winget install Gyan.FFmpeg` or `brew install ffmpeg`).

```
claude plugin marketplace add ansrhkddns-web/SynapseAnimaticStudio
claude plugin install animatic-studio@synapse-ent
```

Then say: *"Open the studio and make an animatic from the files in D:\my-video."*

**Windows app**: download the zip from [Releases](https://github.com/ansrhkddns-web/SynapseAnimaticStudio/releases), extract all of it and start `SynapseAnimaticStudio.exe`. A native program (a browser view is used only to show and read Claude artifacts), for 64-bit Windows 10 and 11. Node.js is included; [ffmpeg](https://ffmpeg.org/download.html), which prepares your footage, is installed separately. The program is not signed, so Windows may ask before the first start.

On macOS and Linux the editor opens in your browser. Use Chrome or Edge.

## What it does

| By hand | With Claude |
|---|---|
| Video, sound and text tracks. Ripple, roll, slip, razor, magnet, insert and overwrite | Builds a first cut from your files and the beat of the song |
| Speed changes inside a shot, reverse, transitions, keyframes, blend modes | Lays out a storyboard with empty shots, then fills them |
| Colour, crop, position, grain, vignette, titles | Reads your requests, changes the shots, replies |
| Takes: keep old versions, compare side by side | Looks at finished frames before saying it is done |
| Every change can be undone, yours and Claude's | Exports the video |

Export is H.264 mp4. What you see in the monitor is drawn by the same code that writes the file.

## Updating

```
claude plugin marketplace update synapse-ent
claude plugin update animatic-studio@synapse-ent
```

## Develop

```
npm test                 # needs ffmpeg for the media tests
npm start -- <project folder>
```

[The animatic format](docs/ANIMATIC.md) · [How it is built](docs/DESIGN.md) · [How to use it](docs/GUIDE.ko.md) (Korean) · [Examples](examples/README.md) · [Third-party software](THIRD_PARTY.md)

## Licence

No open-source licence has been chosen yet, so all rights are reserved for now. Third-party parts keep their own licences.
