// The model files, each loaded once and copied for whoever wears it.

import { LoadAssetContainerAsync } from '@babylonjs/core/Loading/sceneLoader';
import type { AssetContainer, InstantiatedEntries } from '@babylonjs/core/assetContainer';
import { PBRMaterial } from '@babylonjs/core/Materials/PBR/pbrMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import type { Scene } from '@babylonjs/core/scene';
import { Rim } from './rim';
import type { Theme } from './theme';
import '@babylonjs/loaders/glTF/2.0/glTFLoader';
import '@babylonjs/loaders/glTF/2.0/Extensions/KHR_mesh_quantization';

export class Assets {
  private readonly loading = new Map<string, Promise<AssetContainer>>();
  private readonly loaded = new Map<string, AssetContainer>();
  private readonly tinted = new Map<string, PBRMaterial>();

  constructor(private readonly scene: Scene, private readonly base: string, private readonly theme: Theme) {}

  async load(names: Iterable<string>): Promise<void> {
    await Promise.all([...names].map(async (name) => {
      let pending = this.loading.get(name);
      if (!pending) {
        pending = LoadAssetContainerAsync(new URL(`models/${name}.glb`, this.base).href, this.scene, {
          pluginOptions: { gltf: { animationStartMode: 0 } },
        });
        this.loading.set(name, pending);
        // One that failed is asked for again the next time.
        pending.catch(() => this.loading.delete(name));
      }
      const container = await pending;
      if (!this.loaded.has(name)) for (const material of container.materials) this.tone(material);
      this.loaded.set(name, container);
    }));
  }

  /** A copy of a model that has been loaded; disposing it leaves the file's own untouched. */
  copy(name: string, tint?: string): InstantiatedEntries {
    const container = this.loaded.get(name);
    if (!container) throw new Error(`model '${name}' is not loaded`);
    const copy = container.instantiateModelsToScene((source) => source, false);
    for (const group of copy.animationGroups) group.stop();
    if (tint) {
      for (const root of copy.rootNodes) {
        for (const mesh of root.getChildMeshes()) {
          if (mesh.material instanceof PBRMaterial) mesh.material = this.tintOf(mesh.material, tint);
        }
      }
    }
    return copy;
  }

  // Puts a model in the light of the theme: darker, duller, and lit along its edges.
  private tone(material: unknown, tint = Color3.White()): void {
    if (!(material instanceof PBRMaterial)) return;
    const { shade, rough, rim, rimPower } = this.theme.models;
    material.albedoColor = tint.multiply(Color3.FromHexString(shade)).toLinearSpace();
    material.maxSimultaneousLights = this.theme.lights.reach;
    if (rough !== null) {
      material.roughness = rough;
      material.metallic = 0;
    }
    if (rimPower > 0) new Rim(material, Color3.FromHexString(rim).toLinearSpace(), rimPower);
  }

  private tintOf(material: PBRMaterial, tint: string): PBRMaterial {
    const key = `${material.uniqueId}|${tint}`;
    let made = this.tinted.get(key);
    if (!made) {
      made = material.clone(key);
      this.tone(made, Color3.FromHexString(tint));
      this.tinted.set(key, made);
    }
    return made;
  }
}
