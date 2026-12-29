// Makes public/models/ from the KayKit packs (CC0). Run it again after changing what is kept.
//   node tools/prepare-models.mjs <adventurers checkout> <skeletons checkout>
// The packs, at the commits used:
//   KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0  672074b73ba276876a19e8816ecdc5241817ab47
//   KayKit-Game-Assets/KayKit-Character-Pack-Skeletons-1.0   15b62b9bad122f72926c10fb14d622c73819fa54
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dedup, prune, quantize, resample } from '@gltf-transform/functions';
import { copyFileSync, mkdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const [adventurers, skeletons] = process.argv.slice(2);
if (!adventurers || !skeletons) throw new Error('usage: prepare-models.mjs <adventurers> <skeletons>');

/** Every animation the page may play (public/models.json names them); the rest are dropped. */
const animations = new Set([
  'Idle', '2H_Melee_Idle', 'Walking_A', 'Running_A', 'Jump_Full_Short', 'Death_A', 'Hit_A',
  'Spellcast_Raise', 'Spellcasting', 'Spellcast_Shoot',
  '1H_Melee_Attack_Slice_Diagonal', '1H_Melee_Attack_Stab', '2H_Melee_Attack_Slice', '2H_Melee_Attack_Chop',
  '2H_Ranged_Shoot', 'Dualwield_Melee_Attack_Slice', 'Unarmed_Melee_Attack_Punch_A', '2H_Melee_Attack_Stab',
]);

const packs = [
  {
    name: 'adventurers', from: adventurers, inside: 'addons/kaykit_character_pack_adventures',
    characters: ['Knight', 'Mage', 'Rogue', 'Barbarian', 'Rogue_Hooded'],
    items: ['sword_1handed', 'sword_2handed', 'axe_1handed', 'dagger', 'staff', 'wand', 'shield_round', 'shield_round_barbarian', 'spellbook_closed',
      'mug_full'],
  },
  {
    name: 'skeletons', from: skeletons, inside: 'addons/kaykit_character_pack_skeletons',
    characters: ['Skeleton_Minion', 'Skeleton_Rogue', 'Skeleton_Warrior', 'Skeleton_Mage'],
    items: ['Skeleton_Blade', 'Skeleton_Staff', 'Skeleton_Shield_Large_A', 'Skeleton_Crossbow'],
  },
];

const io = new NodeIO().registerExtensions(ALL_EXTENSIONS);
const out = fileURLToPath(new URL('../public/models/', import.meta.url));

/** Takes away what a character holds in its hands; the page hands it what its unit really holds. */
function emptyHands(document) {
  for (const node of document.getRoot().listNodes()) {
    if (node.getName().startsWith('handslot')) node.listChildren().forEach((child) => child.dispose());
  }
}

async function convert(source, target, character) {
  const document = await io.read(source);
  if (character) {
    emptyHands(document);
    for (const animation of document.getRoot().listAnimations()) {
      if (animations.has(animation.getName())) continue;
      animation.listChannels().forEach((channel) => channel.dispose());
      animation.listSamplers().forEach((sampler) => sampler.dispose());
      animation.dispose();
    }
  }
  await document.transform(
    ...(character ? [resample()] : []),
    // Empty hand slots are what weapons hang from, so leaves must stay.
    prune({ keepLeaves: true }), dedup(), quantize());
  await io.write(target, document);
  console.log(`${target.slice(out.length)}  ${Math.round(statSync(target).size / 1024)} KB`);
}

for (const pack of packs) {
  const to = join(out, pack.name);
  mkdirSync(to, { recursive: true });
  copyFileSync(join(pack.from, pack.inside, 'LICENSE.txt'), join(to, 'LICENSE.txt'));
  for (const name of pack.characters) {
    await convert(join(pack.from, pack.inside, 'Characters/gltf', `${name}.glb`), join(to, `${name}.glb`), true);
  }
  for (const name of pack.items) {
    await convert(join(pack.from, pack.inside, 'Assets/gltf', `${name}.gltf`), join(to, `${name}.glb`), false);
  }
}
