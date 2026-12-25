// 시스템 메모리 상태와 정리 명령 (Windows 내부 API).
// 대기(Standby) · 수정됨(Modified) 목록 조회와 비우기는 관리자 + SeProfileSingleProcessPrivilege 가 필요하다.
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using NowKit;

namespace MemNow
{
    public sealed class MemStatus
    {
        public long Total, Available, InUse, Standby = -1, Modified = -1, Free = -1, Compressed = -1, Cache, CommitTotal, CommitLimit, KernelPaged, KernelNonpaged;
        public int Load, Processes, Threads, Handles;
        public double UsedRatio => Total > 0 ? (Total - Available) / (double)Total : 0;
    }

    public static class Mem
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        [StructLayout(LayoutKind.Sequential)]
        struct PERFORMANCE_INFORMATION { public uint cb; public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize; public uint HandleCount, ProcessCount, ThreadCount; }
        [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION p, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_MEMORY_LIST_INFORMATION
        {
            public UIntPtr ZeroPageCount, FreePageCount, ModifiedPageCount, ModifiedNoWritePageCount, BadPageCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public UIntPtr[] PageCountByPriority;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public UIntPtr[] RepurposedPagesByPriority;
            public UIntPtr ModifiedPageCountPageFile;
        }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, ref SYSTEM_MEMORY_LIST_INFORMATION info, int len, out int ret);
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int cls, ref int cmd, int len);
        [StructLayout(LayoutKind.Sequential)] struct MEMORY_COMBINE_INFORMATION_EX { public IntPtr Handle; public UIntPtr PagesCombined; public uint Flags; }
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int cls, ref MEMORY_COMBINE_INFORMATION_EX info, int len);

        // 권한 켜기
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct LUID_AND_ATTR { public long Luid; public uint Attr; }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVS { public uint Count; public LUID_AND_ATTR P; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool disableAll, ref TOKEN_PRIVS n, int len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, int flags);

        static bool _privs;
        public static bool EnablePrivileges()
        {
            if (_privs) return true;
            if (!Kit.IsAdmin) return false;
            bool ok = true;
            foreach (var name in new[] { "SeProfileSingleProcessPrivilege", "SeIncreaseQuotaPrivilege", "SeDebugPrivilege" })
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x0020 | 0x0008, out var tok)) { ok = false; continue; }
                try
                {
                    if (!LookupPrivilegeValue(null, name, out var luid)) { ok = false; continue; }
                    var tp = new TOKEN_PRIVS { Count = 1, P = new LUID_AND_ATTR { Luid = luid, Attr = 2 } };
                    if (!AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) ok = false;
                }
                finally { CloseHandle(tok); }
            }
            return _privs = ok;
        }

        public static long PageSize = Environment.SystemPageSize;

        /// <summary>시험 · 스크린샷용 가짜 상태 (null 이면 진짜)</summary>
        public static Func<MemStatus> Fake;
        public static MemStatus Status()
        {
            if (Fake != null) return Fake();
            var s = new MemStatus();
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref m)) { s.Total = (long)m.ullTotalPhys; s.Available = (long)m.ullAvailPhys; s.Load = (int)m.dwMemoryLoad; }
            if (GetPerformanceInfo(out var p, Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION))))
            {
                long ps = (long)p.PageSize; PageSize = ps;
                s.CommitTotal = (long)p.CommitTotal * ps; s.CommitLimit = (long)p.CommitLimit * ps; s.Cache = (long)p.SystemCache * ps;
                s.KernelPaged = (long)p.KernelPaged * ps; s.KernelNonpaged = (long)p.KernelNonpaged * ps;
                s.Processes = (int)p.ProcessCount; s.Threads = (int)p.ThreadCount; s.Handles = (int)p.HandleCount;
            }
            s.InUse = s.Total - s.Available;
            if (Kit.IsAdmin && EnablePrivileges())
            {
                var li = new SYSTEM_MEMORY_LIST_INFORMATION();
                if (NtQuerySystemInformation(80, ref li, Marshal.SizeOf(typeof(SYSTEM_MEMORY_LIST_INFORMATION)), out _) == 0)
                {
                    s.Standby = li.PageCountByPriority.Sum(x => (long)x) * PageSize;
                    s.Modified = (long)li.ModifiedPageCount * PageSize;
                    s.Free = ((long)li.FreePageCount + (long)li.ZeroPageCount) * PageSize;
                }
            }
            try { var mc = Procs.Last?.FirstOrDefault(x => x.Name == "Memory Compression"); if (mc != null) s.Compressed = mc.WorkingSet; } catch { }
            return s;
        }

        // ── 정리 명령 ──
        public const int EmptyWorkingSets = 2, FlushModified = 3, PurgeStandby = 4, PurgeLowStandby = 5;
        /// <summary>메모리 목록 명령. 성공하면 true</summary>
        public static bool Command(int cmd)
        {
            if (!EnablePrivileges()) return false;
            int c = cmd;
            return NtSetSystemInformation(80, ref c, 4) == 0;
        }
        /// <summary>같은 내용의 페이지 합치기 (Windows 10+)</summary>
        public static long Combine()
        {
            if (!EnablePrivileges()) return -1;
            var ci = new MEMORY_COMBINE_INFORMATION_EX();
            return NtSetSystemInformation(130, ref ci, Marshal.SizeOf(typeof(MEMORY_COMBINE_INFORMATION_EX))) == 0 ? (long)ci.PagesCombined * PageSize : -1;
        }
        /// <summary>시스템 파일 캐시 줄이기</summary>
        public static bool TrimFileCache() { EnablePrivileges(); return SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0); }

        public sealed class CleanResult { public long Before, After; public string[] Done; public long Freed => Math.Max(0, After - Before); }
        /// <summary>정리 묶음: ws(작업 집합 비우기) · modified · standby(all/low) · combine · cache</summary>
        public static CleanResult Clean(bool ws, bool modified, bool standby, bool lowStandbyOnly, bool combine, bool cache, string source = null)
        {
            var done = new System.Collections.Generic.List<string>();
            long before = Status().Available;
            if (ws && Command(EmptyWorkingSets)) done.Add("작업 집합 비우기");
            if (modified && Command(FlushModified)) done.Add("수정된 메모리 쓰기");
            if (cache && TrimFileCache()) done.Add("파일 캐시 줄이기");
            if (standby && Command(lowStandbyOnly ? PurgeLowStandby : PurgeStandby)) done.Add(lowStandbyOnly ? "낮은 우선순위 대기 메모리 비우기" : "대기 메모리 비우기");
            if (combine && Combine() >= 0) done.Add("같은 페이지 합치기");
            System.Threading.Thread.Sleep(150);
            var res = new CleanResult { Before = before, After = Status().Available, Done = done.ToArray() };
            if (source != null) History.Add(source, res);
            return res;
        }
    }
}
