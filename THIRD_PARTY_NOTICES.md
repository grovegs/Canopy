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

Engines, browsers and agents are not included. You install them yourself, under their own terms. [cloudflared](https://github.com/cloudflare/cloudflared) (Apache-2.0, Cloudflare) is not included either. Canopy downloads it from its makers when you turn on access from other devices.

## MIT License

For the parts marked MIT above, each with its own copyright:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
