# Hexabeat

A generative music app on a hex grid. Place tiles that send signals across the cells, mark cells with sounds, and
let the two make music between them.

A cell can hold one **Engine** item or **Effect**, the icon in its middle, and one **Sound**, its border.
Placing and editing work much as in Cloak and Adder's room editor:

- **Place:** tap a tool at the bottom, then a cell, or drag the tool onto a cell. That places one item, selects it and puts the
  tool down. Dragging as you place it aims an emitter or arrow, or sets a sound's pitch. Tapping a cell that already has that item
  removes it.
- **Tool settings:** a held tool's popup sets what new items get. Its arrow folds it away. Tap the tool again, or the **X**, to put it down.
- **Select:** with no tool held, tap an item. Tap again for the other item on the same cell. Drag a selected item to move it.
- **Pitch:** drag a sound straight up or down to raise or lower its pitch. A drag that sets out sideways or towards a neighbouring
  cell moves it.
- **Item settings:** a selected item's popup has buttons for its settings, copy (place another like it) and delete. Emitters and arrows also have
  one that turns them a sixth clockwise.
- **Direction nodes:** a selected emitter or arrow shows each of its directions as a yellow node on the next cell that way, or on its own
  side if the grid ends there. Drag a node to change that direction. Two that meet swap places.
- **Linking:** a new effect or cup goes straight on to linking: tap sounds (or for a cup, emitters, pauses and effects), or drag over several, to link them, and again to unlink them. **Done**, or a tap on an empty
  cell, ends it. The link button in the effect's popup starts it again. Dashed lines show the links, which follow when either end is moved.
- **Graphs:** drag the points on an effect's graph, or use the numbers under it. A linked sound plays as you let go, to hear the change.
- **Trash:** deletes the selected item, or with none selected clears every cell you tap or drag over.
- **Cells:** the button above the trash enables and disables cells. Tap one to switch it, or drag to switch every cell you go over the same way as the first. Disabled cells only show, as outlines, while it is in use.
- **Keys:** arrows move a cursor and Enter taps its cell. Shift and arrows move the selected item. 1 to 9 pick the tools,
  X the trash, E the tool that enables and disables cells. R turns, L links an effect or cup, + and - change pitch, C copies, Delete deletes, Space plays and pauses, . plays one step. Esc closes a popup, then puts down the tool or selection.
- **Step:** the button beside play/pause takes one beat of 1/8, playing its sounds, and waits. While playing it pauses first.
- **Saving:** the grid is saved on the device after every change, and is there again when the page is next opened.
- **Export:** **⋯** > **Export grid** downloads the grid, every item's settings and the tempo as a small text file.
- **Clear:** **⋯** > **Clear grid**, tapped twice, removes every item, link and signal. It cannot be undone. Disabled cells and the global settings stay as they are.
- **i** shows how to play. **⋯** has the global settings (tempo, volume, motion), which are saved on the device.

The UI follows Cloak and Adder's
[design bible](https://github.com/filthmancer/cloak-and-adder/blob/main/docs/design-bible.md).

The items:

- **Emitter** (engine): sends out a signal every so many beats (**Every**, 1 to 32, default 8) starting from its **First beat**,
  both whole numbers of its own **Beat unit** (1/4, 1/8 or 1/16, default 1/8). With that at 1/8, every 4 from beat 3 is the backbeat. All emitters count from the same beat 1.
  The unit is the emitter's speed: its signals move one cell each beat too, so changing it from 1/8 to 1/16 makes all of it twice as fast. The signal starts on the emitter's own cell and steps one cell at a time the way it points.
  It dies after taking as many steps as the emitter's **Life** (1 to 64, default 16).
- **Arrow** (engine): sends a signal that lands on it off in a new direction. It has one to six directions, and one of two ways to pick from them:
  - **Random**: each direction has a **weight** from 1 to 9, and every signal takes one at random by weight.
  - **Sequential**: each signal takes the next direction in the numbered order, then round again. Weights are kept but not used. The order starts from 1 when the page
    loads, when the arrow is placed or moved, and when it is switched to sequential. Editing its directions or pausing leaves it where it was.
- **Kill** (engine): ends every signal that lands on it. A sound on the same cell still plays as it lands. Its **Rest** (0 to 32 beats, default 0) is how long it then
  stays inactive, dimmed, letting signals pass: with 4, it lets them pass for the 4 beats of 1/8 after a kill and kills again from the 5th. Signals that land together all die.
  Moving a kill wakes it.
- **Cup** (engine): fills from 0 to 100% as signals land on it, by its **Fill** (1 to 100%, default 25) for each one, and drains by its **Decay** (0 to 100%, default 2)
  evenly over every beat of 1/8. The level shows as liquid in its cell. When full it either **Empties** over the next beat, or **Stays full** and just goes on draining.
  Signals pass through it. Link it like an effect, to any number of emitters, pauses and effects. The lines brighten as it fills:
  - An **emitter** sends a signal each time the cup becomes full, on that same step, and no longer goes off on its own beats.
  - A **pause** holds signals until the cup becomes full.
  - A **filter**'s cutoff moves with the level, between two points on its graph for an empty and a full cup. A marker and the curve show where it is now, and so does the
    filter's icon. Notes already sounding move with it. An ADSR's sweep is added on top.
  - An **ADSR** is lowered as a whole while the cup is less than full, down to its **Empty cup** level (default 20%). That makes notes quieter, or the sweep of a filter smaller. Each note goes by the level as it starts.
  - Several cups on one effect add up, to no more than a full one. Several on an emitter or a pause each set it off.
- **Pause** (engine): holds every signal that lands on it, then lets it go on the way it was going. **Hold from** and **Hold up to** (0 to 32 steps, default 4)
  are the range of the hold: each signal gets a random number from it, or always the same one if the two are equal. These are the signal's own steps, so a hold of 4 makes it 4 of its emitter's beats later.
  Holding uses up none of its life. A sound on the same cell plays as it lands. With a cup linked, it holds signals until the cup becomes full instead, however long
  that is. They all go then, stepping off the pause one beat later, in time with the signal of an emitter on the same cup. One that lands just as the cup fills goes with them, and those going the same way
  at the same speed leave as one. Moving or deleting a pause lets go of what it holds.
- **Tone** (sound): a steady tone at 440 Hz. Its **Wave** is a sine, with a curved border, or a saw, with a jagged one. It has a **Pitch** of -24 to +24 semitones for each tile, which tints its border from purple (low) to light blue (high),
  and a **Length** of 1 to 32 beats (default 2), which is how long the note takes to die away. These are beats of 1/8, whichever emitter the signal came from. The border jiggles when a signal lands on it: a sine wobbles smoothly, a saw jumps about roughly.
- **Drum** (sound): one of four, each with its own border: **Bass** a thick plain line, **Clap** pairs of short lines, **Snare** a tight zigzag and **Noise** loose strokes.
  It has the tone's **Pitch** and **Length**, colour and effects. Pitch tunes a bass or a snare, and moves the band of noise a clap, a snare or noise is cut from.
- **Guitar** (sound): a plucked string, 220 Hz before its **Pitch**, so an octave under a tone of the same pitch. Its border is three thin strings, which swing when it plays.
  It has the tone's **Pitch** and **Length**, colour and effects. It rings for the first half of its length, dying away as a string does, and is damped over the rest.
- **Effect**: changes the sounds linked to it, wherever they are. It is one of two kinds, and keeps its settings for both:
  - **ADSR**: how loud a note is over its life, in place of its own die-away. Attack, decay and release are times up to 2 seconds.
    Sustain is the level it holds until the sound's length is up, when the release starts.
  - **Filter**: lets through low sounds, high sounds or a band between, around a cutoff, with resonance to make the cutoff stand out.
  - An ADSR can be linked to filters too, and then **sweeps** them: each note starts at the filter's own cutoff, which moves with the envelope by up to the filter's
    **Sweep** (-5 to +5 octaves, default +3). That shows on the filter's graph as a second curve with its own point to drag. Several ADSRs on one filter add up.
    On a cell with both a filter and a sound, tapping while linking goes through the filter, the sound, both and neither.
  - Several effects on one sound all apply: filters one after the other, and envelopes multiplied together.
  - Signals pass over an effect.
- A signal landing on a cell with a sound plays it, on that step. That includes the emitter's own cell.
  Signals pass through each other and through emitters.
- The grid is 9 cells wide and 15 rows high. It starts as a hexagon in the middle, with the cells round that disabled.
- At the sides of the grid, and at a disabled cell, a signal turns back the way it came on the next step. Shut in on both sides, it stays
  on its cell and lands there again each step.
- Items on a disabled cell stay there, dimmed: emitters send nothing and sounds do not play. Effects still work.
- Signals that end up on the same cell
  going the same way in time with each other become one, with the longer life of the two. A faster one passes a slower one.
- Beats are 1/8 for everything but emitters: sound lengths, rests, cups, the step button and the beat shown above the play button.
  Tempo counts quarter notes, so at 120 bpm a beat of 1/8 is 250 ms.

Browsers only allow sound after a tap, so the clock starts with your first tap on the page.

## Running it

Needs the .NET 8 SDK.

```
dotnet run --project src/Hexabeat.Web
dotnet test
```

## Layout

- `src/Hexabeat.Core`: the grid, items and signals, with no notion of real time or the browser.
  `World.Advance()` works out one step, which is a sixteenth note, the shortest beat an emitter can have. `Editor` is placing, selecting and moving items.
  `GridSave` turns the grid into JSON and back, leaving out settings at their defaults. `CompactJson` packs that into fewer
  characters: a letter for each key and word, and no quote marks, colons or spaces.
- `src/Hexabeat.Web`: the Blazor WebAssembly app. `BeatView.razor` draws the board, tools and popups and runs the clock. It
  works steps out 100 ms ahead of the audio clock, so notes land exactly on time however late a timer fires.
- `tests/Hexabeat.Tests`: tests for the core.

To add a sound, add it to `Sound.All` in `Items.cs`, with a frequency in `SoundTile`, and give it a border, a look and a voice where `BeatView.razor` has the guitar's, then a jiggle and how it sounds in `index.html`. To add a wave, add it to `Wave`, give it a border in `HexShape.Border()`, a jiggle in `jiggles` in `index.html` and its
Web Audio name in `BeatView.Voice()`. To add a drum, add it to `Drum`, with a frequency in `SoundTile`, a border and a jiggle in the same places, and how it sounds in `voices` in `index.html`.
To add an engine item, add it to `EngineKind`, give it an icon in `EngineIcon.razor` and its behaviour in `World.Advance()`.
A new setting on a tile also needs adding to `GridSave`, with a default for grids saved before it.
Never change one of its defaults after that, as saves leave out what is at its default. Give the setting's name, and any new
kind's, a letter of its own in `CompactJson`. One without is written out in full, which works but is longer.

## Workflows

- **Build and test** runs on every push to `main` and every pull request.
- **Deploy to GitHub Pages** runs when started by hand: Actions > Deploy to GitHub Pages > Run workflow, or
  `gh workflow run pages.yml`. It needs a one-time setup: Settings > Pages > Source: "GitHub Actions".
