// RAM 모듈 정보 (WMI · SMBIOS): 슬롯 위치 · 용량 · 정격/실제 속도 · 제조사 · 제품명(파트 번호) · 종류 · 전압 + 빈 슬롯 수
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace MemNow
{
    public sealed class RamModule
    {
        public string Slot, Bank, Maker, Part, Serial, Type, Form;
        public long Capacity;
        public int Speed, Configured, VoltageMv, DataWidth;
        public bool Empty;
    }

    public sealed class RamInfo
    {
        public List<RamModule> Modules = new List<RamModule>();
        public int Slots;            // 메인보드 슬롯 수 (SMBIOS 기준)
        public long MaxCapacity;     // 메인보드 최대 용량
        public string Error;
        public int Used => Modules.Count(m => !m.Empty);
        public long Total => Modules.Sum(m => m.Capacity);
        public string Channel
        {
            get
            {
                var m = Modules.Where(x => !x.Empty).ToList();
                if (m.Count == 0) return "";
                bool same = m.Select(x => x.Capacity).Distinct().Count() == 1 && m.Select(x => x.Part).Distinct().Count() == 1;
                if (m.Count == 1) return "싱글 채널 (모듈 1개)";
                if (m.Count % 2 == 0) return same ? "듀얼 채널 (같은 모듈 " + m.Count + "개)" : "듀얼 채널 가능 (용량 · 모델이 서로 다름)";
                return "모듈 " + m.Count + "개 — 일부만 듀얼 채널로 동작할 수 있음";
            }
        }
    }

    public static class Modules
    {
        static readonly Dictionary<string, string> Jedec = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["80CE"] = "Samsung", ["CE00"] = "Samsung", ["80AD"] = "SK hynix", ["AD00"] = "SK hynix", ["HYNIX"] = "SK hynix",
            ["802C"] = "Micron", ["2C00"] = "Micron", ["859B"] = "Crucial", ["9B85"] = "Crucial", ["0198"] = "Kingston", ["9801"] = "Kingston",
            ["029E"] = "Corsair", ["9E02"] = "Corsair", ["04CD"] = "G.Skill", ["CD04"] = "G.Skill", ["04CB"] = "ADATA", ["CB04"] = "ADATA",
            ["04EF"] = "TeamGroup", ["EF04"] = "TeamGroup", ["8502"] = "Patriot", ["0502"] = "Patriot", ["8551"] = "Qimonda", ["0783"] = "Transcend",
            ["8634"] = "Gigabyte", ["0A05"] = "Netac", ["881A"] = "Lexar", ["0B03"] = "Klevv", ["0B07"] = "Klevv", ["8A76"] = "CXMT", ["1315"] = "CXMT",
        };
        static readonly Dictionary<int, string> Types = new Dictionary<int, string>
        {
            [20] = "DDR", [21] = "DDR2", [24] = "DDR3", [26] = "DDR4", [27] = "LPDDR", [28] = "LPDDR2", [29] = "LPDDR3", [30] = "LPDDR4", [34] = "DDR5", [35] = "LPDDR5",
        };

        public static string Maker(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            raw = raw.Trim();
            if (raw.Length >= 4 && raw.All(Uri.IsHexDigit) && Jedec.TryGetValue(raw.Substring(0, 4), out var n)) return n;
            foreach (var kv in Jedec) if (raw.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0 && kv.Key.Length > 4) return kv.Value;
            if (raw.All(c => c == '0' || c == 'F')) return "";
            return raw;
        }

        static T V<T>(ManagementBaseObject o, string p, T def = default)
        {
            try { var v = o[p]; if (v == null) return def; return (T)Convert.ChangeType(v, typeof(T)); } catch { return def; }
        }

        public static RamInfo Read()
        {
            var r = new RamInfo();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                    foreach (var o in s.Get())
                    {
                        int smb = V<int>(o, "SMBIOSMemoryType"), mt = V<int>(o, "MemoryType"), ff = V<int>(o, "FormFactor");
                        r.Modules.Add(new RamModule
                        {
                            Slot = (V<string>(o, "DeviceLocator") ?? "").Trim(), Bank = (V<string>(o, "BankLabel") ?? "").Trim(),
                            Maker = Maker(V<string>(o, "Manufacturer")), Part = (V<string>(o, "PartNumber") ?? "").Trim(), Serial = (V<string>(o, "SerialNumber") ?? "").Trim(),
                            Capacity = V<long>(o, "Capacity"), Speed = V<int>(o, "Speed"), Configured = V<int>(o, "ConfiguredClockSpeed"),
                            VoltageMv = V<int>(o, "ConfiguredVoltage"), DataWidth = V<int>(o, "DataWidth"),
                            Type = Types.TryGetValue(smb, out var t) ? t : Types.TryGetValue(mt, out var t2) ? t2 : "",
                            Form = ff == 8 ? "DIMM" : ff == 12 ? "SO-DIMM" : ff == 13 ? "SRIMM" : "",
                        });
                    }
                using (var s = new ManagementObjectSearcher("SELECT MemoryDevices, MaxCapacity, MaxCapacityEx, Use FROM Win32_PhysicalMemoryArray"))
                    foreach (var o in s.Get())
                    {
                        if (V<int>(o, "Use") != 3 && V<int>(o, "Use") != 0) continue; // 3 = 시스템 메모리
                        r.Slots += V<int>(o, "MemoryDevices");
                        long ex = V<long>(o, "MaxCapacityEx"), mc = V<long>(o, "MaxCapacity");
                        r.MaxCapacity += (ex > 0 ? ex : mc) * 1024;
                    }
            }
            catch (Exception ex) { r.Error = ex.Message; }
            r.Modules = r.Modules.OrderBy(m => m.Slot, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = r.Used; i < r.Slots; i++) r.Modules.Add(new RamModule { Empty = true, Slot = "(빈 슬롯)" });
            return r;
        }
    }
}
