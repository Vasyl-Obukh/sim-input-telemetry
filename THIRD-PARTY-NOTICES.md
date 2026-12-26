# Third-party software

Pedal Overlay is MIT-licensed (see `LICENSE`). Its releases include these components, each under its own license:

| Component | License | Source |
|---|---|---|
| OpenVR API (`openvr_api.dll`) | BSD 3-Clause, see `third_party/openvr/LICENSE` | https://github.com/ValveSoftware/openvr |
| .NET runtime, WPF and Windows Forms | MIT | https://github.com/dotnet/runtime |
| SkiaSharp and HarfBuzzSharp | MIT | https://github.com/mono/SkiaSharp |
| Svg.Skia and ExCSS | MIT | https://github.com/wieslawsoltes/Svg.Skia, https://github.com/TylerBrinks/ExCSS |
| WPF UI | MIT | https://github.com/lepoco/wpfui |
| Vortice.Windows (Direct3D 11, DirectInput) | MIT | https://github.com/amerkoleci/Vortice.Windows |
| Velopack (installer and updates) | MIT | https://github.com/velopack/velopack |

Game names in the app identify the games it reads telemetry from. They belong to their owners, and this
project isn't affiliated with any of them. The game icons in the Games list are read at runtime from the
games installed on your PC (or Steam's cache); none are included in the app.
