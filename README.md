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
- **Party of four, no fixed classes:** each character becomes what you make of them.
- **Shared XP:** picking a lock, winning a battle and so on earn every party member the same XP, so everyone levels up together.
- **Diminishing returns:** easy challenges give less XP as you level, down to nothing. To keep advancing, take on harder monsters, locks and traps.
- **Choices at level-up:** improve attributes and skills, and unlock new weapons, armor and spells.
- **Leveling up happens in town and costs gold:** you earn the XP in the dungeon, but have to get home to use it.
- **Separate points:** attributes and skills each have their own points, so they never compete.
- **Rising costs:** each improvement costs more than the last. A character can reach at most 2-3 capstone abilities, and a generalist won't max out any tree.
- **Health and armor are separate:** Endurance gives more HP. Skill points unlock better armor, which reduces the damage taken (plate reduces physical damage, for example) by a fixed amount per hit.
- **Weapon skills go by type:** Blades (daggers, swords, axes), Bludgeons (clubs, maces, mauls) and Ranged. Two-handed weapons come at higher ranks.
- **Three damage types:** slashing, piercing and bludgeoning. Monsters can be weak or resistant to each, and bludgeoning ignores some armor.
- **Known spells are limited:** Intellect decides how many spells a character can know.
- **Changing spells happens only in town, never in the dungeon:** each level-up gives one free change, and any others cost gold.
- **Saving only in town:** reloading can't undo a bad moment in the dungeon. (Saving anywhere stays in for now, to help with testing.)
- **Death comes in stages:**
  - *Down:* at 0 HP a character falls and has 3 rounds to be healed or stabilized by an ally next to them.
  - *Dead:* the body must be carried home (using both of the carrier's hands) and revived for gold, or revived with rare, powerful Restoration magic.
  - *Lost:* a body left behind has to be recovered from the dungeon.
- **Replacements:** recruits hired in town join at the party's level.
- **If the whole party falls:** they wake up in town, having lost gold and perhaps some gear. In hard mode, new recruits must go down and find the bodies instead.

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

All the numbers for characters, skills and gear are in `src/data/rules.json`. The game saves to `%LOCALAPPDATA%\DungeonCrawler\saves`, and starting a new party keeps the previous one there as `previous-party.json`.

To test the rules and maps: `dotnet run --project src -- --check`

## Milestones

- [x] 1. Walk around small levels in first person (prototype: two 10x10 levels)
- [x] 2. Create a party, with a torch bearer, character sheets and saving
- [ ] 3. Fight something on the tactical grid
- [ ] 4. Return to town, heal, shop and save
- [ ] 5. Add more levels, monsters and story

## Still to decide

- What each skill rank and capstone gives (the draft attributes, skills and costs are in `src/data/rules.json`)
- Setting
- Final visual style (the prototype uses simple stone textures)
- Hand-designed levels, random levels, or a mix
- The twist that makes this game its own
