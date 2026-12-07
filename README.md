# KK Headmod Compatibility

Experimental Koikatsu Studio plugin intended to improve facial expression compatibility between custom headmods, Timeline and KKPE.

## Status

Version 0.9.50 — experimental pre-release. Compatibility varies by card and scene. Back up scenes and configurations before testing.

## Features

- Facial expression mapping and runtime mouth/tongue limits.
- Experimental automatic Timeline bridge, iris correction and mouth skin-weight transfer.
- Character profiles and diagnostic tools.
- Headmod detection rules for Evaan, NewBie, KG, NASCA and Rae, including Garnet detection in 0.9.50. Detection does not guarantee full compatibility.

## Installation

1. Back up your existing plugin and configuration files.
2. Remove older copies of HeadmodCompatibility.dll from BepInEx/plugins.
3. Copy the release DLL into BepInEx/plugins and start CharaStudio.
4. Missing default mapping and configuration text files are created automatically; existing files are preserved.

Requires Koikatsu CharaStudio and BepInEx with Harmony. Timeline and KKPE are relevant to the compatibility features. This repository does not distribute game assemblies or third-party plugins.

## Building from source

On Windows, run `Build.bat` and enter the full Koikatsu installation directory without quotes. The script uses the .NET Framework C# compiler and references assemblies in your own game installation. It produces `HeadmodCompatibility.dll` in the repository directory. The supplied build script is unchanged from the original source archive.

See [hotkeys](docs/Hotkeys.md) and [changelog](CHANGELOG.md). Historical notes in `docs/history` describe older experimental versions and may not reflect current behavior.

## Credits and licensing

Credits and Licensing

Special thanks to Evaan and Newbie for their assistance, feedback, and contributions during the development of HeadmodCompatibility.

Thanks also to all community members who helped test the plugin and reported compatibility issues.

The original plugin source code is released under the MIT License. Third-party contributions and expression mappings remain subject to their respective licensing terms.

Contributions, suggestions, and bug reports are always welcome.
