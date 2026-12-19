<h1 align="center">BlackSharp.Hardware.Localization</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Hardware/HEAD/Assets/BlackSharpHardwareLogoFull.png" width="192" height="192" alt="BlackSharp.Hardware.Localization logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Hardware.Localization?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Hardware.Localization/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Hardware.Localization?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Hardware.Localization/)

`BlackSharp.Hardware.Localization` provides runtime translations for hardware,
sensor and information names used by BlackSharp.Hardware assemblies.

## Features

- Shared hardware text keys
- Shared sensor name keys
- Runtime culture selection
- Current UI culture fallback
- Invariant English text
- Formatted translated values
- Boolean and enumeration labels
- Resource-manager helpers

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
dotnet add package BlackSharp.Hardware.Localization
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows | ✅ | Embedded .NET resources |
| Linux | ✅ | Embedded .NET resources |
| Other | ✅ | Embedded .NET resources |

## Usage

Set one shared culture to change the names produced by all participating hardware
assemblies.

```csharp
using System;
using System.Globalization;
using BlackSharp.Hardware.Localization;

HardwareLocalization.Culture = CultureInfo.GetCultureInfo("de-DE");

Console.WriteLine(SensorNameTranslation.GetText(SensorNameKey.Temperature));
Console.WriteLine(HardwareTextTranslation.GetText(HardwareTextKey.Version));
```

Set `HardwareLocalization.Culture` to `null` to use the current UI culture again.
