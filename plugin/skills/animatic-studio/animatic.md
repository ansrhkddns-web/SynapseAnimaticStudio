# The animatic format

One JSON object. Save it as `animatic.json`. Unknown keys are refused by name, so typing mistakes never pass silently.

```json
{
  "animatic": 1,
  "name": "Night train", "width": 1920, "height": 1080, "fps": 24,
  "shots": [
    { "id": "s01", "dur": 2.5, "label": "Platform", "note": "Empty platform, snow, slow push in", "file": "clips/s01.mp4", "in": 0.4 },
    { "id": "s02", "dur": 1.2, "label": "Hands", "note": "Gloves come off", "prompt": "close shot of gloved hands ...", "words": "I waited" },
    { "id": "s03", "start": 4.0, "dur": 3, "file": "clips/s03_v2.mp4", "takes": ["clips/s03_v1.mp4"], "transition": { "type": "dissolve", "dur": 0.5 } }
  ],
  "sound": [{ "id": "song", "start": 0, "file": "song.wav" }],
  "titles": [{ "id": "t01", "start": 0.5, "dur": 2, "text": "NIGHT TRAIN" }]
}
```

## Top level

| Key | Meaning |
|---|---|
| `animatic` | Always 1 |
| `name`, `width`, `height`, `fps` | Used when the project is still empty |
| `units` | `seconds` (default) or `frames`. Applies to every time below, including key frames |
| `shots`, `sound`, `titles` | Lists. They go to the first video, sound and text track unless an item names a `track` |
| `markers` | `[{ "id", "at", "label" }]` |
| `partial` | `true`: only the listed shots and fields change |
| `remove` | With `partial`: ids to drop |
| `rev` | The revision your version is based on, from `animatic_read` |
| `answers` | `[{ "id", "state": "doing" or "review", "reply" }]` for the user's requests |
| `requests` | Written by the studio for you to read. Ignored when loading |

## A shot

| Field | Meaning |
|---|---|
| `id` | Letters, digits, `_`, `-`, up to 40. **Never reuse or rename** |
| `start` | Leave out to follow the shot before |
| `dur` | Length on the timeline. May be left out for sound and whole clips |
| `file` | Relative to the folder of the JSON file. Leave out for an empty shot. `reel.mp4#t=12.5,15` takes that part (seconds) of a longer film. Works in `takes` too |
| `in`, `speed` | Where in the source to begin, and how fast (1 = normal, 0 = freeze) |
| `takes` | Other versions to compare |
| `label`, `note`, `words`, `prompt` | Name, what happens, the line sung or spoken, the generation prompt |
| `pace` | `accel`, `decel`, `burst`: speed changes inside the shot |
| `transition` | At its start: `dissolve dip flash wipe slide zoom blur`, with `dur` |
| `props` | `x y scale rot opacity cropL cropR cropT cropB exposure contrast sat temp tint shadows highlights vignette grain blur gain pan` |
| `keys` | `{ "scale": [[0, 100, "inout"], [2, 110]] }`, times counted from the shot's start |
| `fadeIn`, `fadeOut`, `mute`, `reverse`, `blend`, `fit`, `color`, `disabled` | As named |

Titles take `text` as a string, or `{ "text", "size", "weight", "color", "align", "anim": "none fade rise type words pop", ... }`. Place them with `props.x` and `props.y`.

## In a Claude artifact

The studio opens an artifact (`https://claude.ai/artifact/...`) as it is, and the user can copy it into a project of their own. For the copy, put this file into the artifact as `animatic.json`, next to `index.html`, and the films, pictures and sound at the paths it names. Copying again brings only what you changed.

- Only files of the artifact itself are used. Other addresses and paths are reported as missing.
- Film files count against the limits of an artifact. Join short shots into one reel and name the parts with `#t=`.
- A page that is a single file can carry it as `<script type="application/json" id="animatic">...</script>`, with pictures and sound as `data:` addresses.
- Keep the page's own data and `animatic.json` in step. The studio reads only `animatic.json`.

## What loading does

For each field the studio compares three things: the last version, your new version, and the project now.

| Your version | The user | Result |
|---|---|---|
| changed | did not touch it | Yours is applied |
| same as before | changed it | The user's stays |
| changed | changed it too | The user's stays and the report says so. A new picture is added as a take |
| dropped the shot | did not touch it | Removed |
| dropped the shot | changed it | Stays, reported |
| still has the shot | deleted it | Stays deleted, reported |

Loading the same file twice does nothing. A missing file is reported and never empties a shot. One load is one step in the user's undo.
