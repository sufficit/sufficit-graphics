# Third-party notices

Sufficit.Graphics is licensed under the MIT licence (see [LICENSE](LICENSE)). The `Sufficit.Graphics.WebGpu` package
also distributes the following third-party component, unmodified.

## Basis Universal transcoder

- Files: `basis_transcoder.js` and `basis_transcoder.wasm`, served from `_content/Sufficit.Graphics.WebGpu/basis/` and
  downloaded by the browser only when a KTX2 texture is loaded.
- Source: <https://github.com/BinomialLLC/basis_universal>, `webgl/transcoder/build`, release `v2_50`, commit
  `9bebe16726b3a61c8c213eeee3b7cffb462ef34e`. The build downloads the files from that commit and verifies their
  SHA-256 (see `src/Sufficit.Graphics.WebGpu/Sufficit.Graphics.WebGpu.csproj`); they are not kept in this repository.
- Copyright (C) 2019-2026 Binomial LLC. All rights reserved.
- Licence: Apache License, Version 2.0. You may obtain a copy at <https://www.apache.org/licenses/LICENSE-2.0>.
  Unless required by applicable law or agreed to in writing, software distributed under the licence is distributed
  on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
- The upstream repository lists every bundled component and its licence in its REUSE file:
  <https://github.com/BinomialLLC/basis_universal/blob/master/.reuse/dep5>.
