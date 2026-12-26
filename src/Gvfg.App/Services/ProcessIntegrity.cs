using System.Runtime.InteropServices;

namespace Gvfg.App.Services;

/// <summary>
/// Compares the integrity level of this process with the process that owns the taskbar.
/// When Explorer and its taskbar run at a higher integrity level, UIPI silently blocks
/// Shell_NotifyIcon from a normal (medium-integrity) GVFG process, so no tray icon appears.
/// </summary>
internal static class ProcessIntegrity
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenIntegrityLevel = 25;

    public static int CurrentIntegrityRid => ReadIntegrityRid(GetCurrentProcess());

    public static int ShellTrayIntegrityRid
    {
        get
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero)
                {
                    return 0;
                }

                GetWindowThreadProcessId(tray, out uint processId);
                if (processId == 0)
                {
                    return 0;
                }

                IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
                if (process == IntPtr.Zero)
                {
                    return 0;
                }

                try
                {
                    return ReadIntegrityRid(process);
                }
                finally
                {
                    CloseHandle(process);
                }
            }
            catch
            {
                return 0;
            }
        }
    }

    public static bool IsShellTrayHigherThanCurrent()
    {
        int current;
        int shell;
        try
        {
            current = CurrentIntegrityRid;
            shell = ShellTrayIntegrityRid;
        }
        catch
        {
            return false;
        }

        return current > 0 && shell > current;
    }

    private static int ReadIntegrityRid(IntPtr process)
    {
        if (!OpenProcessToken(process, TokenQuery, out IntPtr token))
        {
            return 0;
        }

        IntPtr buffer = IntPtr.Zero;
        try
        {
            buffer = Marshal.AllocHGlobal(256);
            if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, 256, out _))
            {
                return 0;
            }

            IntPtr sid = Marshal.ReadIntPtr(buffer);
            if (sid == IntPtr.Zero)
            {
                return 0;
            }

            byte count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
            if (count == 0)
            {
                return 0;
            }

            return Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }

            CloseHandle(token);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int informationClass, IntPtr information, int length, out int returnedLength);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);
}
