<h1 align="center">BlackSharp.Hardware.Abstractions</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Hardware/HEAD/Assets/BlackSharpHardwareLogoFull.png" width="192" height="192" alt="BlackSharp.Hardware.Abstractions logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Hardware.Abstractions?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Hardware.Abstractions/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Hardware.Abstractions?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Hardware.Abstractions/)

`BlackSharp.Hardware.Abstractions` defines the shared contracts and models used by
BlackSharp.Hardware providers, devices, sensors and controls.

## Features

- Hardware, sensor and control contracts
- Hardware and sensor identifiers
- Hardware-change notifications
- Sensor lifecycle management
- Refresh and rediscovery contracts
- Hardware information and state models
- Performance diagnostics
- Shared sensor types and units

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
dotnet add package BlackSharp.Hardware.Abstractions
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows | ✅ | Platform-neutral .NET contracts and models |
| Linux | ✅ | Platform-neutral .NET contracts and models |
| Other | ✅ | Platform-neutral .NET contracts and models |

## Usage

The interfaces allow application code to consume any BlackSharp.Hardware provider.

```csharp
using System;
using BlackSharp.Hardware.Abstractions.Interfaces;

static void PrintHardware(IHardware hardware)
{
    Console.WriteLine($"{hardware.Name} ({hardware.HardwareType})");

    foreach (var sensor in hardware.Sensors)
    {
        Console.WriteLine($"{sensor.Name}: {sensor.Value} {sensor.Unit}");
    }
}
```
