# Hexabeat

A generative music app on a hex grid. Place tiles that send signals across the cells, mark cells with sounds, and
let the two make music between them.

- Pick an item from the **Engine** or **Sounds** panel, then tap a cell to place it. A cell can hold one of each:
  the engine item is the icon in its middle, the sound is the colour and pattern of its border.
- **Emitter** (engine): sends out a signal every 8 steps (`World.EmitterInterval`). The signal starts on the emitter's own
  cell and steps one cell at a time the way the arrow points, until it leaves the grid. Tap an emitter with the
  Emitter tool to turn it a sixth clockwise. All emitters send on the same step.
- **Sine** (sound): a 440 Hz sine tone.
- A signal landing on a cell with a sound plays it, on that step. That includes the emitter's own cell.
  Signals pass through each other and through emitters.
- **Erase** in each panel removes only that panel's kind of item from a cell.
- Two steps make a beat, so at 120 bpm a step is 250 ms.

Browsers only allow sound after a tap, so the clock starts with your first tap on the page.

## Running it

Needs the .NET 8 SDK.

```
dotnet run --project src/Hexabeat.Web
dotnet test
```

## Layout

- `src/Hexabeat.Core`: the grid, items and signals, with no notion of real time or the browser.
  `World.Advance()` works out one step.
- `src/Hexabeat.Web`: the Blazor WebAssembly app. `BeatView.razor` draws the board and panels and runs the clock. It
  works steps out 100 ms ahead of the audio clock, so notes land exactly on time however late a timer fires.
- `tests/Hexabeat.Tests`: tests for the core.

To add a sound, add it to `Sound.All` in `Items.cs` and give it a `.sound-<id>` colour and pattern in `app.css`.
To add an engine item, add it to `EngineKind`, give it an icon in `EngineIcon.razor` and its behaviour in `World.Advance()`.

## Workflows

- **Build and test** runs on every push to `main` and every pull request.
- **Deploy to GitHub Pages** runs when started by hand: Actions > Deploy to GitHub Pages > Run workflow, or
  `gh workflow run pages.yml`. It needs a one-time setup: Settings > Pages > Source: "GitHub Actions".
