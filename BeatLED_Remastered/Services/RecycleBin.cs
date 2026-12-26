using System.Runtime.InteropServices;

namespace BeatLED_Remastered.Services;

/// <summary>
/// Moves folders to the Windows recycle bin. The one of Microsoft.VisualBasic shows a dialog and waits for an answer if
/// a file is in use, which nobody may see while the app is used in the browser.
/// </summary>
public static class RecycleBin
{
    private const uint Delete = 3;
    private const ushort Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoErrorDialog = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileOperation
    {
        public nint Window;
        public uint Function;
        public nint From;
        public nint To;
        public ushort Flags;
        public int AnyAborted;
        public nint NameMappings;
        public nint ProgressTitle;
    }

    [DllImport("shell32.dll", EntryPoint = "SHFileOperationW")]
    private static extern int Run(ref FileOperation operation);

    /// <exception cref="IOException">The folder could not be moved, for example because a file is in use.</exception>
    public static void MoveFolder(string path)
    {
        // The list of paths ends with an empty one.
        nint from = Marshal.StringToHGlobalUni(path + '\0');
        try
        {
            var operation = new FileOperation { Function = Delete, From = from, Flags = AllowUndo | NoConfirmation | Silent | NoErrorDialog };
            int result = Run(ref operation);
            if (result != 0 || operation.AnyAborted != 0 || Directory.Exists(path))
                throw new IOException($"Windows could not move it to the recycle bin (code {result}).");
        }
        finally
        {
            Marshal.FreeHGlobal(from);
        }
    }
}
