using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FileMover.App.Tests.TestSupport;

/// <summary>
/// Creates a large file that takes almost no disk space (an NTFS sparse file), so tests can use a real
/// folder over 1 GB without writing 1 GB.
/// </summary>
internal static partial class SparseFile
{
    private const uint FsctlSetSparse = 0x000900C4;

    public static void Create(string path, long length)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        if (!DeviceIoControl(stream.SafeFileHandle, FsctlSetSparse, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new IOException("Couldn't make a sparse file.", Marshal.GetLastPInvokeError());
        }

        stream.SetLength(length);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device,
        uint controlCode,
        IntPtr inBuffer,
        uint inBufferSize,
        IntPtr outBuffer,
        uint outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);
}
