// Flat materials by colour, made once each, so that nothing is left behind from one fight to the next.

import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { DynamicTexture } from '@babylonjs/core/Materials/Textures/dynamicTexture';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import type { Scene } from '@babylonjs/core/scene';

export class Paint {
  private readonly made = new Map<string, StandardMaterial>();

  /** `shade` is what the things in hands are darkened by, as the models are. */
  constructor(private readonly scene: Scene, private readonly reach: number, private readonly shade: string) {}

  /** A colour of a thing itself, toned to go with the models. */
  thing(color: string): StandardMaterial {
    return this.of(Color3.FromHexString(color).multiply(Color3.FromHexString(this.shade)).toHexString());
  }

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
      material.fogEnabled = !glow;
      material.maxSimultaneousLights = this.reach;
      this.made.set(key, material);
    }
    return material;
  }

  /** A soft dark patch, for under the feet of things that throw no shadow. */
  patch(): StandardMaterial {
    let material = this.made.get('patch');
    if (!material) {
      const texture = new DynamicTexture('patch', 64, this.scene, true);
      const brush = texture.getContext() as unknown as CanvasRenderingContext2D;
      const black = Color3.Black().toHexString();
      const fill = brush.createRadialGradient(32, 32, 0, 32, 32, 32);
      for (const [at, alpha] of [[0, 'c0'], [0.45, '90'], [1, '00']] as const) fill.addColorStop(at, black + alpha);
      brush.clearRect(0, 0, 64, 64);
      brush.fillStyle = fill;
      brush.fillRect(0, 0, 64, 64);
      texture.update();
      texture.hasAlpha = true;
      material = new StandardMaterial('patch', this.scene);
      material.diffuseColor = material.specularColor = Color3.Black();
      material.opacityTexture = texture;
      material.disableLighting = true;
      material.fogEnabled = false;
      material.disableDepthWrite = true;
      this.made.set('patch', material);
    }
    return material;
  }
}
