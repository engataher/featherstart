// Engine: startup entries, running apps, memory trimming, local AI model unloading. No UI here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Featherstart
{
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        [DllImport("ntdll.dll")] public static extern int NtSetSystemInformation(int cls, ref int info, int len);
        [DllImport("advapi32.dll", SetLastError = true)] public static extern bool OpenProcessToken(IntPtr h, uint acc, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct TOKEN_PRIV { public int Count; public long Luid; public int Attr; }
        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool AdjustTokenPrivileges(IntPtr tok, bool disableAll, ref TOKEN_PRIV np, int len, IntPtr prev, IntPtr retLen);

        public static bool EnablePrivilege(string name)
        {
            IntPtr tok;
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28, out tok)) return false;
            try
            {
                long luid;
                if (!LookupPrivilegeValue(null, name, out luid)) return false;
                TOKEN_PRIV tp = new TOKEN_PRIV { Count = 1, Luid = luid, Attr = 2 };
                if (!AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
                return Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(tok); }
        }

        public static string GetProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        public static void Memory(out ulong totalMB, out ulong availMB)
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(m);
            totalMB = m.ullTotalPhys / 1048576;
            availMB = m.ullAvailPhys / 1048576;
        }

        public static ulong AvailableMB()
        {
            ulong t, a;
            Memory(out t, out a);
            return a;
        }

        public static bool IsAdmin()
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    // ------------------------------------------------------------------ memory
    class CleanResult
    {
        public int Trimmed;
        public long FreedMB;
        public bool StandbyPurged;
        public bool Elevated;
    }

    static class MemoryCleaner
    {
        public static CleanResult Clean()
        {
            CleanResult r = new CleanResult { Elevated = Native.IsAdmin() };
            ulong before = Native.AvailableMB();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == 0 || p.Id == 4) continue;
                    IntPtr h = Native.OpenProcess(0x0400 | 0x0100, false, p.Id); // QUERY_INFORMATION | SET_QUOTA
                    if (h == IntPtr.Zero) h = Native.OpenProcess(0x1000 | 0x0100, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        if (Native.EmptyWorkingSet(h)) r.Trimmed++;
                        Native.CloseHandle(h);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            if (r.Elevated)
            {
                Native.EnablePrivilege("SeProfileSingleProcessPrivilege");
                Native.EnablePrivilege("SeIncreaseQuotaPrivilege");
                int cmd = 3; // MemoryFlushModifiedList
                Native.NtSetSystemInformation(80, ref cmd, 4);
                cmd = 4;     // MemoryPurgeStandbyList
                r.StandbyPurged = Native.NtSetSystemInformation(80, ref cmd, 4) == 0;
            }
            Thread.Sleep(300);
            r.FreedMB = (long)Native.AvailableMB() - (long)before;
            return r;
        }
    }

    // ------------------------------------------------------------------ startup entries
    class StartupEntry
    {
        public string Name;          // registry value name or startup-folder file name without extension
        public string ValueName;     // registry value name or startup-folder file name
        public string Command;
        public string ExePath;
        public string Scope;         // "this user" / "all users"
        public string Kind;          // "registry" / "startup folder"
        public RegistryHive ApprovedHive;
        public string ApprovedKey;
        public bool Enabled;
        public string Key { get { return ApprovedHive + "|" + ApprovedKey + "|" + ValueName; } }
        public bool AllUsers { get { return ApprovedHive == RegistryHive.LocalMachine; } }
    }

    static class StartupManager
    {
        const string AP = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        public const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static RegistryKey Base(RegistryHive h) { return RegistryKey.OpenBaseKey(h, RegistryView.Registry64); }

        public static List<StartupEntry> Load(string excludeExe)
        {
            List<StartupEntry> list = new List<StartupEntry>();
            AddRun(list, RegistryHive.CurrentUser, RUN, "this user", AP + "Run");
            AddRun(list, RegistryHive.LocalMachine, RUN, "all users", AP + "Run");
            AddRun(list, RegistryHive.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "all users", AP + "Run32");
            AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "this user");
            AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "all users");
            list.RemoveAll(e => string.Equals(e.ExePath, excludeExe, StringComparison.OrdinalIgnoreCase));
            foreach (StartupEntry e in list) e.Enabled = ReadApproved(e);
            return list;
        }

        static void AddRun(List<StartupEntry> list, RegistryHive hive, string key, string scope, string approved)
        {
            try
            {
                using (RegistryKey k = Base(hive).OpenSubKey(key))
                {
                    if (k == null) return;
                    foreach (string v in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(v)) continue;
                        string cmd = Convert.ToString(k.GetValue(v));
                        list.Add(new StartupEntry
                        {
                            Name = v, ValueName = v, Command = cmd, ExePath = ParseExe(cmd), Scope = scope, Kind = "registry",
                            ApprovedHive = hive, ApprovedKey = approved
                        });
                    }
                }
            }
            catch { }
        }

        static void AddFolder(List<StartupEntry> list, string dir, RegistryHive hive, string scope)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir))
                {
                    string fn = Path.GetFileName(f);
                    if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveLnk(f) : f;
                    list.Add(new StartupEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(f), ValueName = fn, Command = f,
                        ExePath = string.IsNullOrEmpty(target) ? f : target, Scope = scope, Kind = "startup folder",
                        ApprovedHive = hive, ApprovedKey = AP + "StartupFolder"
                    });
                }
            }
            catch { }
        }

        static string ResolveLnk(string path)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
                return (string)lnk.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
            }
            catch { return null; }
        }

        public static string ParseExe(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (cmd.StartsWith("\""))
            {
                int i = cmd.IndexOf('"', 1);
                return i > 0 ? cmd.Substring(1, i - 1) : cmd.Trim('"');
            }
            int x = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (x > 0) return cmd.Substring(0, x + 4);
            int sp = cmd.IndexOf(' ');
            return sp > 0 ? cmd.Substring(0, sp) : cmd;
        }

        static bool ReadApproved(StartupEntry e)
        {
            try
            {
                using (RegistryKey k = Base(e.ApprovedHive).OpenSubKey(e.ApprovedKey))
                {
                    if (k == null) return true;
                    byte[] b = k.GetValue(e.ValueName) as byte[];
                    if (b == null || b.Length == 0) return true;
                    return (b[0] & 1) == 0; // 02/06 enabled, 03/07 disabled: the flags Task Manager uses
                }
            }
            catch { return true; }
        }

        // Same switch as Task Manager's Enable/Disable: reversible, nothing is deleted.
        public static void SetEnabled(StartupEntry e, bool enabled)
        {
            using (RegistryKey k = Base(e.ApprovedHive).CreateSubKey(e.ApprovedKey))
            {
                byte[] b = new byte[12];
                b[0] = enabled ? (byte)2 : (byte)3;
                if (!enabled) BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()).CopyTo(b, 4);
                k.SetValue(e.ValueName, b, RegistryValueKind.Binary);
            }
            e.Enabled = enabled;
        }

        public static void AddUserRun(string name, string exePath)
        {
            using (RegistryKey k = Base(RegistryHive.CurrentUser).CreateSubKey(RUN))
                k.SetValue(name, "\"" + exePath + "\"");
            using (RegistryKey k = Base(RegistryHive.CurrentUser).CreateSubKey(AP + "Run"))
                k.SetValue(name, new byte[12] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        }

        public static bool SelfStartEnabled(string runName)
        {
            using (RegistryKey k = Base(RegistryHive.CurrentUser).OpenSubKey(RUN))
                return k != null && k.GetValue(runName) != null;
        }

        public static void SetSelfStart(string runName, string exePath, bool on)
        {
            using (RegistryKey k = Base(RegistryHive.CurrentUser).CreateSubKey(RUN))
            {
                if (on) k.SetValue(runName, "\"" + exePath + "\" --tray");
                else k.DeleteValue(runName, false);
            }
        }
    }

    // ------------------------------------------------------------------ running apps
    class AppGroup
    {
        public string Path;
        public List<int> Pids = new List<int>();
        public long Bytes;
    }

    static class RunningApps
    {
        public static List<AppGroup> Load()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            int session = Process.GetCurrentProcess().SessionId;
            int self = Process.GetCurrentProcess().Id;
            Dictionary<string, AppGroup> map = new Dictionary<string, AppGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == self || p.SessionId != session) continue;
                    string path = Native.GetProcessPath(p.Id);
                    if (string.IsNullOrEmpty(path) || path.StartsWith(win, StringComparison.OrdinalIgnoreCase)) continue;
                    AppGroup g;
                    if (!map.TryGetValue(path, out g)) { g = new AppGroup { Path = path }; map[path] = g; }
                    g.Pids.Add(p.Id);
                    g.Bytes += p.WorkingSet64;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return map.Values.ToList();
        }

        public static int End(AppGroup g)
        {
            int n = 0;
            foreach (int pid in g.Pids)
            {
                try { using (Process p = Process.GetProcessById(pid)) { p.Kill(); n++; } } catch { }
            }
            return n;
        }
    }

    // ------------------------------------------------------------------ local AI
    class AiProc { public int Pid; public string Label; }

    static class LocalAI
    {
        static readonly string[] ExeNames = {
            "ollama_llama_server", "llama-server", "llama-cli", "llamafile", "koboldcpp", "koboldcpp_cu12",
            "koboldcpp_nocuda", "lm studio", "lms", "jan", "gpt4all", "local-ai", "localai",
            "text-generation-launcher", "msty", "anythingllm"
        };
        static readonly string[] PyPatterns = {
            "llama_cpp", "vllm", "text-generation-webui", "text_generation", "koboldcpp", "exllama",
            "gpt4all", "lmdeploy", "sglang", "tabbyapi", "aphrodite", "mlc_llm"
        };

        // Polite unloads first: models leave RAM/VRAM and the apps keep running.
        public static List<string> SoftUnload()
        {
            List<string> log = new List<string>();
            try
            {
                string json = Http("GET", "http://127.0.0.1:11434/api/ps", null);
                Dictionary<string, object> obj = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object[] models = obj.ContainsKey("models") ? obj["models"] as object[] : null;
                if (models != null)
                    foreach (object m in models)
                    {
                        string name = Convert.ToString(((Dictionary<string, object>)m)["name"]);
                        try
                        {
                            Http("POST", "http://127.0.0.1:11434/api/generate", "{\"model\":\"" + name.Replace("\"", "") + "\",\"keep_alive\":0}");
                            log.Add("Unloaded " + name + " from Ollama");
                        }
                        catch (Exception ex) { log.Add("Ollama could not unload " + name + " (" + ex.Message + ")"); }
                    }
            }
            catch { /* Ollama is not running */ }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string lms in new[] { Path.Combine(home, @".lmstudio\bin\lms.exe"), Path.Combine(home, @".cache\lm-studio\bin\lms.exe") })
            {
                if (!File.Exists(lms)) continue;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(lms, "unload --all") { CreateNoWindow = true, UseShellExecute = false };
                    using (Process p = Process.Start(psi)) { if (p.WaitForExit(15000) && p.ExitCode == 0) log.Add("Unloaded LM Studio models"); }
                }
                catch { }
                break;
            }
            return log;
        }

        static string Http(string method, string url, string body)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = method == "GET" ? 1500 : 20000;
            req.Proxy = null;
            if (body != null)
            {
                byte[] data = Encoding.UTF8.GetBytes(body);
                req.ContentType = "application/json";
                req.ContentLength = data.Length;
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            }
            using (WebResponse resp = req.GetResponse())
            using (StreamReader r = new StreamReader(resp.GetResponseStream())) return r.ReadToEnd();
        }

        // Processes that hold models. The Ollama service itself (ollama serve / tray app) is left alone.
        public static List<AiProc> Find()
        {
            List<AiProc> found = new List<AiProc>();
            int self = Process.GetCurrentProcess().Id;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ProcessId, Name, CommandLine FROM Win32_Process"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    try
                    {
                        int pid = Convert.ToInt32(o["ProcessId"]);
                        if (pid == self) continue;
                        string name = Convert.ToString(o["Name"]);
                        string lc = Convert.ToString(o["CommandLine"] ?? "").ToLowerInvariant();
                        string bare = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
                        bool hit = ExeNames.Contains(bare)
                            || (bare == "ollama" && lc.Contains(" runner"))
                            || ((bare == "python" || bare == "pythonw" || bare == "python3") && PyPatterns.Any(lc.Contains));
                        if (hit) found.Add(new AiProc { Pid = pid, Label = name + "  (PID " + pid + ")" });
                    }
                    catch { }
                }
            }
            return found;
        }

        public static void Kill(int pid)
        {
            ProcessStartInfo psi = new ProcessStartInfo("taskkill", "/PID " + pid + " /T /F") { CreateNoWindow = true, UseShellExecute = false };
            using (Process p = Process.Start(psi)) p.WaitForExit(5000);
        }
    }
}
