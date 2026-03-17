// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace ModuleCrypto
{
    internal static class SystemInfo
    {
        // Структура для получения информации с названием ОС
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OSVERSIONINFOEXW
        {
            public uint dwOSVersionInfoSize;
            public uint dwMajorVersion;
            public uint dwMinorVersion;
            public uint dwBuildNumber;
            public uint dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref OSVERSIONINFOEXW versionInfo);

        // GetWindowsVersion возвращает краткое цифровое название версии Windows (например, "8.1", "10", "11")
        internal static string GetWindowsVersion()
        {
            var info = new OSVERSIONINFOEXW();
            info.dwOSVersionInfoSize = (uint)Marshal.SizeOf(info);

            if (RtlGetVersion(ref info) != 0)
                return "?"; // Неизвестная ОС Windows

            switch (info.dwMajorVersion)
            {
                case 10:
                    return info.dwBuildNumber >= 22000 ? "11" : "10";
                case 6:
                    if (info.dwMinorVersion == 3)
                        return "8.1";
                    break;
            }

            return "?"; // Неизвестная ОС Windows
        }

        // GetOutboundIP получает исходящий IP-адрес, используемый для выхода в интернет
        internal static string GetOutboundIP()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("77.88.8.8", 443);
                var endPoint = socket.LocalEndPoint as IPEndPoint;
                return endPoint?.Address.ToString() ?? "Не определён!";
            }
            catch
            {
                return "Не определён!";
            }
        }
    }
}