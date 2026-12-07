using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EvgaZ20Controller.Protocol;

public sealed class Z20HidTransport
{
    public const ushort EvgaVendorId = 0x3842;
    public static readonly ushort[] SupportedProductIds = [0x260A, 0x260C, 0x2610, 0x2617];

    private const ushort ControlUsagePage = 0x0008;
    private const ushort ControlUsage = 0x004B;

    private const uint DigcfPresent = 0x02;
    private const uint DigcfDeviceInterface = 0x10;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x01;
    private const uint FileShareWrite = 0x02;
    private const uint OpenExisting = 0x03;

    private readonly object _ioLock = new();

    public string? DevicePath { get; private set; }
    public ushort VendorId { get; private set; }
    public ushort ProductId { get; private set; }
    public ushort FeatureReportLength { get; private set; }
    public bool IsConnected => !string.IsNullOrEmpty(DevicePath);
    public string? LastError { get; private set; }

    public bool FindDevice()
    {
        lock (_ioLock)
        {
            DevicePath = null;
            VendorId = 0;
            ProductId = 0;
            FeatureReportLength = 0;

            HidD_GetHidGuid(out var hidGuid);
            var deviceInfoSet = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
            if (deviceInfoSet == IntPtr.Zero || deviceInfoSet == new IntPtr(-1))
            {
                LastError = $"SetupDiGetClassDevs failed (Win32 {Marshal.GetLastWin32Error()})";
                return false;
            }

            try
            {
                uint index = 0;
                var interfaceData = new SpDeviceInterfaceData
                {
                    cbSize = Marshal.SizeOf<SpDeviceInterfaceData>()
                };

                while (SetupDiEnumDeviceInterfaces(deviceInfoSet, IntPtr.Zero, ref hidGuid, index++, ref interfaceData))
                {
                    SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData, IntPtr.Zero, 0, out uint requiredSize, IntPtr.Zero);
                    if (requiredSize == 0)
                        continue;

                    IntPtr detailBuffer = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        Marshal.WriteInt32(detailBuffer, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData, detailBuffer, requiredSize, out _, IntPtr.Zero))
                            continue;

                        string? path = Marshal.PtrToStringAuto(IntPtr.Add(detailBuffer, 4));
                        if (string.IsNullOrEmpty(path) || path.IndexOf("vid_3842", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        using var probeHandle = CreateFile(path, 0, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                        if (probeHandle.IsInvalid)
                            continue;

                        var attrs = new HiddAttributes { Size = Marshal.SizeOf<HiddAttributes>() };
                        if (!HidD_GetAttributes(probeHandle, ref attrs))
                            continue;

                        if (attrs.VendorID != EvgaVendorId || Array.IndexOf(SupportedProductIds, attrs.ProductID) < 0)
                            continue;

                        if (!HidD_GetPreparsedData(probeHandle, out IntPtr preparsed))
                            continue;

                        try
                        {
                            _ = HidP_GetCaps(preparsed, out var caps);
                            if (caps.UsagePage == ControlUsagePage && caps.Usage == ControlUsage && caps.FeatureReportByteLength > 0)
                            {
                                DevicePath = path;
                                VendorId = attrs.VendorID;
                                ProductId = attrs.ProductID;
                                FeatureReportLength = caps.FeatureReportByteLength;
                                LastError = null;
                                return true;
                            }
                        }
                        finally
                        {
                            HidD_FreePreparsedData(preparsed);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuffer);
                    }
                }

                LastError = "EVGA Z20 HID control interface (VID_3842, UsagePage 0x0008, Usage 0x004B) not found.";
                return false;
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }
        }
    }

    public bool SetFeature(byte[] report, int postDelayMs = 5)
    {
        lock (_ioLock)
        {
            if (!EnsureConnected())
                return false;

            if (TrySetFeatureCore(report, postDelayMs))
                return true;

            // Re-enumerate once in case the USB handle path changed after sleep/reconnect.
            if (FindDevice() && TrySetFeatureCore(report, postDelayMs))
                return true;

            DevicePath = null;
            return false;
        }
    }

    public bool SetAndGetFeature(byte[] report, int waitBeforeGetMs = 20)
    {
        lock (_ioLock)
        {
            if (!EnsureConnected())
                return false;

            if (TrySetAndGetFeatureCore(report, waitBeforeGetMs))
                return true;

            if (FindDevice() && TrySetAndGetFeatureCore(report, waitBeforeGetMs))
                return true;

            DevicePath = null;
            return false;
        }
    }

    private bool EnsureConnected()
    {
        if (!string.IsNullOrEmpty(DevicePath))
            return true;

        return FindDevice();
    }

    private bool TrySetFeatureCore(byte[] report, int postDelayMs)
    {
        if (string.IsNullOrEmpty(DevicePath))
            return false;

        using var handle = CreateFile(DevicePath, GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            LastError = $"CreateFile failed (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        bool ok = HidD_SetFeature(handle, report, report.Length);
        if (!ok)
        {
            LastError = $"HidD_SetFeature(0x{report[0]:X2}) failed (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        if (postDelayMs > 0)
            Thread.Sleep(postDelayMs);

        LastError = null;
        return true;
    }

    private bool TrySetAndGetFeatureCore(byte[] report, int waitBeforeGetMs)
    {
        if (string.IsNullOrEmpty(DevicePath))
            return false;

        using var handle = CreateFile(DevicePath, GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            LastError = $"CreateFile failed (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        bool setOk = HidD_SetFeature(handle, report, report.Length);
        if (!setOk)
        {
            LastError = $"HidD_SetFeature(0x{report[0]:X2}) failed (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        if (waitBeforeGetMs > 0)
            Thread.Sleep(waitBeforeGetMs);

        bool getOk = HidD_GetFeature(handle, report, report.Length);
        if (!getOk)
        {
            LastError = $"HidD_GetFeature(0x{report[0]:X2}) failed (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        LastError = null;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HiddAttributes
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidpCaps
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HiddAttributes attributes);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HidpCaps capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] lpReportBuffer, int reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] lpReportBuffer, int reportBufferLength);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
}
