// What a theme is made of: public/themes/<id>/theme.json.

export interface Prop {
  /** model, candle, coins or scroll; all but a model are shapes the page builds. */
  kind: string;
  model?: string;
  at: [number, number];
  scale: number;
  turn?: number;
  color?: string;
  flame?: string;
  ribbon?: string;
}

export interface Theme {
  background: string;
  lights: {
    sky: string;
    ground: string;
    ambient: number;
    sun: string;
    sunIntensity: number;
    sunDirection: [number, number, number];
    flames: { at: [number, number]; color: string; intensity: number; range: number }[];
  };
  board: { player: string; playerAlt: string; enemy: string; enemyAlt: string; line: string; rim: string };
  table: { color: string; groove: string } | null;
  /** The rings under the feet: our own character, a companion, others of the party, and enemies. */
  sides: { own: string; companion: string; player: string; enemy: string };
  bars: { back: string; hp: string; hpEnemy: string; shield: string };
  warning: { player: string; enemy: string };
  props: Prop[];
  dust: { color: string; count: number } | null;
  sound: { ambient: string | null };
  ui: Record<string, string>;
}
