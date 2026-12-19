<h1 align="center">BlackSharp.Hardware.Memory</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Hardware/HEAD/Assets/BlackSharpHardwareLogoFull.png" width="192" height="192" alt="BlackSharp.Hardware.Memory logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Hardware.Memory?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Hardware.Memory/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Hardware.Memory?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Hardware.Memory/)

`BlackSharp.Hardware.Memory` exposes system memory usage and supported DDR3, DDR4
and DDR5 module information and telemetry.

## Features

- Physical and virtual memory usage
- DDR3, DDR4 and DDR5 SPD decoding
- Module manufacturer and part information
- JEDEC timing data
- XMP and EXPO profiles
- Temperature readings
- DDR5 PMIC telemetry
- Memory-controller telemetry
- Stable module and sensor identifiers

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
dotnet add package BlackSharp.Hardware.Memory
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows | ✅ | System memory APIs and HAWK SMBus access |
| Linux | ✅ | `/proc/meminfo`, I2C sysfs and `/dev/i2c-*` |
| Other | ❌ | Hardware discovery is not currently implemented |

System memory usage normally needs no elevated access. SPD and module telemetry
require access to a supported hardware transport.

## Usage

`SystemMemoryHardwareProvider` provides memory utilization.

```csharp
using System;
using BlackSharp.Hardware.Memory.Provider;

var provider = new SystemMemoryHardwareProvider();

foreach (var memory in provider.DiscoverSystemMemoryHardware())
{
    memory.Refresh();
    Console.WriteLine($"Physical load: {memory.Snapshot.PhysicalLoadPercent} %");
}
```

Use `MemoryHardwareProvider` with a `DriverDevice` or `IMemorySMBusAccess` when SPD
module discovery and telemetry are required.
