using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal sealed class WindowsLoadCounters : IDisposable
{
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private const uint PdhMoreData = 0x800007D2;
    private const uint PdhFormatDouble = 0x00000200;

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public IntPtr name;
        public uint status;
        public double value;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
    private static extern uint OpenQuery(string source, UIntPtr data, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    private static extern uint AddCounter(IntPtr query, string path, UIntPtr data, out IntPtr counter);

    [DllImport("pdh.dll", EntryPoint = "PdhCollectQueryData")]
    private static extern uint Collect(IntPtr query);

    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint ReadArray(IntPtr counter, uint format, ref uint length, out uint count, IntPtr items);

    [DllImport("pdh.dll", EntryPoint = "PdhCloseQuery")]
    private static extern uint CloseQuery(IntPtr query);

    private IntPtr query;
    private IntPtr gpuCounter;
    private IntPtr buffer;
    private uint capacity;
    private long previousIdle;
    private long previousTotal;
    private readonly Dictionary<string, double> engines = new(StringComparer.Ordinal);

    public WindowsLoadCounters()
    {
        if (OpenQuery(null, UIntPtr.Zero, out query) == 0 &&
            AddCounter(query, @"\GPU Engine(*)\Utilization Percentage", UIntPtr.Zero, out gpuCounter) == 0)
            Collect(query);
        ReadCpu();
    }

    private double? ReadCpu()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user))
            return null;
        long total = kernel + user;
        long elapsed = total - previousTotal;
        long idleElapsed = idle - previousIdle;
        bool haveSample = previousTotal != 0 && elapsed > 0;
        previousIdle = idle;
        previousTotal = total;
        return haveSample ? Math.Clamp(100.0 * (1.0 - (double)idleElapsed / elapsed), 0, 100) : null;
    }

    private double? ReadGpu()
    {
        if (gpuCounter == IntPtr.Zero || Collect(query) != 0)
            return null;

        uint size = capacity;
        uint status = ReadArray(gpuCounter, PdhFormatDouble, ref size, out uint count, buffer);
        if (status == PdhMoreData && size > 0)
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(buffer);
            capacity = size;
            buffer = Marshal.AllocHGlobal((int)capacity);
            status = ReadArray(gpuCounter, PdhFormatDouble, ref size, out count, buffer);
        }

        if (status != 0 || count == 0)
            return null;

        engines.Clear();
        int stride = Marshal.SizeOf<CounterItem>();
        double busiest = 0;
        for (int i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<CounterItem>(IntPtr.Add(buffer, i * stride));
            if (item.status > 1 || double.IsNaN(item.value))
                continue;
            string instance = Marshal.PtrToStringUni(item.name);
            int key = instance?.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase) ?? -1;
            if (key < 0)
                continue;
            string engine = instance[(key + 1)..];
            int duplicate = engine.IndexOf('#');
            if (duplicate >= 0)
                engine = engine[..duplicate];
            engines.TryGetValue(engine, out double previous);
            double total = previous + Math.Max(0, item.value);
            engines[engine] = total;
            busiest = Math.Max(busiest, total);
        }

        return engines.Count > 0 ? Math.Min(100, busiest) : null;
    }

    public (double? cpu, double? gpu) Read() => (ReadCpu(), ReadGpu());

    public void Dispose()
    {
        if (query != IntPtr.Zero)
            CloseQuery(query);
        if (buffer != IntPtr.Zero)
            Marshal.FreeHGlobal(buffer);
        query = IntPtr.Zero;
        buffer = IntPtr.Zero;
    }
#else
    public (double? cpu, double? gpu) Read() => (null, null);
    public void Dispose() { }
#endif
}
