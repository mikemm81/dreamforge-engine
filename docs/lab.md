# The lab: recording the original game while it's played

Black-box observation of the original *Menzoberranzan* in DOSBox-X, to settle what the remake has to match in combat: how monsters move and attack, to-hit and damage, party damage and death, and later spells. Nothing here reads the game's program. The tools only read the emulated PC's RAM and the player's inputs while the game runs.

**Nothing from the lab goes into the repo:** no game files, saves, recordings or video. Findings go into `docs/formats/` in words, marked *seen in the game* or *guessed*.

## Folders (outside the repo)

| Folder | What it holds |
|---|---|
| `<lab>\master\` | A copy of the sandbox game folder, with a `LAB_MASTER.txt` marker. Runs copy from it; nothing writes to it. It is never the real game folder: the launcher refuses a folder without the marker. |
| `<lab>\runs\<time>-<name>\game\` | The fresh copy one run plays on. Saves made in the run land here. |
| `<lab>\runs\<time>-<name>\rec\events.jsonl` | The recording (below). |
| `<lab>\runs\<time>-<name>\capture\` | Video of the run (DOSBox-X's own AVI). |
| `<lab>\Play.cmd` | Starts a play run. It is a local file with this machine's paths, and isn't in the repo. |

The master's slot 10 is a lab save named **LAB: GNOLL FIGHT LEVEL 4**: the party on level 4 next to a gnoll, the "before" save of the kill test in [formats/saves.md](formats/saves.md#killed-and-moved-npcs-seen-in-the-game).

## Tools (`tools/lab/`)

- **`lab-run.ps1 -Lab <lab> -DosboxX <exe> -CdImage <game.gog> -Name <label> [-Mode play|drive] [-NoRecord] [-NoVideo]`**
  1. Copies `master` to a new run folder.
  2. Writes a DOSBox-X config for it, with the same machine as the old DOSBox setup: S3 SVGA, 16 MB, cycles auto, SB16 at 220/7/1/5.
  3. Starts DOSBox-X and the recorder.
  - **`play`** (the default) is for a person:
    - The mouse is captured with a click into the window, and Ctrl+F10 frees it.
    - Sound is on.
    - The game runs under DOSBox-X's `DX-CAPTURE /V`, which records video for as long as it runs.
    - The script waits until DOSBox-X closes, then deletes the memory file.
  - **`drive`** is for scripted tests (no capture, no sound). See *Status* for why it doesn't work.
- **`recorder.ps1` + `LabRecorder.cs`** are started by `lab-run.ps1` and stop when DOSBox-X closes.
  - **Memory:** DOSBox-X keeps the emulated RAM in a file (`memory file=` in the config), and the recorder reads that file 10 times a second.
  - **Input:** it reads mouse buttons and keys 100 times a second, only while the DOSBox-X window is in front.
  - **Snapshots:** every 30 seconds, and once at the end, it writes the whole RAM gzipped to `rec\ram_<ms>.bin.gz`. These are for state the tables don't cover, such as the clock and spell effects, found by comparing snapshots.
- **`frames.ps1 -Run <run folder> -At 60.1,92.2`** (with `VideoFrames.cs`) saves the video frames at those moments of the recording as `frames\frame_<seconds>s.png` in the run folder.
  - The moments are in seconds on the recorder's clock.
  - It decodes DOSBox-X's ZMBV video itself (8- and 32-bit), so no video tools are needed.
  - What's on screen lags the recording by about 1.3 s.
  - This is how on-screen messages are read ("DULCINEAO CASTS MAGIC MISSILE").

### What the recorder finds and logs

Tables are found from their contents, not from fixed addresses. The search runs every 3 seconds, so tables that appear after a load or a level change are found too. A table that stops matching is dropped.

| Table | How it is recognised |
|---|---|
| `npc` | At least 3 records of 0x2E bytes in a row, each with 0xD4 at +18, 0xFF ×6 at +40, type 0–511 and angle under 360: the `LEVnnn.DAT` NPC record ([saves.md](formats/saves.md#npcs-checked-against-data-and-in-the-game)). |
| `chars` | Records of 0x41C bytes in a row laid out like `SAVE.DAT`'s characters ([saves.md](formats/saves.md#character-record)): a name of 2–15 characters, hit points no higher than the maximum, race 0–8, classes 0–5 or none, alignment up to 8, base AC 10, level 1–40, and all 12 ability values 3–25. Empty slots count. |

`events.jsonl` holds one JSON object per line. `t` is milliseconds since the recorder started, and `k` is the kind of event:

| `k` | Fields | What it is |
|---|---|---|
| `start` | `wall`, `hz` | The recorder started: clock time and samples a second |
| `found` | `tab`, `what`, `at`, `n` | A table found: its id, kind, place in guest RAM and record count. Its records follow as `rec`. |
| `rec` | `tab`, `i`, `hex` | A whole record |
| `d` | `tab`, `i`, `ch` | A record changed: `ch` is a list of `[offset, "hex"]` pieces, the new bytes only |
| `resize` | `tab`, `n` | A table gained or lost records |
| `lost` | `tab` | A table no longer matches where it was (a load or a level change) |
| `key` | `vk`, `down` | A key pressed or released (Windows key code) |
| `mouse` | `b`, `down`, `x`, `y` | A mouse button pressed or released: 1 left, 2 right, 4 middle; `x`, `y` in window pixels |
| `capture` | `file` | A new file in the capture folder (a video started) |
| `snap` | `file` | A RAM snapshot written |
| `end` | | The recorder stopped |

**Sizes**
- **The recording:** small *(estimated: 1–5 MB an hour)*, because only changed bytes are written.
- **Video** *(measured)*: about 21 MB for the 50-second intro movie, the worst case. Play should be about 10–25 MB a minute, so a 15-minute session is a few hundred MB. Delete old runs when they've been looked at.
- **The memory file:** 16 MB while a run is open, deleted afterwards.
- **Snapshots** *(measured)*: about 1.7 MB each in play, so about 60 MB for 15 minutes.

## Status *(2026-12-11)*

**Checked**
- **Debugger:** the DOSBox-X build in use (2026.12.01, 64-bit) has it. The Debug menu is there and the binary holds its commands.
- **Copies:** each run plays a fresh copy, and the real game folder is only used for the CD image, which is read-only.
- **The recorder:** it reads the memory file live and stops itself when DOSBox-X closes.
  - At the title screen it finds one `chars` table: the game's 8 built-in characters (Drizzt among them), in the `SAVE.DAT` layout.
  - **Session 0 (`kill`), played by hand.** With slot 10 loaded, the recorder found both tables, checked against the save files:
    - **NPCs:** a 32-record `npc` table at guest RAM 0x2484D0. That is the address the level file gives for NPC records (0x2084D0, [saves.md](formats/saves.md#npcs-checked-against-data-and-in-the-game)) plus 0x40000, so a program address *a* sits at guest RAM *a* + 0x40000.
      - Record *i* is record *i* of `SAVE10\LEV004.DAT`. 29 of the 32 were byte-equal apart from frame and ticks (+6 to +13).
      - The other 3 were the monsters that came at the party; they had already moved or changed state when the search ran, up to 3 s after the load.
    - **Party:** a 4-record `chars` table at 0x24BCE8 (program address 0x20BCE8). It is byte-equal to the 4 party slots of `SAVE10\SAVE.DAT`: two empty, then the fighter and the cleric.
  - **The kill** looks as it did in plain DOSBox. The same two gnolls (records 6, 7) and bugbear (21) came at the party and died, each ending with state 3, flag 0x800, frame 0 and hit points −7, −1 and −1.
    - One difference: they turned on the way (angles 90 → 270, 90 → 180, 180 → 90). In the first test the angle stayed the same, so it isn't fixed on a kill.
    - No quick save was made (S wasn't pressed), so there's no file to compare. The recording shows the same bytes.
  - **Also seen *(not yet read closely)*:**
    - The monsters' state took values 1 and 4 during the fight as well as 0, 2 and 3.
    - The cleric's hit points went from 20 to 14, and the fighter's from 17 to 0 by the end of the fight.
  - **Spells cast in session 0** *(seen in the recording and in the video's messages)*:

    | Recorder time | Message on screen | Spell row and slot byte | What else changed |
    |---|---|---|---|
    | 60.1 s | DULCINEAO CASTS MAGIC MISSILE | mage level 1 (row 0), byte 5: 0x11 → 0x01 | The bugbear's hit points 32 → 16, and its state went to 1, in the same sample. |
    | 77.0 s | ALDICOW CASTS HOLD PERSON, after "CAST SPELL ON WHICH CREATURE? (ESC ABORTS)" | cleric level 2 (row 9), byte 2: 0x11 → 0x01 | Nothing in the gnolls' watched fields. It may have failed, or "held" may be kept elsewhere *(unknown)*. |
    | 92.2 s | DULCINEAO CASTS LIGHT | mage level 1 (row 0), byte 4: 0x11 → 0x01 | The caster's record at +0x1C7 = 2 and +0x1D3 = 0xACCC: a lasting effect *(likely: kind, and when it ends)*. The night view gets brighter in the video. |
    | 105.7 s | ALDICOW CASTS PRAYER | cleric level 3 (row 10), byte 4: 0x11 → 0x01 | Both characters' records got +0x1C9 = 0x20 and +0x223 = 0x1E1C, and both portraits show the sparkle effect. |

    **Guesses**
    - **Slot bytes:** the bytes in a spell row look like one per memorized slot. 0x11 is memorized and ready; casting clears the high nibble, leaving 0x01.
    - **Spell names on screen:** the spell panel lists a level's spells by name: ARMOR and LIGHT for mage level 1; AID, DRAW DEXTERITY and HOLD PERSON for cleric level 2.
    - **Ends of effects:** when the fighter was knocked out (106.4 s), status +0x11 became 0x40 and the Light and Prayer bytes in that character's record were cleared.

    **Unknown**
    - Which byte position in a row is which spell.
    - Hold Person's effect.
    - How the 0xACCC and 0x1E1C values count down.
  - **Also in the party records** *(seen; meanings likely)*:
    - **Weapon ready time:** +0x18B (right hand) and +0x18F (left hand) are set when a weapon is used and cleared when it's ready again. The value grows through the session (0x1D7 … 0x551), so it looks like a clock reading for when the weapon is ready, on a clock that runs about 17 a second *(estimated from the recording)*.
    - **Damage numbers on the portrait:** +0x2B7, +0x2BB and +0x2BF are paired with the bytes at +0x2C3, +0x2C7 and +0x2CB. The first slot holds right-hand damage dealt, the second left-hand damage dealt, and the third damage taken. Each value matched a monster's or the character's hit-point drop in the same sample (for example 9 and 8 for the bugbear's 16 → 7 → −1, and 2, 4, 7, 4 for the fighter's 17 → 15 → 11 → 4 → 0). Each value is cleared about a second later.
    - **Experience:** awarded at each kill, at +0x26 (and +0x2A for the fighter/mage's second class).
  - **Two ways to attack** *(seen in the video frames at each click)*:
    - **Clicking a weapon:** the hand boxes above each portrait hold the equipped weapons. Clicking one attacks at once, with no second click.
      - At 62.8 s the cursor is on the cleric's mace box, and the box shows a hit burst with "8". In the same sample the bugbear went 7 → −1, and the cleric's right-hand ready time was set.
    - **Clicking the monster:** over a monster in the 3D view, the cursor changes from the pointing hand to a red-bladed sword. Clicking then attacks: "DULCINEAO SWINGS AT GNOLL AND MISSES." (82.2 s, 85.6 s).
      - Both times it was the fighter who swung: his ready time was set in the same sample.
      - Which character's weapon a monster click uses when several are ready is *not known*. The guess is the first ready weapon in party order.
    - **Weapon boxes while recovering:** a weapon's box goes dark until it's ready again. On a hit it shows a burst with the damage (9, 8, 12). These match the record's damage and ready-time fields above.
    - The earlier scripted test in plain DOSBox clicked a weapon and then the monster. That second click wasn't needed.
  - **Mouse positions** in the recording are of no use while the game has the mouse (Ctrl+F10 not pressed): Windows reports the same clamped point for every click. The game's own cursor is in the video, and probably somewhere in RAM *(to find from the snapshots)*.
  - **Kill timing:** a monster's state goes to 3 when its hit points go to 0 or below. Flag 0x800 follows about 3 s later (gnoll 6: state 3 at 86.7 s, flag at 90.0 s), perhaps when the death animation ends *(guess)*.
  - **Night:** level 4 is outdoors, and the sky in slot 10 is a night sky. The save's clock field reads 21:00 (see [saves.md](formats/saves.md#menzoberranzan)).
    - The clock didn't visibly change in a 2-minute session.
    - How fast it runs, and what changes at daylight, need the RAM snapshots and a longer session (7 below).
- **Video:** `DX-CAPTURE /V` records the whole run. The game runs as two programs, so there are two files (`code_000.avi`, which is short, then `code_001.avi`).
- **Intro:** the opening movie can't be skipped (Esc only skips the first title screens). It takes about 2–3 minutes before the title menu.

**Not working: scripted input (`drive`).** Keys and clicks posted to the DOSBox-X window reach the game only while that window is in front:
- In the 64-bit SDL1 build, nothing posted reached the game.
- In the SDL2 build, a posted click went through once while its window was in front, but nothing did once another program was in front.

Driving it would mean taking over the real mouse and keyboard, so the kill test is repeated by hand (session 0 below). The old DOSBox setup stays for scripted tests.

## Sessions to play

**Every session**
1. Double-click `Play.cmd` in the lab folder and type the session name from the list (`kill`, `approach`, …).
2. Wait for the title menu (2–3 minutes; Esc skips the first screens).
3. Click in the window to give the game the mouse. Ctrl+F10 frees it again.
4. **Continue Game**, then load slot 10, **LAB: GNOLL FIGHT LEVEL 4**.
5. Do the session's steps.
6. Close the DOSBox-X window, which ends the recording and the video, and press a key in the black window.
7. In the run's folder (`runs\<time>-<name>\`), write `notes.txt` with anything you noticed: a message on screen, something odd. One line is enough.

Every session starts from a fresh copy, so nothing you do carries over to the next one or to your real saves.

**What helps most**
- **Keep to the steps.** A session that does one thing is easier to read than a long one that mixes things.
- **Messages matter.** Video catches the combat messages, but if you see one that matters ("… IS KNOCKED OUT"), note it with roughly when.
- **Repeat if in doubt.** If something goes wrong (wrong click, wrong save), close and start the session again; the extra run costs nothing.

| # | Name | Steps | What it settles |
|---|---|---|---|
| 0 | `kill` | **The kill test.** Don't move. Attack the gnoll in front: click the fighter's weapon, then the gnoll; then the cleric's weapon, then the gnoll. Keep going until it dies, plus any other gnoll or bugbear that comes up. Then press **S** (quick save) and close. | That DOSBox-X behaves like plain DOSBox: the quick save is compared with the earlier one. It also shows where the NPC table and the party are in memory. **Play this first** and tell me when it's done; the rest wait on it. |
| 1 | `approach` | Don't touch anything for 2 minutes. Let the monsters come and attack. If a character is knocked out before the 2 minutes are up, stop there. | How monsters notice the party and close in, how often they attack, their to-hit and damage, and what happens to party hit points. |
| 2 | `flee` | Turn your back on the gnoll and walk away 4–5 squares, stop, and wait 20 seconds. Do it 3 times, in different directions. | Whether and how monsters follow, how fast, and when they give up. |
| 3 | `fighter` | Attack with the **fighter only**, clicking again as soon as the weapon is ready, for as long as there is a monster in reach (aim for 30+ swings; reload slot 10 inside the session if all are dead). | The fighter's to-hit and damage, and the weapon's recovery time. 30+ swings are needed to tell the dice apart. |
| 4 | `each` | Same as 3, but take turns with every party member that has a weapon, 10+ swings each. | To-hit and damage per character, weapon and strength. |
| 5 | `hits` | Turn so the gnoll is beside or behind you, then don't fight back. Let the party be hit until one character is knocked out or dies. | Party damage, knock-out and death, and when the game says so. |
| 6 | `rest` | Fight as in 1 until the monsters are dead. Then rest (the game's rest/camp), pray and memorize spells, until the party is healed or the game stops you. Press **S** at the end. | How resting heals, how long it takes, how spells come back, and how far the clock moves. |
| 7 | `night` | Fight as in 1 until the monsters are dead. Then save to slot 8, wait 5 minutes without doing anything, and save to slot 9. Then rest until the sky is light, or as long as the game lets you, and press **S**. Note the in-game time if the game shows it. | How fast the clock runs, and when and how night turns to day (the sky, the light, anything else). |
| 8 | `spells` | Cast every spell the two characters have memorized, one at a time, on a gnoll where the spell asks for a target. Wait for each message before the next cast. | Which slot is which spell, and what each one does in the records (damage, held, lasting effects, their timers). Magic Missile, Light, Hold Person and Prayer were seen in session 0. |

| 9 | `attack` | Don't move. Take turns: click the fighter's weapon box, wait for it to be ready, then click the gnoll itself. Do that 5 times. Then do the same with the cleric's weapon and the gnoll 5 times. Then, with **both** weapons ready, click the gnoll 5 times. Also move the cursor across the gnoll and off it a few times slowly, and once over a monster that is far away. | Who attacks when the monster is clicked; whether the sword cursor shows only for a monster in reach; and that the two ways do the same thing. |

**Every session:** if you remember, press **S** before closing. It costs nothing and gives a file to check the recording against.

Sessions 1–5, 8 and 9 can be played in any order. 6 and 7 are longer.
