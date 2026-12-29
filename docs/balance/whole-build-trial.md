# Whole builds, a small trial

Data e0d0c0fd83a4, seed 1, thorough, 20 fights a stage, stages up to 100, 20 builds a line. Items at tier 5 with middle values. The builds are random, not searched for.

## Mean highest stage over every preset

| line | bare | +stat | +stat+items | +stat+items+pet |
|---|---|---|---|---|
| Fighter | 42.8 | 49.2 | 59.9 | 61.8 |
| Rogue | 42.9 | 48.6 | 59.5 | 61.7 |
| Sorcerer | 42.5 | 50.3 | 61.9 | 63.9 |
| Cleric | 46.3 | 52.5 | 64.6 | 65.9 |
| Bard | 43.7 | 51.4 | 65.6 | 65.5 |
| mixed | 43.1 | 49.5 | 61.6 | 62.7 |
| all | 43.6 | 50.3 | 62.2 | 63.6 |

## Mean highest stage by preset

| preset | bare | +stat | +stat+items | +stat+items+pet |
|---|---|---|---|---|
| swarm | 45.4 | 52.5 | 66.8 | 67.3 |
| pack | 44.8 | 51.4 | 64.6 | 65.4 |
| squad | 44.4 | 51.0 | 62.5 | 63.7 |
| duo | 44.0 | 50.8 | 60.8 | 62.7 |
| single | 44.4 | 50.7 | 64.0 | 65.2 |
| hazard | 47.4 | 54.0 | 65.2 | 66.6 |
| archers | 41.4 | 47.8 | 59.1 | 60.6 |
| dodgers | 43.0 | 50.0 | 61.8 | 62.9 |
| shieldwall | 43.7 | 50.6 | 62.0 | 63.7 |
| ritual | 42.7 | 49.4 | 60.9 | 62.0 |
| ambush | 41.2 | 47.7 | 59.3 | 61.7 |
| warband | 40.4 | 47.3 | 59.5 | 61.2 |

## Builds at the ceiling

| stage 100 | bare | +stat | +stat+items | +stat+items+pet |
|---|---|---|---|---|
| builds there against any preset | 0 | 0 | 0 | 0 |
| builds there against every preset | 0 | 0 | 0 | 0 |
| measurements there | 0 | 0 | 0 | 0 |

Measurements in each column: 1440.

## Best of each line, all presets added up

| line | build | total stage | classes | weapon | companion |
|---|---|---|---|---|---|
| Fighter | W1-0060 | 814 | Fighter 10 | staff | guardian:roar |
| Rogue | W1-0055 | 824 | Rogue 10 | spear | helper:gather-mana+cheer |
| Sorcerer | W1-0044 | 880 | Sorcerer 10 | staff | guardian:roar+curl-up |
| Cleric | W1-0027 | 877 | Cleric 10 | staff | guardian:roar+take-hit |
| Bard | W1-0046 | 879 | Bard 10 | sword | guardian:take-hit |
| mixed | W1-0005 | 869 | Rogue 3 / Bard 7 | hammer | guardian:guard-master+curl-up |

## Items each position can take

| slot | items | ids when there are 2 or fewer |
|---|---|---|
| weapon (1) | 19 |  |
| offhand (1) | 3 |  |
| head (1) | 3 |  |
| chest (1) | 2 | thunder-plate, ash-robe |
| legs (1) | 1 | traveler-trousers |
| feet (1) | 2 | storm-boots, ash-treads |
| accessory (2) | 4 |  |

## How long it takes (12 cores)

| mode | the trial (5,760 measurements) | a measurement: one build against one preset |
|---|---|---|
| thorough, 20 fights a stage | 167 s | about 29 ms of the clock, 0.35 s of one core |
| quick | 135 s | about 24 ms of the clock, 0.28 s of one core |

The four columns are averaged here. The full builds alone reach higher stages and take longer: about 34 ms
thorough and 32 ms quick, timed with 21 companions on each of three builds (252 measurements a build,
about 9 s including loading the data). Quick saves little, since the stages near a build's limit are the
ones where the first five fights do not agree, and the clear time is always measured with every fight.

## Seeded throws against the low and high rolls

Over 12 builds, 20 seeded throws each and every preset (2,880 measurements): none scored above high; 5 scored
below low, 4 of them by clear time only and 1 by a stage.

## Read with care

- The builds are random. The table shows what each part adds to a random build, not how strong a class can be.
- Only one item fits legs, and two fit chest and feet, so most builds wear the same there.
- No build reached stage 100 with middle values.
- The loadout is fitted to the room the worst item values give, so a build with middle or high values may
  leave a little capacity unused.

Run again with:

```
dotnet run -c Release --project src/IdleRpg.Sim -- trial --out docs/balance/whole-build-trial.md
```

This overwrites the file with the tables alone; the sections from "How long it takes" on are written by hand.
