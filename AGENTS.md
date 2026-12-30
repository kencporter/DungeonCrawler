# Working on Dungeon Crawler

Instructions for AI coding tools. People should start with the [README](README.md).

This is a family project, made for fun. Keep changes small and simple.

## Stay true to the game

- The README is the design. Check its "Core design (decided)" list before adding or changing how the game plays.
- If something isn't on that list, or is under "Ideas to explore" or "Still to decide", ask before building it.
- Prefer fewer but more meaningful fights over more monsters.
- All code, names, art, maps, monsters and spells must be original.
- When a change makes the README out of date, update it in the same pull request.

## Running and testing

It's a Windows Forms game on .NET 10, so it only runs on Windows. There is no server or database.

- Play: `play.cmd`
- Test everything: `dotnet run --project src -- --check`
- Test and save screenshots: `dotnet run --project src -- --check <folder>`

GitHub runs the checks on every pull request and keeps the screenshots with the run as `screenshots`. If you can't run Windows programs, push a branch, open a pull request and use those.

- Add a check for each new rule or fixed bug, in the `*Checks.cs` file it belongs to.
- Look at the screenshots after changing anything on screen, including the small-window ones.
- After changing combat, monsters or gear, compare the practice fights printed by the checks with those from `main`. They give the same results every time, so any difference comes from your change.
- The checks don't press keys or click buttons. Say so if a change needs trying by hand.

## Where things are

Everything is in `src`:

- `data/*.json`: the numbers for monsters, weapons, armor, spells and rules. Comments are allowed.
- `levels/*.txt`: the maps. Ken also edits these with the level editor (L on the title screen).
- `Game.cs`: exploring, turns, torches and the town. `Battle.cs`: combat and how monsters behave.
- `Rules.cs`, `Party.cs`, `Pack.cs`, `Level.cs`: rules and gear, characters, groups of monsters, maps.
- `SaveGame.cs`: saved games.
- `MainForm.cs`: the window, keys and mouse. `Screen.cs`, `Ui.cs`, `Renderer.cs` and the `*View.cs` files: drawing.
- `Sprites.cs`: the monster art.

Keep the rules of the game out of the drawing code.

## Good to know

- A new monster, weapon or piece of armor is usually just a line of data. A new kind of spell needs code in `Battle.cs`.
- Monster art is a 16x16 grid of letters, one per colour. Only the left 8 columns are written, and the right side mirrors them. Weapons and other one-sided details are added as `x,y,width,height,colour`.
- Dark outlines disappear against dark walls, and brown fades into torchlit stone. Check art in the screenshots, not just on its own.
- Older saved games must keep working. A new saved value needs a sensible default, or an upgrade step in `SaveGame.Read`.
- Changing a level's walls, torches, stairs or darkness makes saved games start that level afresh. Changing its monsters or name does not.

## House style

- Match the code around you: compact C#, with comments only where the reason isn't obvious.
- Write commit messages as plain sentences, such as "Add a town above the dungeon".
- Work on a branch and open a small pull request for each change. Let Ken or Nate merge it.
- Write for players in plain, friendly words, both in the game and in the README.
