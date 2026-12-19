<h1 align="center">BlackSharp.Hardware.Storage</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Hardware/HEAD/Assets/BlackSharpHardwareLogoFull.png" width="192" height="192" alt="BlackSharp.Hardware.Storage logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Hardware.Storage?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Hardware.Storage/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Hardware.Storage?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Hardware.Storage/)

`BlackSharp.Hardware.Storage` discovers storage devices and exposes identity,
capacity, health, S.M.A.R.T. and live telemetry data.

## Features

- ATA, SATA, SCSI and NVMe discovery
- USB and RAID bridge probing
- Opt-in Microsoft Storage Spaces pool discovery on Windows
- Device identity and capacity
- Partition and volume information
- S.M.A.R.T. attributes
- Discrepancy and counterfeit drive detection on supported devices
- NVMe health information
- Temperature and live read/write throughput
- Remaining-life and failure indicators
- Hardware-change monitoring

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
dotnet add package BlackSharp.Hardware.Storage
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows | ✅ | SetupAPI, storage IOCTLs and pass-through commands |
| Linux | ✅ | `/sys/block`, block-device IOCTLs and pass-through commands |
| Other | ❌ | Storage hardware access is not currently implemented |

Controller support, permissions and USB or RAID bridges determine which health
commands and S.M.A.R.T. values can be read.

## Usage

`StorageHardwareProvider` discovers supported physical storage devices.

```csharp
using System;
using BlackSharp.Hardware.Storage.Provider;

using var provider = new StorageHardwareProvider();
var drives         = provider.DiscoverStorageHardware();

provider.RefreshStorageHardware(drives);

foreach (var drive in drives)
{
    Console.WriteLine($"{drive.Name}: {drive.Sensors.Count} sensors");
}
```

Dispose the provider when storage-change monitoring is no longer required.
