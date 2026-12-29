// The model files, each loaded once and copied for whoever wears it.

import { LoadAssetContainerAsync } from '@babylonjs/core/Loading/sceneLoader';
import type { AssetContainer, InstantiatedEntries } from '@babylonjs/core/assetContainer';
import { PBRMaterial } from '@babylonjs/core/Materials/PBR/pbrMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import type { Scene } from '@babylonjs/core/scene';
import '@babylonjs/loaders/glTF/2.0/glTFLoader';
import '@babylonjs/loaders/glTF/2.0/Extensions/KHR_mesh_quantization';

export class Assets {
  private readonly loading = new Map<string, Promise<AssetContainer>>();
  private readonly loaded = new Map<string, AssetContainer>();
  private readonly tinted = new Map<string, PBRMaterial>();

  constructor(private readonly scene: Scene, private readonly base: string) {}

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
      this.loaded.set(name, await pending);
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

  private tintOf(material: PBRMaterial, tint: string): PBRMaterial {
    const key = `${material.uniqueId}|${tint}`;
    let made = this.tinted.get(key);
    if (!made) {
      made = material.clone(key);
      made.albedoColor = Color3.FromHexString(tint).toLinearSpace();
      this.tinted.set(key, made);
    }
    return made;
  }
}
