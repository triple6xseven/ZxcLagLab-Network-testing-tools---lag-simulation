using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Queries the NVML library already supplied by a local NVIDIA driver installation.
// No NVML binary is distributed with LagLab.
sealed class NvmlTemperature : IMonitorSource
{
    const string Source = "NVIDIA NVML";
    const uint LoadLibrarySearchDllLoadDir = 0x100;
    const uint LoadLibrarySearchSystem32 = 0x800;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Simple();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Count(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Device(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Temperature(IntPtr device, uint sensor, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DeviceName(IntPtr device, [Out] byte[] name, uint capacity);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr LoadLibraryExW(string path, IntPtr reserved, uint flags);

    IntPtr library, device;
    Temperature temperature;
    Simple shutdown;
    bool initialized;
    MonitorReading unavailable;
    string deviceName;

    public NvmlTemperature()
    {
        try
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] paths = { Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                Path.Combine(programFiles, "NVIDIA Corporation", "NVSMI", "nvml.dll") };
            foreach (string path in paths)
            {
                if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) continue;
                library = LoadLibraryExW(path, IntPtr.Zero, LoadLibrarySearchDllLoadDir | LoadLibrarySearchSystem32);
                if (library != IntPtr.Zero) break;
            }
            if (library == IntPtr.Zero)
            {
                unavailable = Missing("NVML was not available in the installed driver locations.");
                return;
            }

            if (!TryExport("nvmlInit_v2", out Simple init) ||
                !TryExport("nvmlShutdown", out shutdown) ||
                !TryExport("nvmlDeviceGetCount_v2", out Count count) ||
                !TryExport("nvmlDeviceGetHandleByIndex_v2", out Device handle) ||
                !TryExport("nvmlDeviceGetTemperature", out temperature))
            {
                unavailable = Missing("Required NVML sensor API is unavailable in this driver.");
                return;
            }
            int result = init();
            if (result != 0)
            {
                if (result is not (3 or 9)) throw new InvalidOperationException($"NVML initialization error {result}.");
                unavailable = Missing("The installed NVIDIA driver does not provide an active NVML sensor.");
                return;
            }
            initialized = true;
            result = count(out uint devices);
            if (result != 0) throw new InvalidOperationException($"NVML enumeration error {result}.");
            for (uint i = 0; i < Math.Min(devices, 64); i++)
            {
                if (handle(i, out IntPtr candidate) != 0 || temperature(candidate, 0, out _) != 0) continue;
                device = candidate;
                deviceName = $"NVIDIA GPU {i}";
                if (TryExport("nvmlDeviceGetName", out DeviceName name))
                {
                    byte[] bytes = new byte[128];
                    if (name(device, bytes, (uint)bytes.Length) == 0)
                    {
                        int length = Array.IndexOf(bytes, (byte)0);
                        deviceName = Encoding.UTF8.GetString(bytes, 0, length < 0 ? bytes.Length : length);
                    }
                }
                return;
            }
            unavailable = Missing("No NVIDIA GPU exposed a readable temperature sensor.");
        }
        finally
        {
            if (device == IntPtr.Zero) Dispose();
        }
    }

    public MonitorReading Poll()
    {
        if (unavailable != null) return unavailable;
        int result = temperature(device, 0, out uint degreesCelsius);
        if (result == 3) return Missing("The GPU temperature sensor is not supported.");
        if (result != 0) throw new InvalidOperationException($"NVML temperature query failed ({result}).");
        return new(MonitorGroups.Temperature, MonitorState.Available, Source)
        {
            GpuTemperatureCelsius = degreesCelsius,
            DeviceName = deviceName
        };
    }

    bool TryExport<T>(string name, out T export) where T : Delegate
    {
        export = null;
        if (!NativeLibrary.TryGetExport(library, name, out IntPtr address)) return false;
        export = Marshal.GetDelegateForFunctionPointer<T>(address);
        return true;
    }

    static MonitorReading Missing(string detail) => new(MonitorGroups.Temperature, MonitorState.Unsupported, Source, detail);

    public void Dispose()
    {
        if (initialized)
        {
            shutdown();
            initialized = false;
        }
        if (library != IntPtr.Zero)
        {
            NativeLibrary.Free(library);
            library = IntPtr.Zero;
        }
        device = IntPtr.Zero;
    }
}
