// What public/models.json says, and which of it stands for a unit.

import type { UnitLook } from '../replay/types';

export interface UnitModel {
  model: string;
  holds?: string;
  offHand?: string;
  shield?: string;
  tint?: string;
  scale?: number;
}

export interface WeaponModel {
  model?: string;
  shape?: 'bow' | 'spear' | 'hammer' | 'scepter';
  attack: string;
  idle?: string;
  hand?: 'l' | 'r';
}

export interface ClipData {
  animation: string;
  loop?: boolean;
  lengthMs?: number;
  impact?: number;
}

export interface Models {
  height: number;
  character: Record<string, UnitModel>;
  enemy: Record<string, UnitModel>;
  companion: Record<string, UnitModel>;
  weapons: Record<string, WeaponModel>;
  clips: Record<string, ClipData>;
}

export interface Outfit {
  /** Null for what has no model: it is drawn as a wooden pawn with its name. */
  unit: UnitModel | null;
  weapon: WeaponModel | null;
  offHand: WeaponModel | null;
}

const own = <T>(table: Record<string, T>, key: string | null | undefined): T | null =>
  key != null && Object.hasOwn(table, key) ? table[key] : null;

export function outfit(models: Models, look: UnitLook | undefined): Outfit {
  const unit = !look ? null
    : look.kind === 'character' ? own(models.character, look.class)
    // What rose from a fallen enemy goes by the enemy's name.
    : own(look.kind === 'companion' ? models.companion : models.enemy, look.ref);
  // What is really held wins; a unit with no weapon of its own is drawn with the one that suits it.
  const weapon = own(models.weapons, look?.weapon ?? unit?.holds);
  const offHand = own(models.weapons, look?.offHand ?? unit?.offHand);
  return { unit, weapon, offHand };
}
