# Meshopt fixtures

Own content: `sphere.obj` is a UV sphere written by a script (radius 1.5, centre (0, 0.25, 0), 325 vertices, 528
triangles). The GLB files were produced from it with gltfpack 1.3.0:

```bash
npx gltfpack@1.3.0 -i sphere.obj -o sphere-ref.glb        # quantised, not compressed
npx gltfpack@1.3.0 -i sphere.obj -o sphere-c.glb -c       # EXT_meshopt_compression
npx gltfpack@1.3.0 -i sphere.obj -o sphere-cc.glb -cc     # higher ratio (octahedral normals)
```

`MeshoptTests` reads the compressed files and compares them with the reference. To run the same comparison on other
models (for example Khronos samples, which are not committed), put `<name>-ref.glb`, `<name>-c.glb` and
`<name>-cc.glb` in a directory and set `SG_MESHOPT_DIR` to it.
