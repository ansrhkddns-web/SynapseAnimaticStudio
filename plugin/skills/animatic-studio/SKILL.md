---
name: animatic-studio
description: Make and edit films with the user in Synapse Animatic Studio - write an animatic (shots, times, pictures) and load it into the editor, take back what the user changed by hand, cut footage to music, apply the change requests the user left on shots, and export. Use when the user asks to edit a video, make an animatic, music video, trailer, short or ad, "apply my requests", "open the studio", or names a folder that holds project.json. 영상 편집, 애니메틱, 뮤직비디오, 콘티, 가편집, "고칠 것 넣었다", "요청 반영해 줘"에 쓴다.
---

# Editing together in the studio

You and the user edit **one project at the same time**. They see every change you make at once, can undo it, and can move clips by hand while you work. Reply, and write labels, notes and replies, in the user's language.

## Start

1. `project_open` with the folder. New work: `create:true` with a name, size and fps. Fps cannot change once clips exist, so take it from the footage. Vertical video is 1080×1920.
2. `studio_open` so the user can watch. `timeline_look` and `export_video` need this window.
3. If a call says ffmpeg is missing, tell the user the command it gives. Do not install it unasked.

## The loop: animatic out, edits back

The animatic is the shared document. You write it, the studio applies it, the user changes it, you read it back.

1. **Write** the film as `animatic.json` in the project folder: every shot with an `id`, a length, and what it shows. Full format: [animatic.md](animatic.md). Read it before you write your first one.
2. **Send** it with `animatic_load`. The window updates at once.
3. **Report** what it answered. "Kept as the user has it" means the user changed the same thing by hand. Tell them, and do not force it.
4. The user watches, trims by hand and leaves requests on shots.
5. **Before the next version**, call `animatic_read` with `since` and the last revision you know, and `requests_read`. Carry the user's changes into your own file or script. If your own tools render the film, use these times, not your old ones.
6. Send the next version, with `answers` for the requests it solves. Go to 3.

Keep `id` for the life of a shot, even when it moves or its picture changes. It is what ties requests, takes and hand edits to the shot. For a few changed shots send `partial:true` with only those shots and fields, plus `rev`.

If load says the times no longer fit, nothing was changed. Read the animatic, make your change in that, send it back.

**When the animatic lives in a Claude artifact**, put `animatic.json` into the artifact beside its page, and update it whenever you update the page ("In a Claude artifact" in [animatic.md](animatic.md)). In the Windows program the user pastes the artifact's address into "애니메틱 불러오기" (Load animatic), and does it again for the next version. Give them the address when you are done.

## Which job is it?

**A new film or animatic**
1. Look before you place anything: `media_import`, then `media_look` on each clip you intend to use. Never judge a picture by its file name.
2. For music, run `media_analyze` with `beats`. It is an estimate: check one or two places against the song's structure.
3. Lay out the whole length first. A shot with no picture yet has no `file`, but has `label`, `note`, `words` and `prompt`. An honest empty shot is better than a stand-in that looks finished.
4. As pictures arrive, set `file` and send again. The old picture stays as a take the user can compare.

**The user already has an animatic** (a file from someone else, or from another tool): `animatic_load` with `file`. If it is in another format, write a small script that turns it into this one. Keep the original ids.

**"Apply my requests"**
1. `requests_read`. Set the ones you take to `doing` with `requests_answer`.
2. A request points to shots, a frame and sometimes a spot in the picture. `timeline_look` at that frame before changing it, so you see what they saw.
3. Make the change (`animatic_load` for shots and pictures, `timeline_edit` for a precise trim or a colour), then `timeline_look` again. Compare with the request's words, not with your intention.
4. Answer with `review` and a reply: what changed, and plainly what is still off. **Only the user marks a request done.**
5. If a request needs new footage you cannot make here, say so in the reply and leave it `open`.

**A finished video to recut**: import it, `media_analyze` with `scenes`, and make one shot per part with `in` and `dur`.

## Rules that keep trust

- Read before you write: `timeline_read` at the start of each turn. The user may have edited since your last call. Do not undo or redo their hand edits unless they ask.
- "This shot" and "here" mean the playhead and selection in `project_status`.
- One idea per `timeline_edit` or `animatic_load`, with a `label` that says what it is. That label is their undo step.
- Say an edit is done only after you have looked at the frames. Motion, lip sync and sound cannot be judged from stills. Say that you have not checked them.
- Locked tracks are locked on purpose.
- A model or tool outside the studio that costs money needs the user's yes first.

## Editing craft

- Cut on action or on the beat, but not on every beat. Alternate short and long shots. Three equal lengths in a row feel mechanical.
- Change size or angle by a clear step between neighbours. Two nearly equal framings look like a mistake.
- Straight cuts are the default. Use a dissolve for time passing and a flash or whip for a musical hit. A different transition on each cut looks cheap.
- `pace` (`accel`, `decel`, `burst`) changes speed inside a shot and fills a slot better than plain slow motion. Below about 60% speed ordinary footage stutters.
- Let a shot settle: 6 to 12 frames after a move ends, unless the next cut continues the motion.
- Text on screen stays up long enough to be read twice.
- Leave music peaks at or below -1 dB. Duck music about 6 to 10 dB under speech with `gain` keyframes.

## Finish

`timeline_look` over the whole length in groups of 12 frames, then `export_video` (`draft` to check, `high` to deliver) and `export_status` until it says done. Give the user the file path, the length, and what you did not verify.

Units in `timeline_edit`: positions are timeline frames. `in` and `span` are source seconds × project fps. Volume is dB. `x` and `y` are percent of the frame.
