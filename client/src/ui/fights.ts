// The fights the test page plays: public/fights.json, each sent to the server as it stands.

export interface FightChoice {
  id: string;
  name: string;
  request?: unknown;
  variants?: { id: string; name: string; request: unknown }[];
}

export const requestOf = (fight: FightChoice, variant: string): unknown =>
  fight.variants ? (fight.variants.find((v) => v.id === variant) ?? fight.variants[0]).request : fight.request;
