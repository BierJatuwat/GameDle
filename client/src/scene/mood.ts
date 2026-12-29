// The light of the scene and what is done to the whole picture, as the theme asks and the level of quality
// allows. A theme that asks for nothing gets the plain picture. Whatever moves here goes by the time of the
// fight and nothing else.

import type { Camera } from '@babylonjs/core/Cameras/camera';
import { DirectionalLight } from '@babylonjs/core/Lights/directionalLight';
import { HemisphericLight } from '@babylonjs/core/Lights/hemisphericLight';
import type { PointLight } from '@babylonjs/core/Lights/pointLight';
import { ShadowGenerator } from '@babylonjs/core/Lights/Shadows/shadowGenerator';
import { ImageProcessingConfiguration } from '@babylonjs/core/Materials/imageProcessingConfiguration';
import { Color3, Color4 } from '@babylonjs/core/Maths/math.color';
import { Vector3 } from '@babylonjs/core/Maths/math.vector';
import type { AbstractMesh } from '@babylonjs/core/Meshes/abstractMesh';
import { DefaultRenderingPipeline } from '@babylonjs/core/PostProcesses/RenderPipeline/Pipelines/defaultRenderingPipeline';
import '@babylonjs/core/PostProcesses/RenderPipeline/postProcessRenderPipelineManagerSceneComponent';
import { Scene } from '@babylonjs/core/scene';
import type { Theme } from './theme';

/** How much is done for looks: all of it, most of it, or only what costs little. */
export type Quality = 'high' | 'medium' | 'low';

const LEVELS = {
  high: { shadow: 2048, samples: 4, bloom: 0.5, kernel: 64, grain: true },
  medium: { shadow: 1024, samples: 2, bloom: 0.25, kernel: 48, grain: false },
  low: null,
} as const;

export class Mood {
  /** Set while the picture is put together in linear light and worked on afterwards. */
  linear = false;
  level: Quality = 'low';
  private readonly sun: DirectionalLight;
  private shadows: ShadowGenerator | null = null;
  private pipeline: DefaultRenderingPipeline | null = null;
  private readonly casters = new Set<AbstractMesh>();
  private flames: { light: PointLight; power: number; flicker: number }[] = [];

  constructor(private readonly scene: Scene, private readonly camera: Camera, private readonly theme: Theme) {
    const { lights, grading, fog } = theme;
    const sky = new HemisphericLight('sky', new Vector3(0, 1, 0), scene);
    sky.diffuse = Color3.FromHexString(lights.sky);
    sky.groundColor = Color3.FromHexString(lights.ground);
    sky.intensity = lights.ambient;
    const sun = new DirectionalLight('sun', new Vector3(...lights.sunDirection), scene);
    sun.diffuse = Color3.FromHexString(lights.sun);
    sun.intensity = lights.sunIntensity;
    // Far enough up its own way for all that stands about to be below it, over the board and a little more.
    sun.position = sun.direction.normalizeToNew().scale(-20);
    sun.autoUpdateExtends = sun.autoCalcShadowZBounds = false;
    [sun.orthoLeft, sun.orthoRight, sun.orthoTop, sun.orthoBottom] = [-12, 12, 12, -12];
    [sun.shadowMinZ, sun.shadowMaxZ] = [2, 40];
    this.sun = sun;

    if (fog.density > 0) {
      scene.fogMode = Scene.FOGMODE_EXP2;
      scene.fogDensity = fog.density;
      scene.fogColor = Color3.FromHexString(fog.color);
    }
    const image = scene.imageProcessingConfiguration;
    image.exposure = grading.exposure;
    image.contrast = grading.contrast;
    image.toneMappingEnabled = grading.filmic;
    image.toneMappingType = ImageProcessingConfiguration.TONEMAPPING_ACES;
    image.vignetteEnabled = grading.vignette > 0;
    image.vignetteWeight = grading.vignette;
    image.vignetteColor = Color4.FromColor3(Color3.Black(), 0);
    image.vignetteBlendMode = ImageProcessingConfiguration.VIGNETTEMODE_MULTIPLY;
  }

  /** The candles of the board, which it makes itself. */
  tend(lights: PointLight[]): void {
    this.flames = lights.map((light, i) => ({
      light, power: this.theme.lights.flames[i].intensity, flicker: this.theme.lights.flames[i].flicker,
    }));
  }

  /** Things that throw a shadow. Those done away with are to be let go. */
  cast(meshes: readonly AbstractMesh[]): void {
    for (const mesh of meshes) {
      this.casters.add(mesh);
      this.shadows?.addShadowCaster(mesh, false);
    }
  }

  release(meshes: readonly AbstractMesh[]): void {
    for (const mesh of meshes) {
      this.casters.delete(mesh);
      this.shadows?.removeShadowCaster(mesh, false);
    }
  }

  /** Whether feet need a dark patch under them, there being no shadows. */
  get patches(): boolean {
    return this.theme.shadow > 0 && !this.shadows;
  }

  /** True when that changed anything, so that materials have to be made ready again. */
  set(quality: Quality): boolean {
    if (quality === this.level) return false;
    this.level = quality;
    this.strip();
    const level = LEVELS[quality];
    const { grading, shadow } = this.theme;
    if (!level) return true;
    if (shadow > 0) {
      this.shadows = new ShadowGenerator(level.shadow, this.sun);
      this.shadows.usePercentageCloserFiltering = true;
      this.shadows.filteringQuality = quality === 'high' ? ShadowGenerator.QUALITY_HIGH : ShadowGenerator.QUALITY_LOW;
      this.shadows.bias = 0.004;
      this.shadows.normalBias = 0.02;
      this.shadows.setDarkness(1 - shadow);
      for (const mesh of this.casters) this.shadows.addShadowCaster(mesh, false);
    }
    if (grading.bloom > 0) {
      const pipeline = new DefaultRenderingPipeline('mood', true, this.scene, [this.camera]);
      pipeline.samples = level.samples;
      pipeline.bloomEnabled = true;
      pipeline.bloomThreshold = grading.bloomFrom;
      pipeline.bloomWeight = grading.bloom;
      pipeline.bloomKernel = level.kernel;
      pipeline.bloomScale = level.bloom;
      pipeline.imageProcessingEnabled = true;
      pipeline.grainEnabled = level.grain && grading.grain > 0;
      pipeline.grain.intensity = grading.grain;
      pipeline.grain.animated = false;
      this.pipeline = pipeline;
      this.linear = true;
    }
    return true;
  }

  /** A small picture is lit more. */
  shrink(small: boolean): void {
    const { exposure, small: more } = this.theme.grading;
    this.scene.imageProcessingConfiguration.exposure = exposure * (small ? more : 1);
  }

  /** Lets the candles waver, and holds back the bloom for those who ask for calm. */
  begin(t: number, calm: boolean): void {
    this.flames.forEach(({ light, power, flicker }, i) => {
      light.intensity = power * waver(t, i, flicker);
    });
    if (this.pipeline) this.pipeline.bloomWeight = this.theme.grading.bloom * (calm ? 0.4 : 1);
  }

  private strip(): void {
    this.shadows?.dispose();
    this.shadows = null;
    this.pipeline?.dispose();
    this.pipeline = null;
    this.linear = false;
    // The pipeline leaves the picture to be finished by a step that is gone with it.
    this.scene.imageProcessingConfiguration.applyByPostProcess = false;
  }

  dispose(): void {
    this.strip();
    this.casters.clear();
  }
}

/** How bright a flame is against its usual at a moment: slow and never far off, so that it cannot dazzle. */
export const waver = (t: number, seed: number, by: number): number =>
  1 + by * (0.5 * Math.sin(t / 310 + seed * 2.1) + 0.3 * Math.sin(t / 173 + seed * 4.7) + 0.2 * Math.sin(t / 97 + seed * 1.3));
