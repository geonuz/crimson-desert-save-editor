# License scope — C# port

The root MIT license covers original CDSE code (named SaveUltimate up to 1.9.0). It does not replace third-party notices or grant rights to game assets.

## Inherited MPL-2.0 code

`src/CDSE.Core/Saves/SaveContainer.cs` and `src/CDSE.Core/Saves/ParcLayout.cs` derive from the original editor and retain MPL-2.0. Preserve `licenses/Upstream-MPL-2.0.txt` and the original copyright notice (Copyright 2026 RicePaddySoftware). Corresponding source is in this directory. Earlier releases also shipped C++ libraries derived from that editor; their sources and provenance remain in this repository's Git history.

Distribute binaries together with their matching MPL-covered source and build instructions (this repository and [CONTRIBUTING.md](CONTRIBUTING.md)).

## Other components

| Material | Terms |
|---|---|
| Archive format/checksum implementation derived from crimson-rs commit `61889474936bf38b10d7d3bf4954e3998b84a444` | MIT; `licenses/crimson-rs-MIT.txt` |
| Character model and texture reading (`src/CDSE.Core/Characters/`) | Original code, MIT |
| LZ4, ported by K4os.Compression.LZ4 | BSD 2-Clause; `licenses/LZ4-native-BSD-2-Clause.txt` |
| K4os.Compression.LZ4 1.3.8 | MIT; `licenses/K4os-LZ4-MIT.txt` |
| CommunityToolkit.Mvvm 8.4.2 | MIT; package license and third-party notices copied by build script |
| Magick.NET / Magick.NET.Core 15.0.0 and bundled codecs | Apache-2.0 and component-specific terms; package Notice.txt copied by build script |
| Vortice.Direct3D11, Vortice.DXGI, Vortice.DirectX 3.9.0, Vortice.Mathematics 2.1.0, SharpGen.Runtime 2.4.2-beta | MIT; `licenses/Vortice-MIT.txt` |
| Shaders of the appearance preview | Not in this repository and not open source. Official releases contain them compiled inside `CDSE.exe`; they follow the formulas of the game's own shaders. A build from this repository leaves the preview out |
| .NET runtime / Windows Desktop runtime | Microsoft distribution notices, copied from the SDK by build script |
| System.CommandLine and MSTest (tools/tests) | MIT; NuGet metadata and package notices |
| Pretendard 1.3.9 Regular/SemiBold/Bold embedded in the WPF application | SIL OFL 1.1; `licenses/Pretendard-OFL.txt` |
| Rajdhani SemiBold/Bold (Indian Type Foundry) embedded in the WPF application | SIL OFL 1.1; `licenses/Rajdhani-OFL.txt` |
| GitHub mark on the link to this repository, as drawn by Simple Icons | CC0-1.0; the mark is a trademark of GitHub, Inc. |
| Game catalogs and translated game names | Copyright Pearl Abyss; excluded from the MIT grant |

The app icon and the README logo images in `.github/assets/` (the CDSE logo) and placeholder artwork are original project assets under MIT. Extracted game artwork and personal saves are not release inputs. Python and Qt are not dependencies of this C# build; the notices and license scope of the earlier Python/Qt edition remain in this repository's Git history.
