// Purpose: Babylon.js backend for Sufficit.Graphics. Mirrors a C# scene payload into Babylon objects.
// Usage: imported by BabylonRenderer (C#); requires the global BABYLON from babylon.js 7+ on the page.
// Last modified: 2026-11-28

const f32 = (bytes) => bytes ? new Float32Array(bytes.slice().buffer) : null;
const u32 = (bytes) => bytes ? new Uint32Array(bytes.slice().buffer) : null;
const wrapMode = (gl) => gl === 33071 ? 0 : gl === 33648 ? 2 : 1;

class Renderer {
  constructor(engine, canvas, options, callback) {
    const B = window.BABYLON;
    this.B = B;
    this.engine = engine;
    this.canvas = canvas;
    this.options = options;
    this.callback = callback;
    this.scene = new B.Scene(engine);
    this.scene.useRightHandedSystem = true;
    const c = options.clearColor ?? [0.06, 0.07, 0.09, 1];
    this.scene.clearColor = new B.Color4(c[0], c[1], c[2], c[3]);
    this.content = [];
    this.nodes = [];
    this.urls = [];
    this.pending = 0;
    this.busy = false;
    this.camera = new B.ArcRotateCamera("sg:camera", Math.PI / 2, 1.2, 5, B.Vector3.Zero(), this.scene);
    this.camera.wheelDeltaPercentage = 0.01;
    this.camera.minZ = 0.01;
    this.camera.attachControl(canvas, true);
    if (options.environmentTextureUrl) {
      this.scene.environmentTexture = B.CubeTexture.CreateFromPrefilteredData(options.environmentTextureUrl, this.scene);
    }
    this.resize = () => engine.resize();
    window.addEventListener("resize", this.resize);
    this.observer = typeof ResizeObserver !== "undefined" ? new ResizeObserver(() => engine.resize()) : null;
    this.observer?.observe(canvas);
    let last = performance.now();
    engine.runRenderLoop(() => {
      const now = performance.now();
      this.pending += Math.min(0.25, (now - last) / 1000);
      last = now;
      if (this.hasFrame && !this.busy) {
        const dt = this.pending;
        this.pending = 0;
        this.busy = true;
        callback.invokeMethodAsync("OnFrame", dt).catch((e) => console.error(e)).finally(() => { this.busy = false; });
      }
      this.scene.render();
    });
  }

  engineName() { return this.engine.isWebGPU ? "WebGPU" : `WebGL${this.engine.webGLVersion}`; }

  clear() {
    for (const o of this.content) o.dispose(false, true);
    for (const u of this.urls) URL.revokeObjectURL(u);
    this.content = [];
    this.nodes = [];
    this.urls = [];
  }

  texture(data, images, gammaSpace) {
    if (!data) return null;
    const B = this.B;
    const image = images[data.image];
    if (!image.url) {
      image.url = URL.createObjectURL(new Blob([image.data], { type: image.mimeType }));
      this.urls.push(image.url);
    }
    const sampling = data.filter === 9728 ? B.Texture.NEAREST_SAMPLINGMODE : B.Texture.TRILINEAR_SAMPLINGMODE;
    const ext = image.mimeType === "image/ktx2" ? ".ktx2" : image.mimeType === "image/webp" ? ".webp" : image.mimeType === "image/jpeg" ? ".jpg" : ".png";
    const t = new B.Texture(image.url, this.scene, { noMipmap: false, invertY: false, samplingMode: sampling, forcedExtension: ext, gammaSpace });
    t.name = image.name ?? "texture";
    t.coordinatesIndex = data.texCoord;
    t.wrapU = wrapMode(data.wrapS);
    t.wrapV = wrapMode(data.wrapT);
    if (data.transform) {
      const [ox, oy, rot, sx, sy] = data.transform;
      t.uOffset = ox; t.vOffset = oy; t.uRotationCenter = 0; t.vRotationCenter = 0; t.wAng = -rot; t.uScale = sx; t.vScale = sy;
    }
    this.content.push(t);
    return t;
  }

  material(m, images) {
    const B = this.B;
    const mat = new B.PBRMaterial(m.name ?? "material", this.scene);
    mat.albedoColor = new B.Color3(m.baseColor[0], m.baseColor[1], m.baseColor[2]);
    mat.alpha = m.baseColor[3];
    mat.metallic = m.metallic;
    mat.roughness = m.roughness;
    mat.emissiveColor = new B.Color3(m.emissive[0], m.emissive[1], m.emissive[2]);
    mat.emissiveIntensity = m.emissiveStrength;
    mat.albedoTexture = this.texture(m.baseColorTexture, images, true);
    const mr = this.texture(m.metallicRoughnessTexture, images, false);
    if (mr) {
      mat.metallicTexture = mr;
      mat.useMetallnessFromMetallicTextureBlue = true;
      mat.useRoughnessFromMetallicTextureGreen = true;
      mat.useRoughnessFromMetallicTextureAlpha = false;
    }
    const normal = this.texture(m.normalTexture, images, false);
    if (normal) {
      normal.level = m.normalTexture.scale;
      mat.bumpTexture = normal;
      mat.forceIrradianceInFragment = true;
      mat.invertNormalMapX = false;
      mat.invertNormalMapY = true;
    }
    const occlusion = this.texture(m.occlusionTexture, images, false);
    if (occlusion) {
      mat.ambientTexture = occlusion;
      mat.useAmbientInGrayScale = true;
      mat.ambientTextureStrength = m.occlusionTexture.scale;
    }
    mat.emissiveTexture = this.texture(m.emissiveTexture, images, true);
    if (m.alphaMode === 1) {
      mat.transparencyMode = B.PBRMaterial.PBRMATERIAL_ALPHATEST;
      mat.alphaCutOff = m.alphaCutoff;
      if (mat.albedoTexture) mat.albedoTexture.hasAlpha = true;
      mat.useAlphaFromAlbedoTexture = true;
    } else if (m.alphaMode === 2) {
      mat.transparencyMode = B.PBRMaterial.PBRMATERIAL_ALPHABLEND;
      mat.useAlphaFromAlbedoTexture = true;
    } else {
      mat.transparencyMode = B.PBRMaterial.PBRMATERIAL_OPAQUE;
    }
    mat.backFaceCulling = !m.doubleSided;
    mat.twoSidedLighting = m.doubleSided;
    mat.unlit = m.unlit;
    this.content.push(mat);
    return mat;
  }

  load(payload, frame) {
    const B = this.B;
    this.clear();
    const nodes = payload.nodes.map((n) => {
      const t = new B.TransformNode(n.name ?? "node", this.scene);
      t.position.set(n.t[0], n.t[1], n.t[2]);
      t.rotationQuaternion = new B.Quaternion(n.r[0], n.r[1], n.r[2], n.r[3]);
      t.scaling.set(n.s[0], n.s[1], n.s[2]);
      t.setEnabled(n.visible);
      this.content.push(t);
      return t;
    });
    payload.nodes.forEach((n, i) => { if (n.parent >= 0) nodes[i].parent = nodes[n.parent]; });
    this.nodes = nodes;

    const images = payload.images.map((i) => ({ data: i.data, mimeType: i.mimeType, name: i.name }));
    const materials = payload.materials.map((m) => this.material(m, images));
    const skeletons = payload.skins.map((s, index) => this.skeleton(s, index, payload, nodes));

    payload.primitives.forEach((p, i) => {
      const mesh = new B.Mesh(p.name ?? `primitive${i}`, this.scene);
      mesh.sideOrientation = B.Material.CounterClockWiseSideOrientation;
      const data = new B.VertexData();
      data.positions = f32(p.positions);
      if (p.normals) data.normals = f32(p.normals);
      if (p.tangents) data.tangents = f32(p.tangents);
      if (p.uv0) data.uvs = f32(p.uv0);
      if (p.uv1) data.uvs2 = f32(p.uv1);
      if (p.colors) data.colors = f32(p.colors);
      if (p.joints && p.weights && p.skin >= 0) {
        data.matricesIndices = f32(p.joints);
        data.matricesWeights = f32(p.weights);
      }
      data.indices = p.indices ? u32(p.indices) : Uint32Array.from({ length: data.positions.length / 3 }, (_, k) => k);
      data.applyToMesh(mesh, false);
      if (p.colors) mesh.hasVertexAlpha = false;
      let material = p.material >= 0 ? materials[p.material] : null;
      if (!material) {
        material = this.defaultMaterial ??= new B.PBRMaterial("sg:default", this.scene);
        material.albedoColor = new B.Color3(0.8, 0.8, 0.8);
        material.metallic = 0; material.roughness = 0.8;
      }
      const fill = { 0: B.Material.PointFillMode, 1: B.Material.LineListDrawMode, 2: B.Material.LineLoopDrawMode, 3: B.Material.LineStripDrawMode }[p.topology];
      if (fill !== undefined) { material = material.clone(`${material.name}:fill${p.topology}`); material.fillMode = fill; this.content.push(material); }
      mesh.material = material;
      if (p.skin >= 0) {
        const s = payload.skins[p.skin];
        mesh.skeleton = skeletons[p.skin];
        mesh.numBoneInfluencers = 4;
        mesh.parent = s.meshParent >= 0 ? nodes[s.meshParent] : null;
        mesh.alwaysSelectAsActiveMesh = true; // skinned bounds move with the pose
      } else {
        mesh.parent = nodes[p.node];
      }
      this.content.push(mesh);
    });

    payload.lights.forEach((l, i) => {
      const owner = payload.nodes.findIndex((n) => n.light === i);
      let light;
      if (l.kind === 1) light = new B.PointLight(`light${i}`, B.Vector3.Zero(), this.scene);
      else if (l.kind === 2) {
        light = new B.SpotLight(`light${i}`, B.Vector3.Zero(), new B.Vector3(0, 0, -1), l.outer * 2, 2, this.scene);
        light.innerAngle = l.inner * 2;
      } else light = new B.DirectionalLight(`light${i}`, new B.Vector3(0, 0, -1), this.scene);
      light.falloffType = B.Light.FALLOFF_GLTF;
      light.diffuse = new B.Color3(l.color[0], l.color[1], l.color[2]);
      light.intensity = l.intensity;
      light.range = l.range > 0 ? l.range : Number.MAX_VALUE;
      if (owner >= 0) light.parent = nodes[owner];
      this.content.push(light);
    });

    if (this.options.defaultLights && payload.lights.length === 0 && !this.scene.environmentTexture) {
      const hemi = new B.HemisphericLight("sg:hemi", new B.Vector3(0, 1, 0), this.scene);
      hemi.intensity = 0.9;
      hemi.groundColor = new B.Color3(0.25, 0.24, 0.22);
      const sun = new B.DirectionalLight("sg:sun", new B.Vector3(-0.4, -1, -0.6), this.scene);
      sun.intensity = 2.2;
      this.content.push(hemi, sun);
    }

    if (!this.options.orbitCamera) {
      const index = payload.nodes.findIndex((n) => n.camera >= 0);
      if (index >= 0) {
        const c = payload.cameras[payload.nodes[index].camera];
        const camera = new B.FreeCamera("sg:sceneCamera", B.Vector3.Zero(), this.scene, false);
        camera.parent = nodes[index];
        camera.rotation.set(0, Math.PI, 0);
        camera.minZ = c.zNear;
        if (c.zFar > 0) camera.maxZ = c.zFar;
        if (c.projection === 1) {
          camera.mode = B.Camera.ORTHOGRAPHIC_CAMERA;
          camera.orthoLeft = -c.xMag; camera.orthoRight = c.xMag; camera.orthoBottom = -c.yMag; camera.orthoTop = c.yMag;
        } else {
          camera.fov = c.yFov;
          camera.fovMode = B.Camera.FOVMODE_VERTICAL_FIXED;
        }
        this.scene.activeCamera = camera;
        this.content.push(camera);
      }
    }
    this.scene.executeWhenReady(() => { if (frame) this.frame(); });
    if (frame) this.frame();
  }

  skeleton(skin, index, payload, nodes) {
    const B = this.B;
    const skeleton = new B.Skeleton(skin.name ?? `skin${index}`, `skin${index}`, this.scene);
    const bones = new Map();
    const boneFor = (nodeId) => {
      if (nodeId < 0) return null;
      if (bones.has(nodeId)) return bones.get(nodeId);
      const n = payload.nodes[nodeId];
      const parent = nodeId === skin.root ? null : boneFor(n.parent);
      const local = B.Matrix.Compose(new B.Vector3(n.s[0], n.s[1], n.s[2]), new B.Quaternion(n.r[0], n.r[1], n.r[2], n.r[3]), new B.Vector3(n.t[0], n.t[1], n.t[2]));
      const bone = new B.Bone(n.name ?? `joint${nodeId}`, skeleton, parent, local, null, null, skin.joints.indexOf(nodeId));
      bones.set(nodeId, bone);
      return bone;
    };
    for (const j of skin.joints) boneFor(j);
    // Same bind computation as Babylon's glTF loader: absolute bind = inverse(IBM), stored relative to the parent bone.
    const ibm = f32(skin.inverseBindMatrices);
    for (const bone of skeleton.bones) {
      const base = B.Matrix.Identity();
      const i = bone._index;
      if (i !== null && i >= 0) { B.Matrix.FromArrayToRef(ibm, 16 * i, base); base.invertToRef(base); }
      const parent = bone.getParent();
      if (parent) base.multiplyToRef(parent.getAbsoluteInverseBindMatrix(), base);
      bone.updateMatrix(base, false, false);
      bone._updateAbsoluteBindMatrices(undefined, false);
    }
    for (const [nodeId, bone] of bones) bone.linkTransformNode(nodes[nodeId]);
    this.content.push(skeleton);
    return skeleton;
  }

  sync(bytes) {
    const v = f32(bytes);
    const nodes = this.nodes;
    for (let i = 0, o = 0; i < nodes.length && o + 10 < v.length; i++, o += 11) {
      const t = nodes[i];
      t.position.set(v[o], v[o + 1], v[o + 2]);
      t.rotationQuaternion.set(v[o + 3], v[o + 4], v[o + 5], v[o + 6]);
      t.scaling.set(v[o + 7], v[o + 8], v[o + 9]);
      const enabled = v[o + 10] > 0.5;
      if (t.isEnabled(false) !== enabled) t.setEnabled(enabled);
    }
  }

  frame() {
    const B = this.B;
    const meshes = this.scene.meshes.filter((m) => m.name !== "sg:ground" && m.isEnabled() && m.getTotalVertices() > 0);
    if (meshes.length === 0) return;
    for (const m of meshes) { m.computeWorldMatrix(true); m.refreshBoundingInfo({ applySkeleton: true }); }
    let min = new B.Vector3(Infinity, Infinity, Infinity), max = new B.Vector3(-Infinity, -Infinity, -Infinity);
    for (const m of meshes) {
      const b = m.getBoundingInfo().boundingBox;
      min = B.Vector3.Minimize(min, b.minimumWorld);
      max = B.Vector3.Maximize(max, b.maximumWorld);
    }
    const center = min.add(max).scale(0.5);
    const radius = Math.max(0.1, max.subtract(min).length() * 0.5);
    this.camera.setTarget(center);
    this.camera.radius = radius * 2.6;
    this.camera.lowerRadiusLimit = radius * 0.05;
    this.camera.upperRadiusLimit = radius * 40;
    this.camera.minZ = radius * 0.005;
    this.camera.maxZ = radius * 200;
    this.camera.alpha = Math.PI / 2; // +Z faces the viewer in a right-handed scene
    this.camera.beta = 1.25;
    if (this.options.ground) {
      this.ground?.dispose();
      const size = Math.max(max.x - min.x, max.z - min.z) * 3;
      this.ground = B.MeshBuilder.CreateGround("sg:ground", { width: size, height: size }, this.scene);
      this.ground.position.set(center.x, min.y - radius * 0.002, center.z);
      const gm = new B.PBRMaterial("sg:groundMaterial", this.scene);
      gm.albedoColor = new B.Color3(0.16, 0.17, 0.19); gm.metallic = 0; gm.roughness = 1;
      this.ground.material = gm;
      this.ground.isPickable = false;
    }
  }

  stats() {
    const vertices = this.scene.meshes.reduce((s, m) => s + m.getTotalVertices(), 0);
    return { meshes: this.scene.meshes.length, vertices, drawCalls: this.engine._drawCalls?.current ?? 0, fps: this.engine.getFps() };
  }

  dispose() {
    window.removeEventListener("resize", this.resize);
    this.observer?.disconnect();
    this.clear();
    this.scene.dispose();
    this.engine.dispose();
  }
}

export async function create(canvas, options, callback) {
  const B = window.BABYLON;
  if (!B) throw new Error("Babylon.js is not loaded. Add <script src=\"https://cdn.babylonjs.com/babylon.js\"></script> to the page.");
  let engine;
  if (options.preferWebGpu && navigator.gpu && B.WebGPUEngine && await B.WebGPUEngine.IsSupportedAsync) {
    engine = new B.WebGPUEngine(canvas, { antialias: options.antialias });
    await engine.initAsync();
  } else {
    engine = new B.Engine(canvas, options.antialias, { preserveDrawingBuffer: options.preserveDrawingBuffer, stencil: true });
  }
  const renderer = new Renderer(engine, canvas, options, callback);
  renderer.hasFrame = await callback.invokeMethodAsync("HasFrame");
  window.__sufficitGraphics = renderer; // diagnostics hook for tests and devtools
  return renderer;
}
