# Purpose: encode small synthetic meshes with the reference Draco encoder (DracoPy) for the unit tests: prints, per case,
#   the base64 bitstream and the SHA-256 of the reference decode (indices as uint32, then each attribute in ascending
#   unique id as per-vertex float32). DracoSyntheticTests rebuilds the same geometry in C# to check values too.
# Usage: venv/bin/python -I tests/samples/draco-synthetic.py   (paste the output into DracoSyntheticData.cs)
# Last modified: 2026-11-29
import base64, hashlib, math
import DracoPy
import numpy as np

N = 6
def grid():
    points, normals, uvs, colors = [], [], [], []
    for i in range(N + 1):
        for j in range(N + 1):
            x, z = i / N, j / N
            y = 0.1 * math.sin(3 * x) * math.cos(2 * z)
            dx, dz = 0.3 * math.cos(3 * x) * math.cos(2 * z), -0.2 * math.sin(3 * x) * math.sin(2 * z)
            n = np.array([-dx, 1, -dz]); n /= np.linalg.norm(n)
            points.append([x, y, z]); normals.append(n); uvs.append([x, z]); colors.append([i * 40, j * 40, 128])
    faces = []
    for i in range(N):
        for j in range(N):
            a, b, c, d = i * (N + 1) + j, (i + 1) * (N + 1) + j, (i + 1) * (N + 1) + j + 1, i * (N + 1) + j + 1
            faces += [[a, b, c], [a, c, d]]
    return (np.array(points, np.float32), np.array(faces, np.uint32), np.array(normals, np.float64),
            np.array(uvs, np.float64), np.array(colors, np.uint8))

cube_points = np.array([[x, y, z] for x in (0, 1) for y in (0, 1) for z in (0, 1)], np.float32)
cube_faces = np.array([[0, 1, 3], [0, 3, 2], [4, 6, 7], [4, 7, 5], [0, 4, 5], [0, 5, 1],
                       [2, 3, 7], [2, 7, 6], [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]], np.uint32)

points, faces, normals, uvs, colors = grid()
cases = {
    'GridEdgebreaker': DracoPy.encode(points, faces, quantization_bits=14, compression_level=7, normals=normals, tex_coord=uvs, colors=colors, tex_coord_quantization_bits=12, normal_quantization_bits=10),
    'GridMetadata': DracoPy.encode(points, faces, quantization_bits=14, compression_level=10, normals=normals, tex_coord=uvs, colors=colors, tex_coord_quantization_bits=12, normal_quantization_bits=10, create_metadata=True),
    'GridSequential': DracoPy.encode(points, faces, quantization_bits=14, compression_level=7, preserve_order=True, normals=normals, tex_coord=uvs, colors=colors, tex_coord_quantization_bits=12, normal_quantization_bits=10),
    'CubeDegreeTraversal': DracoPy.encode(cube_points, cube_faces, quantization_bits=11, compression_level=10),
    'CubeEdgebreaker': DracoPy.encode(cube_points, cube_faces, quantization_bits=11, compression_level=5),
    'PointCloud': DracoPy.encode(points, quantization_bits=11),
}
for name, data in cases.items():
    line = f'    public const string {name} = "{base64.b64encode(data).decode()}";'
    print(line)
    if name != 'PointCloud':
        decoded = DracoPy.decode(data)
        digest = hashlib.sha256(np.asarray(decoded.faces, dtype='<u4').tobytes())
        for attribute in sorted(decoded.attributes, key=lambda a: a['unique_id']):
            digest.update(np.asarray(attribute['data'], dtype='<f4').tobytes())
        print(f'    public const string {name}Digest = "{digest.hexdigest()}";')
        types = {a['unique_id']: a['attribute_type'] for a in decoded.attributes}
        print(f'    // {name} unique ids: {types} (Draco attribute types: 0 position, 1 normal, 2 color, 3 texture coordinate)')
