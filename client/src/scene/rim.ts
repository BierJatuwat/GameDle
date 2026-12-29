// A thin light along the edge of a model, so that it stands out from ground as dark as itself.

import { MaterialPluginBase } from '@babylonjs/core/Materials/materialPluginBase';
import type { PBRMaterial } from '@babylonjs/core/Materials/PBR/pbrMaterial';
import type { UniformBuffer } from '@babylonjs/core/Materials/uniformBuffer';
import type { Color3 } from '@babylonjs/core/Maths/math.color';

const CODE = {
  // From above more than from below, as from a moon behind it.
  CUSTOM_FRAGMENT_BEFORE_FINALCOLORCOMPOSITION: `
    float rimEdge = pow(1.0 - clamp(dot(normalW, viewDirectionW), 0.0, 1.0), 2.6);
    finalEmissive += rimLight.rgb * rimLight.a * rimEdge * (0.35 + 0.65 * clamp(normalW.y * 0.6 + 0.5, 0.0, 1.0));`,
};

export class Rim extends MaterialPluginBase {
  constructor(material: PBRMaterial, private readonly color: Color3, private readonly power: number) {
    super(material, 'Rim', 200, undefined, true, true);
    this.doNotSerialize = true;
  }

  override getClassName(): string {
    return 'Rim';
  }

  override getUniforms(): { ubo: { name: string; size: number; type: string }[]; fragment: string } {
    return { ubo: [{ name: 'rimLight', size: 4, type: 'vec4' }], fragment: 'uniform vec4 rimLight;' };
  }

  override bindForSubMesh(uniforms: UniformBuffer): void {
    uniforms.updateColor4('rimLight', this.color, this.power);
  }

  override getCustomCode(type: string): Record<string, string> | null {
    return type === 'fragment' ? CODE : null;
  }
}
