// The few surfaces that need more than a flat picture: soft edges, a pattern that flows, a core brighter
// than the rim. Each takes its colour (c), strength (a), how far it has got (p) and a time (t); l is 1 when
// the picture is put together in linear light and finished afterwards.

import { ShaderMaterial } from '@babylonjs/core/Materials/shaderMaterial';
import { Constants } from '@babylonjs/core/Engines/constants';
import type { Scene } from '@babylonjs/core/scene';

const VERTEX = `precision highp float;
attribute vec3 position; attribute vec2 uv; attribute vec3 normal;
uniform mat4 world; uniform mat4 worldViewProjection;
varying vec2 u; varying vec3 n; varying vec3 w;
void main() {
  u = uv; n = normalize(mat3(world) * normal); w = (world * vec4(position, 1.0)).xyz;
  gl_Position = worldViewProjection * vec4(position, 1.0);
}`;

const HEAD = `precision highp float;
uniform float a; uniform float p; uniform float t; uniform float l; uniform vec3 c; uniform vec3 eye;
varying vec2 u; varying vec3 n; varying vec3 w;
vec4 lit(vec4 v) { return l > 0.5 ? vec4(pow(max(v.rgb, 0.0), vec3(2.2)), v.a) : v; }
float h(vec2 v) { return fract(sin(dot(v, vec2(127.1, 311.7))) * 43758.5); }
float ns(vec2 v) {
  vec2 i = floor(v), f = fract(v); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y);
}`;

const FRAGMENTS = {
  ring: `void main() {
    vec2 q = (u - 0.5) * 2.0; float r = length(q), g = atan(q.y, q.x);
    float e = 0.86 + 0.05 * ns(vec2(g * 4.0, t * 4.0)) - 0.025; float d = r - e;
    float g0 = exp(-abs(d) * 26.0) + 0.4 * smoothstep(-0.55, 0.0, d) * step(d, 0.0);
    g0 *= 0.35 + 0.9 * ns(vec2(g * 7.0, r * 5.0 - t * 5.0)) * (0.6 + 0.6 * ns(vec2(g * 23.0, r * 9.0)));
    gl_FragColor = lit(vec4(mix(c, vec3(1.0), exp(-abs(d) * 60.0) * 0.35), g0 * a * step(r, 1.0)));
  }`,
  // Along u.x the split runs; branches leave it to either side. It opens as far as p.
  crack: `void main() {
    float x = u.x, y = (u.y - 0.5) * 2.0;
    float z = (ns(vec2(x * 13.0, 3.0)) - 0.5) * 0.75; float wide = 0.2 * (1.0 - x * 0.6); float d = abs(y - z);
    float b = 1000.0;
    for (int i = 0; i < 7; i++) {
      float s = float(i) / 7.0 + 0.05; float k = x - s;
      if (k > 0.0 && k < 0.16) {
        float dir = mod(float(i), 2.0) < 0.5 ? 1.0 : -1.0;
        float yy = (ns(vec2(s * 13.0, 3.0)) - 0.5) * 0.75 + dir * k * 5.0 + (ns(vec2(x * 40.0, float(i))) - 0.5) * 0.2;
        b = min(b, abs(y - yy) + k * 0.9);
      }
    }
    d = min(d, b + 0.03);
    float open = step(x, p); float core = smoothstep(wide * 0.55, wide * 0.3, d);
    float hot = exp(-d * 7.0) * (0.7 + 0.5 * ns(vec2(x * 20.0, t * 3.0)));
    vec3 col = mix(c * (0.6 + 1.1 * hot) + vec3(0.3, 0.12, 0.0) * hot * hot * a, vec3(0.012, 0.01, 0.01), core * smoothstep(0.0, 0.25, p - x + 0.1));
    float al = max(core, hot * a * 1.05) * open * smoothstep(0.0, 0.03, x) * smoothstep(1.0, 0.92, x);
    gl_FragColor = lit(vec4(col, al * min(1.0, a * 1.6)));
  }`,
  // A crescent with a white-hot outer edge, swept from one end to the other.
  slash: `void main() {
    vec2 q = (u - 0.5) * 2.0; float r = length(q - vec2(0.0, -0.35)), g = atan(q.x, q.y + 0.35);
    float s = g / 1.25; float wide = 0.34 * (1.0 - s * s); float o = 0.95 - r;
    float inside = smoothstep(0.0, 0.015, o) * smoothstep(wide, wide * 0.55, o);
    float head = smoothstep(p + 0.05, p - 0.1, s * 0.5 + 0.5) * smoothstep(p - 1.1, p - 0.25, s * 0.5 + 0.5);
    float streak = 0.7 + 0.5 * ns(vec2(g * 3.0, o * 50.0));
    float k = inside * head * step(abs(s), 1.0);
    float rim = exp(-abs(o) * 22.0) * head * step(abs(s), 1.0);
    gl_FragColor = lit(vec4(mix(c * streak, vec3(1.0), smoothstep(wide * 0.45, 0.0, o) * 0.75), max(k, rim * 0.6) * a));
  }`,
  beam: `void main() {
    float d = abs(u.y - 0.5) * 2.0;
    float g0 = exp(-d * d * 5.0) * smoothstep(0.0, 0.08, u.x) * smoothstep(1.0, 0.92, u.x);
    gl_FragColor = lit(vec4(mix(c, vec3(1.0), exp(-d * d * 40.0) * 0.55), g0 * a));
  }`,
  pillar: `void main() {
    float flow = ns(vec2(u.x * 14.0, u.y * 5.0 + t * 7.0)) * 0.6 + ns(vec2(u.x * 31.0, u.y * 11.0 + t * 11.0)) * 0.4;
    float face = abs(dot(normalize(n), normalize(eye - w)));
    // Torn, and thinner through the middle, where whoever it strikes stands.
    float al = (0.12 + 0.95 * smoothstep(0.3, 0.85, flow)) * pow(face, 1.2) * smoothstep(1.0, 0.3, u.y);
    al *= 1.0 - 0.6 * smoothstep(0.7, 1.0, face) * smoothstep(0.42, 0.1, u.y);
    gl_FragColor = lit(vec4(mix(c, vec3(1.0, 0.86, 0.6), 0.75 * smoothstep(0.55, 1.0, flow * face)), al * a));
  }`,
  dome: `void main() {
    float f = 1.0 - abs(dot(normalize(n), normalize(eye - w)));
    float swirl = 0.15 + 1.5 * ns(vec2(w.x * 2.6 + t, w.y * 3.0 + w.z * 2.6)) * (0.5 + ns(vec2(w.x * 9.0, w.y * 9.0 - t)));
    gl_FragColor = lit(vec4(c + 0.35 * pow(f, 7.0), pow(f, 3.0) * a * swirl));
  }`,
} as const;

export type ShaderKind = keyof typeof FRAGMENTS;

export function shader(kind: ShaderKind, name: string, scene: Scene): ShaderMaterial {
  const material = new ShaderMaterial(
    name, scene, { vertexSource: VERTEX, fragmentSource: `${HEAD}\n${FRAGMENTS[kind]}` }, {
      attributes: ['position', 'uv', 'normal'],
      uniforms: ['world', 'worldViewProjection', 'a', 'p', 't', 'l', 'c', 'eye'],
      needAlphaBlending: true,
    });
  material.backFaceCulling = false;
  material.disableDepthWrite = true;
  // The crack is dark at heart and covers; the others add their light.
  material.alphaMode = kind === 'crack' ? Constants.ALPHA_COMBINE : Constants.ALPHA_ADD;
  return material;
}
