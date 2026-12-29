// What a theme is made of: public/themes/<id>/theme.json.

export interface Prop {
  /** model, candle, coins, scroll, column or rubble; all but a model are shapes the page builds. */
  kind: string;
  model?: string;
  at: [number, number];
  scale: number;
  turn?: number;
  color?: string;
  flame?: string;
  ribbon?: string;
  /** How tall a column still stands. */
  height?: number;
  /** How far a candle's flame glows; not at all when not said. */
  glow?: number;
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
    flames: { at: [number, number]; color: string; intensity: number; range: number; flicker: number }[];
    /** How many lights may fall on one surface at once, those of skills included. */
    reach: number;
    /** How strongly skills light what is around them. */
    skill: number;
  };
  board: { player: string; playerAlt: string; enemy: string; enemyAlt: string; line: string; rim: string };
  /** What the board is made of: plain colours, or stone whose face and worn edges are worked out. */
  surface: {
    kind: 'flat' | 'stone'; relief: number; cracks: number; moss: number; mossColor: string; wear: number; gloss: number;
  };
  /** How dark shadows are, 0 for none to 1. */
  shadow: number;
  /** What is done to the finished picture. */
  grading: {
    exposure: number; contrast: number; filmic: boolean;
    /** How much brighter a small picture is made, where the dark would swallow the units. */
    small: number;
    /** How much bright things glow, and how bright they must be for it. */
    bloom: number; bloomFrom: number;
    vignette: number; grain: number;
  };
  /** Far things fade into the colour; `mist` is how thick it lies on the ground around the board, in a colour of its own. */
  fog: { color: string; density: number; mist: number; mistColor: string };
  /** How the models are toned: what they are darkened by, how dull they are (null as they come), and the light on their edges. */
  models: { shade: string; rough: number | null; rim: string; rimPower: number };
  /** What the board stands on, and how far below its face that is. */
  table: { color: string; groove: string; depth?: number } | null;
  /** The rings under the feet: our own character, a companion, others of the party, and enemies. */
  sides: { own: string; companion: string; player: string; enemy: string };
  bars: { back: string; hp: string; hpEnemy: string; shield: string };
  warning: { player: string; enemy: string };
  props: Prop[];
  dust: { color: string; count: number } | null;
  sound: { ambient: string | null };
  ui: Record<string, string>;
}
