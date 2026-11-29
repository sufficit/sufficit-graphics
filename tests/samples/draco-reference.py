# Purpose: write tests/samples/draco-reference.txt, the SHA-256 of every Khronos glTF-Draco primitive decoded by the
#   reference Draco decoder (DracoPy, a binding of google/draco). DracoReferenceTests compares the C# decoder with it.
#   Digest input: the triangle indices as uint32, then each attribute in ascending unique id as per-vertex float32 values.
# Usage: python3 -m venv venv && venv/bin/pip install DracoPy numpy
#        venv/bin/python -I tests/samples/draco-reference.py tests/samples/downloads/khronos > tests/samples/draco-reference.txt
# Last modified: 2026-11-29
import glob, hashlib, json, os, sys
import DracoPy
import numpy as np

root = sys.argv[1]
for gltf in sorted(glob.glob(os.path.join(root, '*', 'glTF-Draco', '*.gltf'))):
    document = json.load(open(gltf))
    model = os.path.basename(gltf)[:-5]
    buffers = {}
    for m, mesh in enumerate(document['meshes']):
        for p, primitive in enumerate(mesh['primitives']):
            extension = primitive.get('extensions', {}).get('KHR_draco_mesh_compression')
            if not extension:
                continue
            view = document['bufferViews'][extension['bufferView']]
            index = view['buffer']
            if index not in buffers:
                buffers[index] = open(os.path.join(os.path.dirname(gltf), document['buffers'][index]['uri']), 'rb').read()
            offset = view.get('byteOffset', 0)
            decoded = DracoPy.decode(buffers[index][offset:offset + view['byteLength']])
            digest = hashlib.sha256(np.asarray(decoded.faces, dtype='<u4').tobytes())
            for uid in sorted(set(extension['attributes'].values())):
                data = decoded.get_attribute_by_unique_id(uid)['data']
                digest.update(np.asarray(data, dtype='<f4').tobytes())
            print(f'{model} {m} {p} {digest.hexdigest()}')
