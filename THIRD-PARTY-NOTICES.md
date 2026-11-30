# Third-party notices

Sufficit.Graphics is licensed under the MIT licence (see [LICENSE](LICENSE)). The `Sufficit.Graphics.WebGpu` and
`Sufficit.Graphics.WebGpu.Native.Ktx2` packages also distribute the following third-party component, unmodified.

## Basis Universal transcoder

- Files:
  - `Sufficit.Graphics.WebGpu`: `basis_transcoder.js` and `basis_transcoder.wasm`, served from
    `_content/Sufficit.Graphics.WebGpu/basis/` and downloaded by the browser only when a KTX2 texture is loaded.
  - `Sufficit.Graphics.WebGpu.Native.Ktx2`: `basisu_transcoder_module_st.wasm` (the WASI build from
    `python/basisu_py/wasm`), embedded as a resource in the assembly and run in Wasmtime.
- Source: <https://github.com/BinomialLLC/basis_universal>, release `v2_50`, commit
  `9bebe16726b3a61c8c213eeee3b7cffb462ef34e`. The build downloads the files from that commit and verifies their
  SHA-256 (see `src/Sufficit.Graphics.WebGpu/Sufficit.Graphics.WebGpu.csproj` and
  `src/Sufficit.Graphics.WebGpu.Native.Ktx2/Sufficit.Graphics.WebGpu.Native.Ktx2.csproj`); they are not kept in this
  repository.
- Copyright (C) 2019-2026 Binomial LLC. All rights reserved.
- Licence: Apache License, Version 2.0. You may obtain a copy at <https://www.apache.org/licenses/LICENSE-2.0>.
  Unless required by applicable law or agreed to in writing, software distributed under the licence is distributed
  on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
- The upstream repository lists every bundled component and its licence in its REUSE file:
  <https://github.com/BinomialLLC/basis_universal/blob/master/.reuse/dep5>.

## Package dependencies

Not distributed by these packages, but restored by NuGet with them:

- `Sufficit.Graphics.WebGpu.Native`: WebGPUSharp (MIT, with Dawn under BSD-3-Clause), StbImageSharp (public domain or
  MIT) and Sdcb.SimdCodecs.Webp (MIT, a managed WebP decoder).
- `Sufficit.Graphics.WebGpu.Native.Ktx2`: Wasmtime (Apache-2.0 WITH LLVM-exception, Bytecode Alliance), whose package
  carries the runtime for Windows, Linux and macOS on x64 and arm64.
