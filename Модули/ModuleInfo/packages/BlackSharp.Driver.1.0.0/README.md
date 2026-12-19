<h1 align="center">BlackSharp.Driver</h1>

<p align="center">
    <img src="https://raw.githubusercontent.com/Blacktempel/BlackSharp.Driver/HEAD/Assets/BlackSharpDriverLogoFull.png" width="192" height="192" alt="BlackSharp.Driver logo"/>
</p>

[![NuGet](https://img.shields.io/nuget/v/BlackSharp.Driver?label=NuGet)](https://www.nuget.org/packages/BlackSharp.Driver/)
[![NuGet downloads](https://img.shields.io/nuget/dt/BlackSharp.Driver?label=Downloads)](https://www.nuget.org/packages/BlackSharp.Driver/)

`BlackSharp.Driver` provides reusable low-level hardware access for .NET
applications and libraries on Windows and Linux. The required native component
and operating-system interfaces are selected automatically.

## Features

- Automatic platform backend selection
- Managed native-component lifetime
- HAWK driver extraction and verification
- CPUID and model-specific register access
- PCI, I/O-port and MMIO access
- SMBus, I2C and SPD transfers
- Mainboard and embedded-controller access
- GPU register and I2C access
- Read-only IPMI monitoring
- Windows ACPI thermal-zone
- Network adapter thermal readings
- Shared hardware-access synchronization
- Diagnostic logging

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
dotnet add package BlackSharp.Driver
```

## Supported platforms

| Operating system | Support | Implementation |
| --- | --- | --- |
| Windows x64 | ✅ | HAWK kernel driver and Windows hardware interfaces |
| Linux x64 | ✅ | Native library, kernel interfaces and optional DKMS modules |
| Other | ❌ | No hardware-access backend is currently implemented |

Hardware availability still depends on the installed drivers, kernel support,
firmware and current operating-system permissions.

## Usage

Open the platform-specific backend through `DriverDevice` and dispose it after
the dependent hardware providers have finished using it.

```csharp
using BlackSharp.Driver.Devices;
using System;

if (!DriverDevice.TryOpen(out var driver, out var openFailure))
{
    Console.Error.WriteLine(openFailure?.ToString() ?? DriverDevice.LastOpenDiagnostic.ToString());
    return;
}

using (driver)
{
    if (!driver.TryGetVersion(out var version, out var failure))
    {
        Console.Error.WriteLine(failure);
        return;
    }

    Console.WriteLine($"Backend: {driver.Backend.GetType().Name}");
    Console.WriteLine($"Version: {version.Major}.{version.Minor}.{version.Patch}");
}
```

Direct low-level access requires hardware-specific knowledge and
elevated permissions.

On Ubuntu, Debian and derivatives identified through `/etc/os-release`,
applications can ensure that the embedded DKMS package is installed before
opening the Linux backend:

```csharp
using BlackSharp.Driver.Services.Linux;

var installation = await LinuxDkmsDriverInstaller.EnsureInstalledAsync();

if (!installation.IsSuccess)
{
    Console.WriteLine(installation.Error);
    Console.WriteLine(string.Join(", ", installation.MissingPackages));
}
```

The result reports missing prerequisites as package names. It returns
`AlreadyInstalled` if the requested driver version is already active, or
`RequiresRoot` if installation is needed and the calling process lacks root
privileges. `LinuxDkmsDriverInstaller.UninstallAsync()` also requires root.
The application or service host is responsible for arranging elevation.

## Platform details

### Windows

On Windows, the library extracts `HAWK.sys`, verifies that it matches the
embedded payload and checks the expected hash. It starts the HAWK service
from the verified file and initializes the control device.

The library requires a fresh driver start. If HAWK is already active, close
the other HAWK application or wait for the service to stop before retrying.

### Linux

On Linux, the library extracts `libBlackSharp.NativeHardware.so` to a private
temporary directory. It verifies that it matches the embedded payload and loads
it directly into the application. The optional `blacksharp-hardware` DKMS
package adds the narrow `/dev/blacksharp-hw` Super I/O/EC interface and an
allowlisted I801 DDR5 `PROC_CALL READ` forwarding adapter where the standard
interfaces cannot provide those operations.

The supplied Linux library targets x64 systems using glibc. Systems based on
musl, such as a default Alpine Linux installation, may require a separately
built native library.

## Linux hardware interfaces

| Operation | Linux interface |
|---|---|
| Model-specific registers | `/dev/cpu/<n>/msr` |
| PCI configuration and supported GPU register reads | PCI sysfs configuration and resource files |
| I/O ports and physical memory | `/dev/port` and `/dev/mem` |
| Memory SPD and SMBus | I2C sysfs and `/dev/i2c-*` |
| Super I/O and embedded-controller operations | `/dev/blacksharp-hw` |
| IPMI monitoring | OS IPMI character devices such as `/dev/ipmi0` |

## Linux permissions

Raw hardware operations need the relevant device permissions. The
`/dev/blacksharp-hw` module also checks `CAP_SYS_RAWIO`.

For memory SPD access, the `i2c-dev` kernel module is required:

```bash
sudo modprobe i2c-dev
```

For CPU model-specific register access, the `msr` module is required:

```bash
sudo modprobe msr
```

Root access does not guarantee that every low-level operation will work.
Kernel lockdown, `CONFIG_STRICT_DEVMEM`, missing modules, firmware policy and a
bound kernel driver can still reject access.

## Troubleshooting

If a low-level operation fails:

1. On Windows, inspect the native error and `DriverDevice.LastOpenDiagnostic`
   for failures opening HAWK.
2. On Linux, check required device nodes such as `/dev/i2c-*`,
   `/dev/cpu/*/msr`, `/dev/port` or `/dev/mem`.
3. Confirm required Linux modules with `lsmod` and check the kernel log for
   driver, lockdown or permission messages.
4. Verify that the application has the required access to the device node or
   sysfs file.
