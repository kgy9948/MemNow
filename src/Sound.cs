// 지금 소리를 내거나 마이크를 쓰는 프로세스 (Windows 오디오 세션). 읽기만 함.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NowKit;

namespace MemNow
{
    public static class Sound
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection c); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2 { [PreserveSig] int GetAudioSessionControl(IntPtr a, int b, out IntPtr c); [PreserveSig] int GetSimpleAudioVolume(IntPtr a, int b, out IntPtr c); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int s);
            [PreserveSig] int GetDisplayName(out IntPtr p); [PreserveSig] int SetDisplayName(IntPtr p, IntPtr g); [PreserveSig] int GetIconPath(out IntPtr p); [PreserveSig] int SetIconPath(IntPtr p, IntPtr g);
            [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr g); [PreserveSig] int Register(IntPtr n); [PreserveSig] int Unregister(IntPtr n);
            [PreserveSig] int GetSessionIdentifier(out IntPtr p); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr p); [PreserveSig] int GetProcessId(out int pid);
        }

        /// <summary>null = 읽지 못함</summary>
        public static HashSet<int> Active()
        {
            var held = new List<object>();
            try
            {
                var r = new HashSet<int>();
                var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); held.Add(en);
                if (en.EnumAudioEndpoints(2 /*스피커 + 마이크*/, 1 /*켜진 것*/, out var col) != 0) return null;
                held.Add(col); if (col.GetCount(out int n) != 0) return null;
                var iid = typeof(IAudioSessionManager2).GUID;
                for (int i = 0; i < n; i++)
                {
                    if (col.Item(i, out var dev) != 0) return null; held.Add(dev);
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) return null; held.Add(o);
                    if (((IAudioSessionManager2)o).GetSessionEnumerator(out var se) != 0) return null; held.Add(se);
                    if (se.GetCount(out int k) != 0) return null;
                    for (int j = 0; j < k; j++)
                    {
                        if (se.GetSession(j, out var s) != 0) continue; held.Add(s);
                        var c = s as IAudioSessionControl2; if (c == null || c.GetState(out int st) != 0 || st != 1) continue;
                        if (c.GetProcessId(out int pid) >= 0 && pid > 0) r.Add(pid);
                    }
                }
                return r;
            }
            catch (Exception ex) { Kit.Log("소리 확인 실패: " + ex.Message); return null; }
            finally { for (int i = held.Count - 1; i >= 0; i--) try { if (held[i] != null) Marshal.ReleaseComObject(held[i]); } catch { } }
        }
    }
}
