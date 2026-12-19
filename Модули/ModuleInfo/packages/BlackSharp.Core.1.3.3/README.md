<h1 align="center">BlackSharp.Core</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp/master/Assets/BlackSharpFull.png" width="128" height="128" alt="BlackSharp.Core logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Core?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Core/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Core?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Core/)
[![.NET Framework](https://img.shields.io/badge/Framework-4.7.2%20%7C%204.8.1-512BD4?logo=dotnet&logoColor=white&labelColor=555555)](#supported-net-versions)
[![.NET](https://img.shields.io/badge/8%20%7C%209%20%7C%2010%20%7C%2011-912BD4?logo=dotnet&logoColor=white&labelColor=555555)](#supported-net-versions)
[![GitHub Sponsors](https://img.shields.io/badge/GitHub%20Sponsors-Sponsor-EA4AAA?logo=githubsponsors&logoColor=white)](https://github.com/sponsors/Blacktempel)
[![PayPal](https://img.shields.io/badge/PayPal-Donate-003087?logo=paypal&logoColor=white)](https://paypal.me/Blacktempel)
[![License](https://img.shields.io/badge/License-MPL--2.0-FF7518)](https://github.com/Blacktempel/BlackSharp/blob/master/LICENSE)

`BlackSharp.Core` provides general-purpose .NET utilities for application code.

## Features

- SI and IEC data unit conversions for bits and bytes
- Temperature conversions
- Extension methods for various types
- Bit masks, bit extraction and binary-coded decimal helpers
- Observable collections, segmented ring buffers and pooled byte buffers
- File and directory helpers
- UTF-8 text writing and embedded resource extraction
- Logging, asynchronous execution, lock guards and remaining-time calculations
- Edit distance (Levenshtein), ISO week dates and German public holiday lookup
- Reflection helpers for copying value-type properties
- Dynamic method and constructor delegates
- SHA3 hashing
- Native interop helpers for Windows, Linux and macOS
- and more...

## Supported .NET versions

| .NET version | Support |
| --- | --- |
| .NET Framework 4.7.2 | ✅ |
| .NET Framework 4.8.1 | ✅ |
| .NET Standard 2.0 | ✅ |
| .NET 8 | ✅ |
| .NET 9 | ✅ |
| .NET 10 | ✅ |
| .NET 11 | ✅ |

## NuGet

```shell
dotnet add package BlackSharp.Core
```

## Supported platforms

| Operating system | Support |
| --- | --- |
| Windows | ✅ |
| Linux | ✅ |
| Other | ✅ |

## Usage sample

Convert one mebibyte (MiB) to bytes using the binary IEC unit:

```csharp
using BlackSharp.Core.Converters;
using BlackSharp.Core.Converters.Enums;

var bytes = DataUnitConverter.Convert(1m, DataUnit.MebiByte, DataUnit.Byte);

Console.WriteLine($"{bytes} bytes");
```

## Support and license

Report issues in the [BlackSharp issue tracker](https://github.com/Blacktempel/BlackSharp/issues).
Licensed under the [Mozilla Public License 2.0](https://github.com/Blacktempel/BlackSharp/blob/master/LICENSE).
