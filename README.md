# Dungeon Crawler

An original party-based dungeon crawler inspired by the classics of the early 1980s: explore in first person, fight on a top-down tactical grid.

All code, names, art, maps, monsters and spells in this project are original.

## Core design (decided)

- **Small, stacked levels:** each level is compact, and you travel up and down between them.
- **Large first-person view:** Wizardry-style exploration, but filling much more of the screen.
- **Auto-map:** the map fills in as you explore. No graph paper needed.
- **Auto-map limits:** some special areas or conditions can disrupt the auto-map.
- **Lighting varies by place:** some areas have wall torches, others are dark. Players can improve the light with carried torches or spells.
- **Torches take up a hand:** whoever carries one can't use a shield or a two-handed weapon.
- **Every step is a turn:** the world only moves when you do.
- **Awareness:** you may sense monsters around you before you meet them. Skills and attributes change how much you can tell.
- **Tactical combat:** fights move to a top-down, turn-based grid where positioning matters.
- **Thin walls on the map:** walls sit between squares, so every square is usable. Each side of a square can be open, a wall, a door or a secret door.
- **Combat zooms in:** each map square becomes 4x4 battle tiles (to be tested), and thin walls become solid tiles. This leaves room for bigger groups and large monsters.
- **Party of four**, chosen from 6-8 classes with different strengths and weaknesses.

## Ideas to explore

- Risk versus reward: push deeper, or head back to town?
- Limited magic, so every spell is a real decision
- Getting lost is part of the game
- Awareness in stages: nothing, a faint sound, direction and distance, full identification
- Monsters have to notice you too; whoever notices first gets the advantage
- Light and noise affect who notices whom
- The battlefield matches where the fight starts (corridor, room, doorway)
- Battlefields around 14x14 (a 3x3 area of the map), fewer but more meaningful fights, and fleeing by reaching the edge

## Running it

Double-click `play.cmd` (needs the .NET 10 SDK). Levels are plain text files in `src/levels`; edit one and run again to see the change.

To test the rules and maps: `dotnet run --project src -- --check`

## Milestones

- [x] 1. Walk around small levels in first person (prototype: two 10x10 levels)
- [ ] 2. Create a party
- [ ] 3. Fight something on the tactical grid
- [ ] 4. Return to town, heal, shop and save
- [ ] 5. Add more levels, monsters and story

## Still to decide

- The class list
- Setting
- Final visual style (the prototype uses simple stone textures)
- What happens when a character dies
- Hand-designed levels, random levels, or a mix
- The twist that makes this game its own
