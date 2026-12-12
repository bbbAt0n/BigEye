# Third-party notices

Big Eye is built on the open-source components below. They are not covered by Big Eye's own licences ([LICENSE](LICENSE), [MASCOT-LICENSE.md](MASCOT-LICENSE.md)); each keeps its own. The files shipped in the release zips are listed under each component. Licence texts are in the [licenses](licenses) folder, next to the app in the zip.

None of these components was modified.

## LibreHardwareMonitorLib 0.9.6 and its toolkits (MPL-2.0)

Reads the CPU and GPU sensors.

| Component | Files | Copyright | Source code |
|---|---|---|---|
| LibreHardwareMonitorLib 0.9.6 | `LibreHardwareMonitorLib.dll` | LibreHardwareMonitor contributors | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core 1.0.7 | `BlackSharp.Core.dll` | Florian K. (Blacktempel) | https://github.com/Blacktempel/BlackSharp |
| DiskInfoToolkit 1.1.2 | `DiskInfoToolkit.dll` | Florian K. (Blacktempel) | https://github.com/Blacktempel/DiskInfoToolkit |
| RAMSPDToolkit-NDD 1.4.2 | `RAMSPDToolkit-NDD.dll` | Florian K. (Blacktempel) | https://github.com/Blacktempel/RAMSPDToolkit |

These are licensed under the **Mozilla Public License 2.0**: https://mozilla.org/MPL/2.0/. Their source code is available at the links above.

## HidSharp 2.6.4 (Apache-2.0)

- Files: `HidSharp.dll`
- Copyright 2010-2025 James F. Bellinger
- Source: https://software.seekye.com/hidsharp
- Licence: Apache License 2.0, full text in [licenses/HidSharp-Apache-2.0.txt](licenses/HidSharp-Apache-2.0.txt)

## Mono.Posix.NETStandard 1.0.0 (MIT)

- Files: `Mono.Posix.NETStandard.dll`, `MonoPosixHelper.dll`, `libMonoPosixHelper.dll`
- Copyright .NET Foundation Contributors
- Source: https://github.com/mono/mono
- Licence: MIT, full text in [licenses/MIT-Mono-Posix.txt](licenses/MIT-Mono-Posix.txt)

## Microsoft .NET libraries (MIT)

- Files: `System.CodeDom.dll`, `System.IO.Ports.dll`, `System.Management.dll`, `System.Threading.AccessControl.dll`, plus the .NET runtime in the self-contained download
- Copyright .NET Foundation and Contributors
- Source: https://github.com/dotnet/runtime
- Licence: MIT, full text in [licenses/MIT-Microsoft-dotnet.txt](licenses/MIT-Microsoft-dotnet.txt); further notices in [licenses/dotnet-THIRD-PARTY-NOTICES.txt](licenses/dotnet-THIRD-PARTY-NOTICES.txt)

## PawnIO (not included)

Big Eye uses the PawnIO driver to read CPU temperatures but does not include it. Users install it themselves from https://pawnio.eu/, under its own licence.
