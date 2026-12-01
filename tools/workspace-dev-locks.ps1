function Get-WorkspaceDevLockedFiles([string]$Directory) {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or [string]::IsNullOrEmpty($Directory) -or
        -not (Test-Path -LiteralPath $Directory -PathType Container)) { return }

    if (-not ('AwithGameFrame.Tools.WorkspaceFileLocks' -as [type])) {
        try {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AwithGameFrame.Tools
{
    public static class WorkspaceFileLocks
    {
        private const uint DeleteAccess = 0x10000;
        private const uint ShareAll = 7;
        private const uint OpenExisting = 3;
        private const int SharingViolation = 32;
        private const int LockViolation = 33;
        private const int MoreData = 234;
        private const int SessionKeyLength = 32;

        public static bool PreventsReplacement(string path)
        {
            using (var handle = CreateFile(path, DeleteAccess, ShareAll, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
            {
                if (!handle.IsInvalid) return false;
                int error = Marshal.GetLastWin32Error();
                return error == SharingViolation || error == LockViolation;
            }
        }

        public static Owner[] GetOwners(string path)
        {
            int session;
            if (RmStartSession(out session, 0, new StringBuilder(SessionKeyLength + 1)) != 0)
                return Array.Empty<Owner>();
            try
            {
                if (RmRegisterResources(session, 1, new[] { path }, 0, IntPtr.Zero, 0, IntPtr.Zero) != 0)
                    return Array.Empty<Owner>();
                uint count = 0;
                ProcessInfo[] entries = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    uint needed;
                    uint rebootReasons = 0;
                    int result = RmGetList(session, out needed, ref count, entries, ref rebootReasons);
                    if (result == 0)
                    {
                        var owners = new Owner[count];
                        for (int i = 0; i < owners.Length; i++)
                            owners[i] = new Owner(entries[i].Process.Id, entries[i].ApplicationName);
                        return owners;
                    }
                    if (result != MoreData || needed == 0)
                        return Array.Empty<Owner>();
                    count = needed;
                    entries = new ProcessInfo[count];
                }
                return Array.Empty<Owner>();
            }
            finally { RmEndSession(session); }
        }

        public sealed class Owner
        {
            public int Pid { get; private set; }
            public string Name { get; private set; }

            internal Owner(int pid, string name) { Pid = pid; Name = name; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UniqueProcess
        {
            internal int Id;
            internal System.Runtime.InteropServices.ComTypes.FILETIME StartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessInfo
        {
            internal UniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string ApplicationName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string ServiceName;
            internal int ApplicationType;
            internal uint Status;
            internal uint SessionId;
            [MarshalAs(UnmanagedType.Bool)] internal bool Restartable;
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint disposition, uint flags, IntPtr template);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out int session, int flags, StringBuilder key);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(int session, uint fileCount,
            [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] files,
            uint processCount, IntPtr processes, uint serviceCount, IntPtr services);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(int session, out uint needed, ref uint count,
            [In, Out] ProcessInfo[] processes, ref uint rebootReasons);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(int session);
    }
}
'@ -ErrorAction Stop
        }
        catch { return }
    }

    # Godot writes assemblies in Framework. Unity writes them in the workspace package's Plugins directory.
    foreach ($path in @($Directory, (Join-Path $Directory 'Plugins'))) {
        $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
        if (-not $item -or -not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        foreach ($file in @(Get-ChildItem -LiteralPath $item.FullName -File -Force -ErrorAction SilentlyContinue)) {
            if ($file.Extension -notin @('.dll', '.pdb') -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
            $owners = @()
            try {
                $owners = @([AwithGameFrame.Tools.WorkspaceFileLocks]::GetOwners($file.FullName) | ForEach-Object {
                    [ordered]@{ pid = $_.Pid; name = $_.Name }
                })
            }
            catch { }
            # Moving a parent directory can fail while an open child file shares delete access.
            if ($owners.Count -gt 0 -or [AwithGameFrame.Tools.WorkspaceFileLocks]::PreventsReplacement($file.FullName)) {
                [pscustomobject]@{ path = $file.FullName; owners = $owners }
            }
        }
    }
}
