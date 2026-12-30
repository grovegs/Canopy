# Third-party notices

Canopy is built on the work of others. Thank you. These parts are included in the apps:

| Part                                                               | License                                                   | Copyright                                                |
| ------------------------------------------------------------------ | --------------------------------------------------------- | -------------------------------------------------------- |
| [.NET](https://github.com/dotnet/dotnet)                           | MIT                                                       | .NET Foundation and Contributors                         |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia)                 | MIT                                                       | AvaloniaUI OÜ                                            |
| [SkiaSharp and HarfBuzzSharp](https://github.com/mono/SkiaSharp)   | MIT                                                       | 2015-2016 Xamarin, Inc., 2017-2018 Microsoft Corporation |
| [Skia](https://skia.org), in SkiaSharp                             | BSD-3-Clause                                              | Google Inc.                                              |
| [HarfBuzz](https://github.com/harfbuzz/harfbuzz), in HarfBuzzSharp | Old MIT                                                   | The HarfBuzz authors                                     |
| [ANGLE](https://chromium.googlesource.com/angle/angle), on Windows | BSD-3-Clause                                              | The ANGLE Project Authors                                |
| [MicroCom](https://github.com/kekekeks/MicroCom)                   | MIT                                                       | 2021 Nikita Tsukanov                                     |
| [Tmds.DBus](https://github.com/tmds/Tmds.DBus), on Linux           | MIT                                                       | 2006 Alp Toker, 2010 other contributors, 2016 Tom Deseyn |
| [Rubik](https://github.com/googlefonts/rubik), the typeface        | [OFL-1.1](src/GroveGames.Canopy.App/Assets/Fonts/OFL.txt) | The Rubik Project Authors                                |

Each app has a `Licenses` folder with this file and the full texts: `Skia-and-HarfBuzz.txt` for Skia, HarfBuzz and what they contain, `DotNet.txt` for what .NET contains, `ANGLE.txt` on Windows, and `Rubik.txt`.

Engines and agents are not included. You install them yourself, under their own terms. [cloudflared](https://github.com/cloudflare/cloudflared) (Apache-2.0, Cloudflare) is not included either. Canopy downloads it from its makers when you turn on access from other devices. [OpenH264](#openh264) is downloaded the same way on Windows and Linux. [Electron](https://github.com/electron/electron) (MIT, with Chromium and other parts under their own licenses, which come with it) is downloaded from its makers when you agree to it for an HTML game.

## MIT License

For the parts marked MIT above, each with its own copyright:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## OpenH264

OpenH264 Video Codec provided by Cisco Systems, Inc.

Canopy does not contain it. On Windows and Linux it downloads the [binary of Cisco](https://www.openh264.org) the first time a device connects. You can turn it off in Settings, under Video. Cisco gives it under these terms:

> Copyright © 2014 Cisco Systems, Inc.
>
> All rights reserved.
>
> Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
>
> 1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
> 2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
>
> THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS “AS IS” AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
>
> AVC/H.264 Patent Portfolio License Notice
>
> The binary form of this Software is distributed by Cisco under the AVC/H.264 Patent Portfolio License from MPEG LA, and is subject to the following requirements, which may or may not be applicable to your use of this software:
>
> THIS PRODUCT IS LICENSED UNDER THE AVC PATENT PORTFOLIO LICENSE FOR THE PERSONAL USE OF A CONSUMER OR OTHER USES IN WHICH IT DOES NOT RECEIVE REMUNERATION TO (i) ENCODE VIDEO IN COMPLIANCE WITH THE AVC STANDARD (“AVC VIDEO”) AND/OR (ii) DECODE AVC VIDEO THAT WAS ENCODED BY A CONSUMER ENGAGED IN A PERSONAL ACTIVITY AND/OR WAS OBTAINED FROM A VIDEO PROVIDER LICENSED TO PROVIDE AVC VIDEO. NO LICENSE IS GRANTED OR SHALL BE IMPLIED FOR ANY OTHER USE. ADDITIONAL INFORMATION MAY BE OBTAINED FROM MPEG LA, L.L.C. SEE HTTP://WWW.MPEGLA.COM
>
> Accordingly, please be advised that content providers and broadcasters using AVC/H.264 in their service may be required to obtain a separate use license from MPEG LA, referred to as "(b) sublicenses" in the SUMMARY OF AVC/H.264 LICENSE TERMS from MPEG LA found at http://www.openh264.org/mpegla
>
> AVC/H.264 Patent Portfolio License Conditions
>
> In addition, the Cisco-provided binary of this Software is licensed under Cisco's license from MPEG LA only if the following conditions are met:
>
> 1. The Cisco-provided binary is separately downloaded to an end user’s device, and not integrated into or combined with third party software prior to being downloaded to the end user’s device;
> 2. The end user must have the ability to control (e.g., to enable, disable, or re-enable) the use of the Cisco-provided binary;
> 3. Third party software, in the location where end users can control the use of the Cisco-provided binary, must display the following text:
>
> "OpenH264 Video Codec provided by Cisco Systems, Inc."
>
> 4.  Any third-party software that makes use of the Cisco-provided binary must reproduce all of the above text, as well as this last condition, in the EULA and/or in another location where licensing information is to be presented to the end user.
