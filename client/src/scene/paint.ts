// Flat materials by colour, made once each, so that nothing is left behind from one fight to the next.

import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import type { Scene } from '@babylonjs/core/scene';

export class Paint {
  private readonly made = new Map<string, StandardMaterial>();

  constructor(private readonly scene: Scene) {}

  /** `glow` colours show the same however they are lit. */
  of(color: string, glow = false, alpha = 1): StandardMaterial {
    const key = `${color}|${glow}|${alpha}`;
    let material = this.made.get(key);
    if (!material) {
      material = new StandardMaterial(key, this.scene);
      const value = Color3.FromHexString(color);
      material.diffuseColor = glow ? Color3.Black() : value;
      material.emissiveColor = glow ? value : Color3.Black();
      material.specularColor = Color3.Black();
      material.alpha = alpha;
      material.disableLighting = glow;
      this.made.set(key, material);
    }
    return material;
  }
}
