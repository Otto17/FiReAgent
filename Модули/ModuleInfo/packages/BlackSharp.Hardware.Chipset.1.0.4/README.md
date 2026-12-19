<h1 align="center">BlackSharp.Hardware.Chipset</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Hardware/HEAD/Assets/BlackSharpHardwareLogoFull.png" width="192" height="192" alt="BlackSharp.Hardware.Chipset logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Hardware.Chipset?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Hardware.Chipset/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Hardware.Chipset?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Hardware.Chipset/)

`BlackSharp.Hardware.Chipset` provides chipset and controller metadata shared by
hardware providers.

## Features

- AMD PMT message profiles
- AMD PMT clock layouts
- Family and model resolution
- Table-length validation metadata
- Fabric, memory-controller and memory-clock offsets
- Platform-neutral configuration lookup
- Intel PCH temperature monitoring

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
dotnet add package BlackSharp.Hardware.Chipset
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows | ✅ | Metadata and read-only Intel PCH temperature |
| Linux | ✅ | Metadata, PCI discovery and Intel PCH temperature |
| Other | ✅ | Platform-neutral chipset metadata |

## Usage

The layout database can be queried before decoding an AMD PMT table.

```csharp
using System;
using BlackSharp.Hardware.Chipset.Detection;

foreach (var layout in AmdPmtClockLayoutDatabase.GetLayouts())
{
    Console.WriteLine($"PMT {layout.Version}: {layout.TableLength} bytes");
}
```
