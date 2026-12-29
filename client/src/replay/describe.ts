// An event as a line of the combat log. Null for what is not worth a line.

import type { FightEvent } from './types';

export interface Names {
  unit(id: number): string;
  source(id: string): string;
  status(id: string): string;
}

export function describe(e: FightEvent, names: Names): string | null {
  const who = e.unitId === undefined ? '' : names.unit(e.unitId);
  const to = e.targetId ? names.unit(e.targetId) : '';
  switch (e.type) {
    case 'damage':
      return `${who} ${names.source(e.sourceId!)} → ${to} ${e.amount}${e.crit ? ' คริติคอล' : ''}` +
        (e.absorbed ? ` (โล่กัน ${e.absorbed})` : '');
    case 'miss':
      return `${who} ${names.source(e.sourceId!)} → ${to} พลาด`;
    case 'heal':
      return `${who} ${names.source(e.sourceId!)} → ${to} ฟื้น ${e.amount}`;
    case 'shieldGain':
      return `${who} ${names.source(e.sourceId!)} → ${to} โล่ ${e.amount}`;
    case 'cast':
      return `${who} ใช้ ${names.source(e.skillId!)}`;
    case 'castStart':
      return `${who} กำลังร่าย ${names.source(e.skillId!)}`;
    case 'castInterrupted':
      return `${who} ถูกขัด ${names.source(e.skillId!)}`;
    case 'statusApply':
      return `${to} ติด ${names.status(e.status!)}`;
    case 'death':
      return `${who} ตาย`;
    case 'wave':
      return `ระลอกที่ ${e.wave} เข้าสนาม`;
    case 'end':
      return e.outcome === 'victory' ? 'ชนะ' : 'แพ้';
    default:
      return null;
  }
}
