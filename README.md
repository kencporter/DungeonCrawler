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
- **Listening:** the sharpest Perception in the party counts, and they hear things up to Perception minus 2 squares away. At that distance they only notice a noise. Each square closer tells them one thing more: its direction, then the kind of monster, then roughly how many, and then exactly who is there. With Perception 9 that is at 7, 6, 5, 4 and 3 squares. They remember what they learned until the sound is gone, and seeing monsters always tells them everything. The map marks a sound with a "?" once they know its direction, or the number of monsters once they know it.
- **Seeing your reach:** in a fight, blue tiles are within walking distance, and green ones are further but could still be attacked this turn, after walking.
- **Being noticed:** each turn, monsters have a chance to notice you. It is higher up close and in good light, and lower with a stealthy character to guide the party. They may grow uneasy first, and noticing you takes them a turn.
- **Attacking from a distance:** monsters in sight two squares straight ahead can be attacked from there (G), so bows, slings and spells reach them before they reach you. If they hadn't noticed you, they lose their first round. Monsters that have already fought you stay on guard until you next return from town, so shooting and running away works only once.
- **Hiding:** H puts out the torch, and the party keeps still until they do something else. Light, distance, noisy armor (chain, breastplate and plate) and the best Stealth in the party decide whether monsters find them. Nobody can hide while being watched, but hunters who lose sight of the party search where they last saw them, then give up. Letting monsters that could have found you pass earns half their XP, once per group, and beating them later earns the other half. If they find you, it's a normal fight, not an ambush.
- **Patrols:** some groups walk a fixed route through the level, opening and closing doors, so you can learn it and avoid or ambush them. Others stay near home, and go back there after a chase. Routes keep away from where the party comes in.
- **Weak monsters run from a strong party (to be built):** groups the party has outgrown by 2 levels scatter when they notice it, so old halls don't mean the same easy fights again. Rats, spiders and goblins run; skeletons and oozes are mindless and never do, and ogres stand their ground. Running gives the party no XP or gold. The party can still catch them by surprise or chase them, and cornered monsters fight back.
- **Cleared places stay quiet for a while (to be built after that):** each time the party leaves town, a place they cleared has about a 50% chance of being filled again. Half the time the old group is back, and otherwise something else from that level has moved in. Groups left alone stay where they were. The 50% is a first guess, to be checked against how much XP the party needs.
- **A boss on every level after the first:** so far that is the ogre on the second, and the third is still waiting for its own. Each one is beaten only once: it never comes back, even if it was driven off rather than killed, so returning to the dungeon doesn't mean the same big fight again.
  - *Running away or losing* leaves the boss waiting, back at full health, so it can't be worn down over several trips.
  - *Its lair* (to be built with cleared places) doesn't stay empty forever: an ordinary group may move in later, but never the boss.
  - *It guards something worth having* (to be built with treasure), such as a magic weapon or a pile of gold.
  - *Each boss has a trick of its own,* with a warning, like the ogre raising its club, so players can learn how to beat it.
- **The third floor, The Bone Vaults:** its stairs are in the ogre's lair. Ghouls, gargoyles and the restless dead live here, for a party of about level 4. Still to come: its boss, and goblins who cast hexes on the party.
- **Every step is a turn:** the world only moves when you do.
- **Awareness:** you may sense monsters around you before you meet them. Skills and attributes change how much you can tell.
- **Tactical combat:** fights move to a top-down, turn-based grid where positioning matters.
- **Marching order:** the first two in the party walk in front and meet monsters first; the other two walk behind. Change it at any time outside a fight, with the arrows on the party's cards, or Shift and the arrow keys on a character sheet. When someone in front dies, the next one steps up. An ambush scatters everyone.
- **Brace behind a shield:** whoever has a shield in hand can give up moving to be 15% harder to hit until their next turn, and still act. A shield put away to hold the torch doesn't count.
- **Move and act:** on their turn, a character can move and take an action. Attributes, armor, level and skills affect how far they move and what they can do.
- **Full and quick actions:** everyone starts with one full action per turn. Quick actions are for melee fighters: rank 3 in Blades, Bludgeons or Shields earns one each round. (To be built with leveling up.) Mages grow through more magic and better spells instead.
- **Each melee skill has its own quick action (to be built):** Blades strikes another enemy beside you after a kill, Bludgeons knocks an enemy back a tile after a solid hit, and Shields braces after attacking.
- **Reactions use a quick action (to be built):** save it to strike an enemy that moves away from a tile next to you, so an experienced fighter controls the tiles around them. Using it on your own turn means not having it to stop someone slipping past.
- **Each kind of monster picks its own targets:** players can learn each one's habits and use them.
  - *Rats and oozes* attack whoever is closest, at random if several are.
  - *Skeletons* attack whoever hit them last. Until somebody does, they go for whoever is closest.
  - *Goblins* are cunning, and still pick the weakest in reach.
  - *Spiders* still run for whoever has the least armor.
  - *Ogres* attack whoever has hurt them the most.
  - *Ghouls* smell blood: they run past the others to whoever has lost the most of their health. Until somebody is hurt, they go for whoever is closest.
  - *Gargoyles* attack whoever is closest.
- **Gargoyles stand like statues:** nobody hears one from further than the next square until it moves, however sharp their ears. Their stone skin blocks 4 damage and resists slashing, so bring bludgeons or magic.
- **Ogres are a match for a whole party:** they strike twice a turn. At half health an ogre gives up one attack to raise its club, as a warning, and its next blow does three times the damage. It does this once in a fight. Sleep or Dread makes it lower the club, and if nobody is in reach when it comes down, the blow is wasted.
- **Stronger monsters react too (to be built):** weak ones like rats and goblins never do, so slipping past them is safe. Tougher ones can strike when you move away from them, but only with a melee weapon: archers can't.
- **Shadow spoils your aim:** shooting, slinging or casting at a monster in the dark is 20% less likely to hit, and the odds say so. Striking up close isn't affected, and neither are monsters. The torch only lights what its bearer can see, so where they stand matters.
- **Bows need room:** nobody can shoot an enemy right beside them, so archers draw a hand weapon instead (goblin archers have a knife). Shooting past an enemy beside you at someone else is 30% less likely to hit. From rank 3 in Ranged an archer can shoot anyone, close or not, at the same -30%.
- **Spells need room too:** an enemy beside the caster has a 30% chance to spoil a spell, which costs the action but not the cast. Harmful spells can't be aimed at that enemy. Firebolt, Star Darts, Star Storm, Blink, Trade Places and Mending Touch work as well as ever.
- **Getting away takes steps:** leaving an enemy beside you costs 2 extra steps, and more for each one. Most can slip away from one, but from two only by running or with high Agility. It holds monsters back just as much, so fighters protect the people behind them. Enemies caught by surprise don't hold anyone.
- **Rolling to hit:** an attack hits solidly, lands a glancing blow for half damage, or misses. The odds are shown before you commit.
- **Defenses stack:** a glancing blow is halved first, then armor and shields reduce what's left. A blow that lands always does at least 1 damage.
- **Wounds matter:** the more damage a character or monster has taken, the less they can do on their turn, but never nothing at all. Weakening several enemies can be as useful as killing one.
- **Thin walls on the map:** walls sit between squares, so every square is usable. Each side of a square can be open, a wall, a door or a secret door.
- **Combat zooms in:** each map square becomes 4x4 battle tiles (to be tested), and thin walls become solid tiles. This leaves room for bigger groups and large monsters.
- **Party of four, no fixed classes:** each character becomes what you make of them.
- **Shared XP:** picking a lock, winning a battle and so on earn every party member the same XP, so everyone levels up together.
- **Diminishing returns:** easy challenges give less XP as you level, down to nothing. To keep advancing, take on harder monsters, locks and traps. Goblins, for example, are worth a quarter less for each level gained, and nothing from level 5.
- **Level 12 is the top:** each level gives 1 attribute point and 3 skill points, enough by the end for two rank 5 masteries and a little more. The last dungeon levels are built to challenge a level 12 party with good gear, so grinding can't outgrow them.
- **New characters are not good at everything:** they have 6 points for attributes, enough for one 7 and one 6, so being clever, quick and tough all at once has to wait.
- **New characters start at 7 or less:** that leaves something to grow into. The first 8 can come at level 3, since it costs 2 points.
- **No attribute goes above 10:** getting there from 4 costs 10 points of the 17 a character ever gets, so nobody has two of them at 10.
- **Bonuses stay small (like "bounded accuracy" in D&D):** a bonus to hit is worth the same at every level, there are few of them, and magic items stop at +3 and stay rare. Tougher monsters come from more health, better defenses and nastier tricks.
- **Choices at level-up:** improve attributes and skills, and unlock new weapons, armor and spells.
- **Leveling up happens in town and costs gold:** you earn the XP in the dungeon, but have to get home to use it. Level 2 takes 150 XP, level 3 takes 400, level 4 takes 800, and so on up to 13,500. Each character pays for their own training: 10 gold to leave level 1, 20 to leave level 2, and so on.
- **Better skills open with levels:** rank 3 from level 3, rank 4 from level 5 and rank 5 from level 8. Points can be saved up. A point can be taken back until you leave the trainers, but not after that.
- **Separate points:** attributes and skills each have their own points, so they never compete.
- **Rising costs:** each improvement costs more than the last. A character can reach at most 2-3 capstone abilities, and a generalist won't max out any tree.
- **Health grows with level:** each level adds half of Endurance, so the tough end up with far more health than the frail. Raising Endurance later counts for the levels already gained.
- **Health and armor are separate:** Endurance gives more HP. Skill points unlock better armor, which reduces the damage taken (plate reduces physical damage, for example) by a fixed amount per hit.
- **Armor takes strength as well as skill:** even leather needs Strength 5, and plate needs 8, so protection is a real choice for mages and thieves. New characters only start with gear they can handle. A padded robe from the shop blocks a little and needs nothing.
- **Weapon skills go by type:** Blades (daggers, swords, axes), Bludgeons (clubs, maces, mauls) and Ranged. Two-handed weapons come at higher ranks.
- **Three damage types:** slashing, piercing and bludgeoning. Monsters can be weak or resistant to each, and bludgeoning ignores some armor.
- **Every weapon has its own damage range:** daggers are steady, axes and mauls are wild. At the same rank, swords do more damage than bludgeons, which are better against heavy armor and bone.
- **Capstone weapons at rank 5:** Blades unlocks the longsword (leaves a hand for a shield) and the two-handed sword; Bludgeons unlocks the great hammer.
- **Strength hits, Agility avoids being hit:** all melee weapons use Strength, except daggers, which use Agility when it is higher. Agility also gives extra steps and earlier turns.
- **Heavy armor limits dodging:** at most 6 Agility counts in chain and 4 in plate, so soaking up damage and staying nimble are two different ways to survive.
- **Gear needs strength as well as training:** weapons and armor ask for Strength, bows for Agility.
- **Anyone can equip anything, but badly:** each attribute point or skill rank they are short costs 10% to hit with a weapon or shield, or a step per turn in armor. Armor and shields they can't handle also give spells a 15% chance per point to fail in a fight, up to 95%. A mage strong enough and trained for plate casts normally in it.
- **The shop sells anything to anyone:** what a character would be clumsy with is shown in red, and isn't readied when bought. It stocks better gear than new characters start with.
- **Capstone weapons are only found in the dungeon:** like the magic staffs, they are never sold in the shop. (Finding treasure is still to be built.)
- **Weapon ranks add damage:** each rank in Blades, Bludgeons or Ranged gives +5% to hit, and each one after the first also adds 1 damage. A master at rank 5 has +25% to hit and +4 damage.
- **Monsters have a Defense number:** it sets how hard they are to hit, whether from speed, parrying or magic, so a slow knight can be as hard to hit as a quick spider. Today's monsters keep a Defense equal to their Agility. Armor is separate: it reduces the damage of blows that land.
- **Mastery beats weak monsters, but not strong ones:** a level 10 fighter who specialized should land a solid hit on a goblin about 95% of the time, but only about 50-60% on end-game monsters (Defense 12-14). There is always at least a 5% chance to miss.
- **Magic weapons (to be built with treasure):** each plus, up to +3, gives +5% to hit and +1 damage. A few special ones do something of their own, such as a flaming sword. They are found in the dungeon, never sold in the shop.
- **Fighting at range takes training:** even a sling needs a rank in Ranged. Without any, the chance to hit drops by 25%, so an average person lands a solid hit on a goblin only 15% of the time. Slings come from the shop, and nobody starts with one.
- **Slings are the simplest ranged weapon:** weak, but they need only one hand and have unlimited stones. One in the pack is used automatically when nobody is within reach of the weapon in hand.
- **Staffs are Bludgeons rank 1:** both hands, and they block 1 damage. Like the cudgel, they come from the shop, so nobody starts with one. Characters without a weapon skill begin with empty hands.
- **Mages always have something to do:** Firebolt is free to cast, but modest, a little better than a shortbow. Magic is for the spells that matter.
- **Star Darts never miss:** three weak darts of light, aimed one at a time at the same enemy or different ones. Shadow, bracing and enemies close by don't spoil them. It is the first attack spell of the Arcane school.
- **Magic staffs are the mages' capstone (to be built after leveling up):** they need Bludgeons 1, rank 5 in a school of magic, and Intellect or Spirit 8. Found deep in the dungeon, not bought. All of them glow like a torch, and each school's staff strengthens its own spells (a stronger Firebolt, for example).
- **Casts for each spell level:** every spell uses one cast of its own level, and resting in town restores them all. Free spells such as Firebolt don't use a cast. Each rank in a school opens that level of its spells.
- **Casts grow like a staircase:** level 1 spells start with as many casts as the ceiling allows. Casts for spell levels 2, 3, 4 and 5 start at 1, at character levels 2, 3, 5 and 8, and grow by 1 with each level after that. Somebody who gains the rank later has as many as their level gives, and somebody who has it early gets 1.
  - *The ceiling* is half of Intellect or Spirit (rounded down): nobody has more casts of any one spell level than that. So a higher attribute still means more magic.
  - *Spell levels 4 to 6 (to be built)* come one at a time, two spells for each school, along with deeper floors and monsters worth casting them at. Level 6 takes a sixth rank, for 6 more points, which opens at level 11.
  - *For example,* a wizard who puts everything into Intellect and one school:

    | Level | Intellect | Casts for spell levels 1 to 6 | In all |
    |---|---|---|---|
    | 1 | 7 | 3 | 3 |
    | 2 | 7 | 3, 1 | 4 |
    | 3 | 8 | 4, 2, 1 | 7 |
    | 4 | 8 | 4, 3, 2 | 9 |
    | 5 | 9 | 4, 4, 3, 1 | 12 |
    | 6 | 9 | 4, 4, 4, 2 | 14 |
    | 7 | 10 | 5, 5, 5, 3 | 18 |
    | 8 | 10 | 5, 5, 5, 4, 1 | 20 |
    | 9 | 10 | 5, 5, 5, 5, 2 | 22 |
    | 10 | 10 | 5, 5, 5, 5, 3 | 23 |
    | 11 | 10 | 5, 5, 5, 5, 4, 1 | 25 |
    | 12 | 10 | 5, 5, 5, 5, 5, 2 | 27 |

- **Two kinds of magic, two sets of casts:** Elemental and Arcane use Intellect; Restoration, Warding and Hexes use Spirit. Schools that share an attribute share its casts, and the best rank among them decides which levels have any. A character can train in both kinds, but has to split their points.
- **A new spell each level:** at every level-up a caster learns one spell, from any school and level they have opened. It can be saved for later. Someone who takes up magic late starts with one spell, however many levels they have. New characters pick their first spells by the points spent on Intellect or Spirit, whichever is higher, so points that cost double (beyond 6) give two. At average (4) they know none. Raising the attribute later gives more casts and stronger spells, not more spells known.
- **Spells for levels 2 and 3:** two for each school at each level. Levels 4 to 6 come later. Cleanse and Unravel wait until monsters can poison or enchant the party, since until then they would do nothing.

  | School | Level 2 | Level 3 |
  |---|---|---|
  | Elemental | *Frost Grip:* damages and slows one enemy<br>*Arc:* lightning that jumps to a second enemy | *Fire Burst:* burns everyone in 4 by 4 tiles, friends too<br>*Ice Wall:* blocks tiles for a few rounds |
  | Arcane | *Wayfinding:* shows the map around you<br>*Unravel (to be built):* ends the magic on someone | *Trade Places:* swaps any two people in a fight<br>*Star Storm:* eight darts instead of three |
  | Restoration | *Cleanse (to be built):* cures poison and slowing<br>*Mending Touch:* a big heal for someone beside you | *Circle of Mending:* heals the whole party<br>*Second Wind:* an ally acts again this round |
  | Warding | *Lantern:* light with no torch in hand<br>*Thorns:* hurts whoever attacks an ally | *Shield Circle:* wards everyone nearby<br>*Hold the Line:* enemies can't get past an ally |
  | Hexes | *Blind:* the target mostly misses<br>*Weaken:* its hits do less damage | *Dread:* a group of enemies runs away<br>*Sleep:* the target is out for 3 rounds, or until it is hurt |

- **Spells and full hands (to be built):** until then, anyone can cast with both hands full.
  - *Spirit spells* (healing, wards and hexes) work whatever the caster is holding, so a healer can carry a mace and shield.
  - *Mending Touch* is the exception: it takes a hand, so a healer with a shield lowers it until their next turn. One with a torch and a weapon tucks the weapon away for a moment, at no cost.
  - *Intellect spells* (fire, frost, lightning and the Arcane school) need a free hand or a staff. A wizard with a torch in one hand needs the other one empty. Later, a few spells will work with both hands full, for those who mix melee and magic.
  - *A shield steadies Spirit spells:* with one they are trained for, an enemy beside the caster spoils a spell 15% of the time instead of 30%.
- **Magic shows on the battlefield:** rings mark who has it on them, blue for wards, green for thorns, gold for holding the line and purple for hexes. Aiming a blast shows the tiles it fills, and warns when a friend is among them.
- **Hexes can be resisted:** the mind resists Sleep and Dread, and the body resists Slow, Blind and Weaken. Monsters have a number for each, and characters will use Spirit for the mind and Endurance for the body once monsters can cast hexes. A hex has a 50% chance to work when the caster's Spirit matches that number, and each point of difference changes it by 5%. Each rank in Hexes above the spell's level adds 5%. The chance shows while aiming.
- **Resisting isn't a total miss:** like a glancing blow, a resisted hex still does something. Slow, Blind and Weaken last 1 round instead of 3, and someone who resists Sleep or Dread is slowed for a round.
- **Nobody falls asleep twice:** sleep lasts 3 rounds at most, and whoever has woken from it can't be put to sleep again in that fight. That makes Sleep best against one enemy among several, rather than a way to beat a big one on its own.
- **The mindless feel no fear and never sleep:** Dread and Sleep do nothing to skeletons and oozes, and can't be wasted on them. Slow, Blind and Weaken do work, since they trouble the body rather than the mind.
- **A conjured lantern doesn't help you hide:** it dims while the party hides, and comes back afterward.
- **Changing spells happens only in town, never in the dungeon:** each level-up gives one free change, and any others cost 20 gold.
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
- Next for Perception (agreed): sharp eyes catch movement just beyond the torchlight; secret doors are sensed in passing
- Monsters have to notice you too; whoever notices first gets the advantage
- Light and noise affect who notices whom
- Traps, monsters and other effects can put torches out
- Better light later on: spells, besides the glowing magic staffs
- Throwing knives (one hand, short range, Ranged 1)
- Better-made weapons for ranks 3 and 4, sold in town or found
- Monsters weak to slashing (slimes?) and to piercing (giant spiders?)
- The battlefield matches where the fight starts (corridor, room, doorway)
- Battlefields around 14x14 (a 3x3 area of the map), fewer but more meaningful fights, and fleeing by reaching the edge

## Running it

**Just to play:** download `DungeonCrawler.zip` from the [latest test version](https://github.com/kencporter/DungeonCrawler/releases/latest), unzip it and double-click `DungeonCrawler.exe`. Nothing else to install.

**From the code:** double-click `play.cmd` (needs the .NET 10 SDK).

**To publish a new test version:** on GitHub, open Actions, choose "Publish a download" and press "Run workflow". It's public, so anyone can download it.

**Level editor:** press L on the title screen to draw levels, and P to walk around them. With the monster tool, R makes a group walk a route or be the level's boss. It saves to `src/levels` as plain text files, which can also be edited by hand, and keeps the previous versions in `%LOCALAPPDATA%\DungeonCrawler\level-backups`. Changing walls, torches, stairs or darkness makes saved games start that level afresh; changing monsters or names does not.

**Menu:** Esc opens it, to save, load the last save or go back to the title screen. In a fight you can't save, and leaving takes you back to just before it. Closing the window saves too.

**Fights:** monsters of the same kind are numbered, the battle log on the right scrolls with the mouse wheel, and P changes the pace (Slow, Normal or Fast). While exploring, L shows all messages.

All the numbers are in `src/data`: `monsters.json`, `weapons.json`, `armor.json` (with shields) and `spells.json`, with characters and combat in `rules.json`. A new monster without artwork borrows the goblin's. The game saves to `%LOCALAPPDATA%\DungeonCrawler\saves`, and starting a new game keeps the last five parties there, the latest as `previous-party.json`.

**New game:** play right away with the ready-made party (a fighter, healer, wizard and thief, good for testing and for newcomers), or create your own four.

To test everything: `dotnet run --project src -- --check`. It also plays hundreds of automatic fights and prints how hard each group of monsters is.

A new party starts in town with 30 gold, and Enter takes it down into the dungeon. The stairs up from the first level lead back to town, to rest, revive the dead, shop, train and save. The town reminds you of any spell still to choose, and if your torch is out when you leave, the game reminds you to light it. Slain monsters leave gold, and a beaten party loses half of theirs. Monsters return each time you go back down, apart from bosses you have beaten.

Still simplified: resting and reviving are free, and the fallen are carried along automatically. Next come weak monsters that run away and cleared places that stay quiet, spells that need a free hand, then quick actions and reactions.

## Milestones

- [x] 1. Walk around small levels in first person (prototype: two 10x10 levels)
- [x] 2. Create a party, with a torch bearer, character sheets and saving
- [x] 3. Fight on the tactical grid: roaming monsters, move and act, wounds, first spells, falling and fleeing
- [x] Level editor
- [ ] 4. Return to town, heal, shop and save
- [ ] 5. Add more levels, monsters and story

## Still to decide

- What each rank in the other skills gives, and each capstone (the draft attributes, skills and costs are in `src/data/rules.json`)
- What the sixth rank gives the other skills, and whether the capstone weapons and magic staffs move up to it from rank 5
- Setting
- Final artwork, keeping the old-school look with modern lighting
- Hand-designed levels, random levels, or a mix
- The twist that makes this game its own
