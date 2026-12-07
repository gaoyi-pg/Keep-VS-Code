using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CloseToTaskbar {
    static class Native {
        internal const int AddOwner = 0x8001, RemoveOwner = 0x8002, Stop = 0x8003;
        internal const uint RequestVersion = 0x8004;
        internal const int ProtocolVersion = 10000;
        internal delegate IntPtr MouseProc(int code, IntPtr message, IntPtr data);
        internal delegate bool EnumProc(IntPtr window, IntPtr parameter);
        [StructLayout(LayoutKind.Sequential)] internal struct Point { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct MouseData { internal Point Point; internal uint Mouse, Flags, Time; internal UIntPtr Extra; }
        [DllImport("user32.dll", SetLastError=true)] internal static extern IntPtr SetWindowsHookEx(int kind, MouseProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] internal static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] internal static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr window, StringBuilder name, int count);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wparam, IntPtr lparam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        internal static bool IsCodeWindow(IntPtr window, string codePath) {
            if (window == IntPtr.Zero || !IsWindow(window) || GetWindow(window, 4) != IntPtr.Zero) return false;
            var className = new StringBuilder(128);
            GetClassName(window, className, className.Capacity);
            if (!className.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal)) return false;
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            IntPtr process = OpenProcess(0x1000, false, pid);
            if (process == IntPtr.Zero) return false;
            try {
                var path = new StringBuilder(32768);
                int size = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref size) &&
                    String.Equals(path.ToString(), codePath, StringComparison.OrdinalIgnoreCase);
            } finally { CloseHandle(process); }
        }

        internal static List<IntPtr> CodeWindows(string codePath) {
            var result = new List<IntPtr>();
            EnumWindows(delegate(IntPtr window, IntPtr unused) {
                if (IsWindowVisible(window) && IsCodeWindow(window, codePath)) result.Add(window);
                return true;
            }, IntPtr.Zero);
            return result;
        }
    }

    sealed class MessageWindow : NativeWindow, IDisposable {
        readonly Action<int, int> receive;
        internal MessageWindow(string title, Action<int, int> receive) {
            this.receive = receive;
            CreateHandle(new CreateParams { Caption = title, Parent = new IntPtr(-3) });
        }
        protected override void WndProc(ref Message message) {
            if (message.Msg == Native.RequestVersion) {
                message.Result = new IntPtr(Native.ProtocolVersion);
                return;
            }
            if (message.Msg >= Native.AddOwner && message.Msg <= Native.Stop) {
                receive(message.Msg, message.WParam.ToInt32());
                return;
            }
            base.WndProc(ref message);
        }
        public void Dispose() { DestroyHandle(); }
    }

    sealed class Companion : ApplicationContext {
        readonly string codePath, logPath;
        readonly HashSet<int> owners = new HashSet<int>();
        readonly MessageWindow messages;
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly Native.MouseProc callback;
        readonly object logLock = new object();
        IntPtr hook, lastWindow;
        bool swallowRelease;
        DateTime started = DateTime.UtcNow;

        internal Companion(string codePath, string logPath, string title, int owner) {
            this.codePath = codePath;
            this.logPath = logPath;
            if (owner > 0) owners.Add(owner);
            messages = new MessageWindow(title, Receive);
            callback = Mouse;
            hook = Native.SetWindowsHookEx(14, callback, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            var menu = new ContextMenuStrip();
            bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
            menu.Items.Add(chinese ? "打开 VS Code" : "Open VS Code", null, delegate { Restore(); });
            menu.Items.Add(chinese ? "退出 VS Code" : "Quit VS Code", null, delegate { QuitCode(); });
            tray = new NotifyIcon {
                Text = "Keep VS Code",
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(codePath),
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.DoubleClick += delegate { Restore(); };
            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += delegate { Maintain(); };
            timer.Start();
            Log("START version=1.0.0 owners=" + owners.Count);
        }

        void Receive(int command, int owner) {
            if (command == Native.AddOwner && owner > 0) owners.Add(owner);
            else if (command == Native.RemoveOwner) owners.Remove(owner);
            else if (command == Native.Stop) ExitThread();
        }

        IntPtr Mouse(int code, IntPtr message, IntPtr data) {
            if (code >= 0) {
                int kind = message.ToInt32();
                if (kind == 0x0202 && swallowRelease) {
                    swallowRelease = false;
                    return new IntPtr(1);
                }
                if (kind == 0x0201) {
                    var mouse = (Native.MouseData)Marshal.PtrToStructure(data, typeof(Native.MouseData));
                    IntPtr window = Native.GetAncestor(Native.WindowFromPoint(mouse.Point), 2);
                    if (Native.IsWindowEnabled(window) && Native.IsCodeWindow(window, codePath)) {
                        uint coordinates = (((uint)mouse.Point.Y & 0xffffu) << 16) | ((uint)mouse.Point.X & 0xffffu);
                        IntPtr hit;
                        IntPtr ok = Native.SendMessageTimeout(window, 0x0084, IntPtr.Zero,
                            new IntPtr(unchecked((int)coordinates)), 2, 30, out hit);
                        if (ok != IntPtr.Zero && hit.ToInt32() == 20) {
                            lastWindow = window;
                            swallowRelease = true;
                            Native.ShowWindowAsync(window, 6);
                            ThreadPool.QueueUserWorkItem(delegate { Log("MINIMIZE hwnd=" + window); });
                            return new IntPtr(1);
                        }
                    }
                }
            }
            return Native.CallNextHookEx(hook, code, message, data);
        }

        void Restore() {
            var windows = Native.CodeWindows(codePath);
            IntPtr window = windows.Contains(lastWindow) ? lastWindow :
                (windows.Count > 0 ? windows[0] : IntPtr.Zero);
            if (window == IntPtr.Zero) return;
            if (Native.IsIconic(window)) Native.ShowWindowAsync(window, 9);
            Native.SetForegroundWindow(window);
        }

        void QuitCode() {
            bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
            if (MessageBox.Show(chinese ? "确定退出 VS Code？" : "Quit VS Code?", "Keep VS Code", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            foreach (IntPtr window in Native.CodeWindows(codePath))
                Native.PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }

        void Maintain() {
            owners.RemoveWhere(delegate(int pid) {
                try {
                    using (var process = Process.GetProcessById(pid)) {
                        return process.HasExited;
                    }
                }
                catch (ArgumentException) { return true; }
                catch (Win32Exception) { return false; }
            });
            if (owners.Count == 0 && (DateTime.UtcNow - started).TotalSeconds > 5) ExitThread();
        }

        void Log(string text) {
            if (String.IsNullOrEmpty(logPath)) return;
            try {
                lock (logLock) {
                    File.AppendAllText(logPath, DateTime.UtcNow.ToString("o") + " " + text + Environment.NewLine);
                }
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }

        protected override void ExitThreadCore() {
            timer.Stop();
            timer.Dispose();
            if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            tray.Visible = false;
            tray.Dispose();
            messages.Dispose();
            Log("STOP");
            base.ExitThreadCore();
        }
    }

    static class Program {
        static string Value(string[] args, string key) {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
        }

        [STAThread]
        static int Main(string[] args) {
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            string codePath = Value(args, "--code-path");
            string logPath = Value(args, "--log");
            int owner;
            Int32.TryParse(Value(args, "--owner"), out owner);
            if (String.IsNullOrEmpty(codePath)) return 2;
            string identity = WindowsIdentity.GetCurrent().User.Value + "|" + codePath.ToLowerInvariant();
            string title;
            using (var hash = SHA256.Create()) {
                title = "VSCodeCloseToTaskbar_" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "").Substring(0, 24);
            }
            bool stop = Array.IndexOf(args, "--stop") >= 0;
            bool release = Array.IndexOf(args, "--release") >= 0;
            if (stop || release) {
                IntPtr target = Native.FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, title);
                if (target != IntPtr.Zero)
                    Native.PostMessage(target, stop ? Native.Stop : Native.RemoveOwner, new IntPtr(owner), IntPtr.Zero);
                return 0;
            }
            using (var mutex = new Mutex(false, @"Local\" + title)) {
                bool acquired;
                try {
                    acquired = mutex.WaitOne(0);
                } catch (AbandonedMutexException) {
                    acquired = true;
                }
                if (!acquired) {
                    for (int attempt = 0; attempt < 20; attempt++) {
                        IntPtr target = Native.FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, title);
                        if (target == IntPtr.Zero) {
                            Thread.Sleep(50);
                            continue;
                        }
                        IntPtr version;
                        IntPtr responded = Native.SendMessageTimeout(target, Native.RequestVersion, IntPtr.Zero, IntPtr.Zero, 2, 100, out version);
                        if (responded == IntPtr.Zero) {
                            Thread.Sleep(50);
                            continue;
                        }
                        if (version.ToInt32() >= Native.ProtocolVersion) {
                            Native.PostMessage(target, Native.AddOwner, new IntPtr(owner), IntPtr.Zero);
                            return 0;
                        }
                        Native.PostMessage(target, Native.Stop, IntPtr.Zero, IntPtr.Zero);
                        try {
                            acquired = mutex.WaitOne(3000);
                        } catch (AbandonedMutexException) {
                            acquired = true;
                        }
                        break;
                    }
                    if (!acquired) return 3;
                }
                try {
                    Application.EnableVisualStyles();
                    using (var companion = new Companion(codePath, logPath, title, owner))
                        Application.Run(companion);
                    return 0;
                } catch (Exception error) {
                    if (!String.IsNullOrEmpty(logPath))
                        File.AppendAllText(logPath, DateTime.UtcNow.ToString("o") + " ERROR " + error + Environment.NewLine);
                    return 1;
                } finally {
                    mutex.ReleaseMutex();
                }
            }
        }
    }
}
