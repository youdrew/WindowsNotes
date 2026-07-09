// WindowNotes - 给任意窗口贴一张跟随移动、永远置顶、可编辑、自动保存的便签
// 目标场景:多开 Claude Code 窗口时标注"这个窗口在干嘛",以及暂存要发的草稿文字。
// 构建:运行 build.cmd(使用系统自带 .NET Framework 4.x csc.exe,无任何外部依赖)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;
using Microsoft.Win32;

[assembly: AssemblyTitle("WindowNotes")]
[assembly: AssemblyProduct("WindowNotes")]
[assembly: AssemblyDescription("Floating sticky notes attached to windows")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace WindowNotes
{
    // ================= Win32 =================
    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate void WinEventDelegate(IntPtr hHook, uint ev, IntPtr hwnd, int idObject, int idChild, uint tid, uint time);

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint evMin, uint evMax, IntPtr hMod, WinEventDelegate cb, uint idProcess, uint idThread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hHook);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wp, ref COPYDATASTRUCT cds);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern int GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int val, int size);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] public static extern int DwmGetWindowAttributeRect(IntPtr hWnd, int attr, out RECT val, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int val, int size);

        public const int WM_HOTKEY = 0x0312;
        public const int WM_COPYDATA = 0x004A;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_NCHITTEST = 0x0084;
        public const int WM_EXITSIZEMOVE = 0x0232;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOOWNERZORDER = 0x0200;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        [DllImport("kernel32.dll")] public static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern uint GetConsoleTitle(StringBuilder sb, uint size);
        [DllImport("kernel32.dll")] public static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public Rectangle ToRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    // ================= 数据模型 =================
    public class NoteData
    {
        public string Id { get; set; }
        public string Exe { get; set; }
        public string Cls { get; set; }
        public string LastTitle { get; set; }
        public int RL { get; set; }
        public int RT { get; set; }
        public int RR { get; set; }
        public int RB { get; set; }
        public string Text { get; set; }
        public int ColorIndex { get; set; }
        public int AnchorDx { get; set; }
        public int AnchorDy { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public bool Collapsed { get; set; }
        public bool MdView { get; set; }
        public int ExpandedH { get; set; }
        public int Mode { get; set; }   // 0=智能 1=总是 2=仅前台
        public string CreatedUtc { get; set; }
        public string UpdatedUtc { get; set; }

        public NoteData()
        {
            Id = Guid.NewGuid().ToString("N");
            Exe = ""; Cls = ""; LastTitle = ""; Text = "";
            ColorIndex = 0; Mode = 0;
            W = 300; H = 180; ExpandedH = 180;
            AnchorDx = -318; AnchorDy = 44;
            CreatedUtc = DateTime.UtcNow.ToString("o");
            UpdatedUtc = CreatedUtc;
        }

        public Rectangle LastRect { get { return Rectangle.FromLTRB(RL, RT, RR, RB); } }
        public void SetLastRect(Rectangle r) { RL = r.Left; RT = r.Top; RR = r.Right; RB = r.Bottom; }
    }

    public class AppConfig
    {
        public string HotkeyNote { get; set; }
        public string HotkeyOverview { get; set; }
        public int PollMs { get; set; }
        public int ScanMs { get; set; }
        public int AutosaveMs { get; set; }
        public double Opacity { get; set; }

        public AppConfig()
        {
            HotkeyNote = "Ctrl+Alt+N";
            HotkeyOverview = "Ctrl+Alt+M";
            PollMs = 120; ScanMs = 2000; AutosaveMs = 700; Opacity = 0.97;
        }
    }

    // ================= 存储 =================
    public static class Store
    {
        public static string DataDir;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static void Init()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowNotes");
            // 安装版(安装器会在 exe 旁放 .installed 标记):数据固定存 %AppData%,
            // 这样卸载能干净清理安装目录,也不要求安装目录可写。
            if (File.Exists(Path.Combine(exeDir, ".installed")))
            {
                try { Directory.CreateDirectory(appData); DataDir = appData; return; }
                catch { }
            }
            // 便携版:便签存在 exe 旁边;不可写时回退到 %AppData%
            string dir = Path.Combine(exeDir, "data");
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                DataDir = dir;
            }
            catch
            {
                DataDir = appData;
                Directory.CreateDirectory(DataDir);
            }
        }

        public static List<NoteData> LoadAll()
        {
            List<NoteData> list = new List<NoteData>();
            foreach (string f in Directory.GetFiles(DataDir, "note_*.json"))
            {
                try
                {
                    NoteData d = Json.Deserialize<NoteData>(File.ReadAllText(f, Encoding.UTF8));
                    if (d != null && !string.IsNullOrEmpty(d.Id)) list.Add(d);
                }
                catch
                {
                    try { File.Move(f, f + ".bad"); } catch { }
                }
            }
            return list;
        }

        public static void Save(NoteData d)
        {
            try
            {
                d.UpdatedUtc = DateTime.UtcNow.ToString("o");
                string path = Path.Combine(DataDir, "note_" + d.Id + ".json");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(d), Encoding.UTF8);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            catch (Exception ex) { Log("Save failed: " + ex.Message); }
        }

        public static void Delete(string id)
        {
            try { File.Delete(Path.Combine(DataDir, "note_" + id + ".json")); } catch { }
        }

        public static AppConfig LoadConfig()
        {
            string path = Path.Combine(DataDir, "config.json");
            try
            {
                if (File.Exists(path))
                {
                    AppConfig c = Json.Deserialize<AppConfig>(File.ReadAllText(path, Encoding.UTF8));
                    if (c != null)
                    {
                        if (c.PollMs < 30) c.PollMs = 30;
                        if (c.ScanMs < 500) c.ScanMs = 500;
                        if (c.AutosaveMs < 200) c.AutosaveMs = 200;
                        if (c.Opacity < 0.3 || c.Opacity > 1.0) c.Opacity = 0.97;
                        return c;
                    }
                }
            }
            catch { }
            AppConfig def = new AppConfig();
            try { File.WriteAllText(path, Json.Serialize(def), Encoding.UTF8); } catch { }
            return def;
        }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(Path.Combine(DataDir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    // ================= 工具 =================
    public class WinInfo
    {
        public IntPtr Hwnd;
        public int Pid;
        public string Cls;
        public string Title;
        public Rectangle Rect;
        public bool Iconic;
        public bool Cloaked;
    }

    public static class Util
    {
        public static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW",
            "NotifyIconOverflowWindow", "tooltips_class32", "Xaml_WindowedPopupClass",
            "MSCTFIME UI", "IME", "ForegroundStaging", "MultitaskingViewFrame"
        };

        public static string WindowText(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(512);
            Native.GetWindowText(h, sb, 512);
            return sb.ToString();
        }

        public static string ClassName(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            Native.GetClassName(h, sb, 256);
            return sb.ToString();
        }

        public static bool IsCloaked(IntPtr h)
        {
            try
            {
                int v;
                if (Native.DwmGetWindowAttribute(h, 14, out v, 4) != 0) return false;
                return v != 0;
            }
            catch { return false; }
        }

        public static Rectangle VisualRect(IntPtr h)
        {
            try
            {
                RECT er;
                if (Native.DwmGetWindowAttributeRect(h, 9, out er, Marshal.SizeOf(typeof(RECT))) == 0 && er.Right > er.Left)
                    return er.ToRectangle();
            }
            catch { }
            RECT r;
            Native.GetWindowRect(h, out r);
            return r.ToRectangle();
        }

        public static string ExeName(int pid)
        {
            try { return Process.GetProcessById(pid).ProcessName; }
            catch { return "?"; }
        }

        public static int DpiFor(IntPtr h)
        {
            try { int d = Native.GetDpiForWindow(h); return d > 0 ? d : 96; }
            catch { return 96; }
        }

        // 去掉标题开头的旋转指示符/装饰符号,便于跨会话匹配(Claude Code 的标题带动画前缀)
        public static string NormalizeTitle(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = t.Trim();
            const string junk = "✳✶✻✽·⏺•*∙◐◓◑◒|/-\\ ";
            int i = 0;
            while (i < t.Length && junk.IndexOf(t[i]) >= 0) i++;
            return t.Substring(i).Trim();
        }

        public static string FirstLine(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "(空)";
            s = s.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ").Trim();
            if (s.Length > max) s = s.Substring(0, max) + "…";
            return s.Length == 0 ? "(空)" : s;
        }

        public static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        // WinForms TextBox 只把 \r\n 当换行;外部来源(CLI 参数、手改的 json)常是 \n
        public static string ToCrlf(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static bool TryParseHotkey(string s, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            string[] parts = s.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                string pu = p.ToUpperInvariant();
                if (pu == "CTRL" || pu == "CONTROL") mods |= 0x2;
                else if (pu == "ALT") mods |= 0x1;
                else if (pu == "SHIFT") mods |= 0x4;
                else if (pu == "WIN") mods |= 0x8;
                else if (pu.Length == 1 && ((pu[0] >= 'A' && pu[0] <= 'Z') || (pu[0] >= '0' && pu[0] <= '9'))) vk = pu[0];
                else if (pu.Length >= 2 && pu[0] == 'F')
                {
                    int fn;
                    if (int.TryParse(pu.Substring(1), out fn) && fn >= 1 && fn <= 12) vk = (uint)(0x6F + fn);
                    else return false;
                }
                else if (pu == "SPACE") vk = 0x20;
                else return false;
            }
            if (vk == 0) return false;
            mods |= 0x4000; // MOD_NOREPEAT
            return true;
        }
    }

    // ================= 进程间消息 =================
    public static class CopyData
    {
        public const int MagicRequest = 0x574E;  // "WN"
        public const int MagicReply = 0x574F;

        public static bool Send(IntPtr hwnd, int magic, string payload)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(payload ?? "");
            IntPtr mem = Marshal.AllocHGlobal(bytes.Length > 0 ? bytes.Length : 2);
            try
            {
                if (bytes.Length > 0) Marshal.Copy(bytes, 0, mem, bytes.Length);
                COPYDATASTRUCT cds;
                cds.dwData = (IntPtr)magic;
                cds.cbData = bytes.Length;
                cds.lpData = mem;
                IntPtr res = Native.SendMessage(hwnd, (uint)Native.WM_COPYDATA, IntPtr.Zero, ref cds);
                return res != IntPtr.Zero;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
    }

    // ================= Markdown 渲染(轻量、零依赖,覆盖便签常用语法) =================
    public class LinkRange
    {
        public int Start;
        public int Length;
        public string Url;
    }

    public static class Md
    {
        static readonly char[] SpecialChars = { '[', '`', '*' };

        public static List<LinkRange> Render(RichTextBox rtb, string src, Font baseFont, Color fg, Color bodyBg)
        {
            List<LinkRange> links = new List<LinkRange>();
            List<Font> fonts = new List<Font>();
            Font bold = Mk(fonts, baseFont, FontStyle.Bold, baseFont.Size);
            Font italic = Mk(fonts, baseFont, FontStyle.Italic, baseFont.Size);
            Font underline = Mk(fonts, baseFont, FontStyle.Underline, baseFont.Size);
            Font h1 = Mk(fonts, baseFont, FontStyle.Bold, baseFont.Size * 1.45f);
            Font h2 = Mk(fonts, baseFont, FontStyle.Bold, baseFont.Size * 1.25f);
            Font h3 = Mk(fonts, baseFont, FontStyle.Bold, baseFont.Size * 1.1f);
            Font code = new Font("Consolas", baseFont.Size * 0.95f, FontStyle.Regular, baseFont.Unit);
            fonts.Add(code);

            Color codeBg = Util.Mix(bodyBg, fg, 0.10);
            Color dim = Util.Mix(fg, bodyBg, 0.4);
            int lum = (bodyBg.R * 299 + bodyBg.G * 587 + bodyBg.B * 114) / 1000;
            Color linkFg = lum < 128 ? Color.FromArgb(130, 190, 255) : Color.FromArgb(18, 90, 190);

            bool ro = rtb.ReadOnly;
            rtb.ReadOnly = false;
            rtb.SuspendLayout();
            rtb.Clear();

            bool inCode = false;
            string[] lines = (src ?? "").Replace("\r\n", "\n").Split('\n');
            for (int li = 0; li < lines.Length; li++)
            {
                string line = lines[li];
                string trimmed = line.Trim();
                if (trimmed.StartsWith("```")) { inCode = !inCode; continue; }
                if (inCode) { Append(rtb, line + "\n", code, fg, codeBg); continue; }
                if (trimmed.Length == 0) { Append(rtb, "\n", baseFont, fg, bodyBg); continue; }

                if (line.StartsWith("### ")) { Append(rtb, line.Substring(4) + "\n", h3, fg, bodyBg); continue; }
                if (line.StartsWith("## ")) { Append(rtb, line.Substring(3) + "\n", h2, fg, bodyBg); continue; }
                if (line.StartsWith("# ")) { Append(rtb, line.Substring(2) + "\n", h1, fg, bodyBg); continue; }

                bool hr = trimmed.Length >= 3;
                if (hr) { for (int k = 0; k < trimmed.Length; k++) { if (trimmed[k] != '-') { hr = false; break; } } }
                if (hr) { Append(rtb, "────────────────\n", baseFont, dim, bodyBg); continue; }

                if (trimmed.StartsWith("> "))
                {
                    Append(rtb, "▏ ", baseFont, dim, bodyBg);
                    Inline(rtb, links, trimmed.Substring(2), baseFont, bold, italic, underline, code, dim, codeBg, linkFg, bodyBg);
                    Append(rtb, "\n", baseFont, fg, bodyBg);
                    continue;
                }

                int indent = line.Length - line.TrimStart(' ').Length;
                string body = line.TrimStart(' ');
                string pad = new string(' ', indent);
                if (body.StartsWith("- ") || body.StartsWith("* ") || body.StartsWith("+ "))
                {
                    Append(rtb, pad + "• ", baseFont, fg, bodyBg);
                    Inline(rtb, links, body.Substring(2), baseFont, bold, italic, underline, code, fg, codeBg, linkFg, bodyBg);
                    Append(rtb, "\n", baseFont, fg, bodyBg);
                    continue;
                }
                bool num = false;
                int dot = body.IndexOf(". ", StringComparison.Ordinal);
                if (dot > 0 && dot <= 3)
                {
                    num = true;
                    for (int k = 0; k < dot; k++) { if (!char.IsDigit(body[k])) { num = false; break; } }
                }
                if (num)
                {
                    Append(rtb, pad + body.Substring(0, dot + 2), baseFont, fg, bodyBg);
                    Inline(rtb, links, body.Substring(dot + 2), baseFont, bold, italic, underline, code, fg, codeBg, linkFg, bodyBg);
                    Append(rtb, "\n", baseFont, fg, bodyBg);
                    continue;
                }

                Inline(rtb, links, line, baseFont, bold, italic, underline, code, fg, codeBg, linkFg, bodyBg);
                Append(rtb, "\n", baseFont, fg, bodyBg);
            }

            rtb.SelectionStart = 0;
            rtb.SelectionLength = 0;
            rtb.ResumeLayout();
            rtb.ReadOnly = ro;
            for (int i = 0; i < fonts.Count; i++) fonts[i].Dispose();
            return links;
        }

        static Font Mk(List<Font> bag, Font baseFont, FontStyle style, float size)
        {
            Font f = new Font(baseFont.FontFamily, size, style, baseFont.Unit);
            bag.Add(f);
            return f;
        }

        static void Append(RichTextBox rtb, string text, Font f, Color c, Color back)
        {
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionFont = f;
            rtb.SelectionColor = c;
            rtb.SelectionBackColor = back;
            rtb.AppendText(text);
        }

        static void Inline(RichTextBox rtb, List<LinkRange> links, string s, Font baseFont, Font bold, Font italic, Font underline, Font code, Color fg, Color codeBg, Color linkFg, Color bodyBg)
        {
            int i = 0;
            while (i < s.Length)
            {
                char ch = s[i];
                if (ch == '[')
                {
                    int ct = s.IndexOf(']', i + 1);
                    if (ct > 0 && ct + 1 < s.Length && s[ct + 1] == '(')
                    {
                        int cp = s.IndexOf(')', ct + 2);
                        if (cp > 0)
                        {
                            string label = s.Substring(i + 1, ct - i - 1);
                            LinkRange lr = new LinkRange();
                            lr.Start = rtb.TextLength;
                            lr.Length = label.Length;
                            lr.Url = s.Substring(ct + 2, cp - ct - 2);
                            links.Add(lr);
                            Append(rtb, label, underline, linkFg, bodyBg);
                            i = cp + 1;
                            continue;
                        }
                    }
                }
                if (ch == '`')
                {
                    int c = s.IndexOf('`', i + 1);
                    if (c > 0)
                    {
                        Append(rtb, s.Substring(i + 1, c - i - 1), code, fg, codeBg);
                        i = c + 1;
                        continue;
                    }
                }
                if (ch == '*' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int c = s.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (c > 0)
                    {
                        Append(rtb, s.Substring(i + 2, c - i - 2), bold, fg, bodyBg);
                        i = c + 2;
                        continue;
                    }
                }
                if (ch == '*')
                {
                    int c = s.IndexOf('*', i + 1);
                    if (c > 0)
                    {
                        Append(rtb, s.Substring(i + 1, c - i - 1), italic, fg, bodyBg);
                        i = c + 1;
                        continue;
                    }
                }
                int j = s.IndexOfAny(SpecialChars, i + 1);
                string run = j < 0 ? s.Substring(i) : s.Substring(i, j - i);
                Append(rtb, run, baseFont, fg, bodyBg);
                i = j < 0 ? s.Length : j;
            }
        }
    }

    // ================= 便签窗口 =================
    public class NoteForm : Form
    {
        public NoteData Data;
        public IntPtr Target = IntPtr.Zero;
        public uint TargetPid;
        public bool Dismissed;               // 本次会话内被 ✕ 关闭(内容保留)
        public IntPtr HookLoc = IntPtr.Zero;
        public IntPtr HookMin = IntPtr.Zero;
        public Rectangle LastTargetRect;
        public string LastTitleCache = "";

        readonly Manager _mgr;
        TextBox _box;
        RichTextBox _view;
        List<LinkRange> _links;
        Panel _header;
        Label _lblTitle, _btnClose, _btnCollapse, _btnMode, _btnMd, _btnCopy, _btnMenu;
        System.Windows.Forms.Timer _saveTimer, _flashTimer;
        ToolTip _tip;
        ContextMenuStrip _menu;
        ToolStripMenuItem _miModeSmart, _miModeAlways, _miModeFg, _miCollapse;
        bool _dirty, _collapsed, _loadingText;
        float _scale = 1f;
        int _headerH;
        Pen _borderPen;
        Point _lastApplied = new Point(int.MinValue, int.MinValue);
        string _flashBackup;

        // body, header, text
        static readonly Color[][] Palettes = new Color[][]
        {
            new Color[] { ColorTranslator.FromHtml("#FDF6B2"), ColorTranslator.FromHtml("#F0E289"), ColorTranslator.FromHtml("#4A3D10") },
            new Color[] { ColorTranslator.FromHtml("#DCF5CE"), ColorTranslator.FromHtml("#C4E8B2"), ColorTranslator.FromHtml("#2F4A20") },
            new Color[] { ColorTranslator.FromHtml("#D8ECFB"), ColorTranslator.FromHtml("#BEDCF2"), ColorTranslator.FromHtml("#1D3A52") },
            new Color[] { ColorTranslator.FromHtml("#FBE0EB"), ColorTranslator.FromHtml("#F2C6D8"), ColorTranslator.FromHtml("#52243A") },
            new Color[] { ColorTranslator.FromHtml("#2B2B31"), ColorTranslator.FromHtml("#222227"), ColorTranslator.FromHtml("#E6E6EA") },
        };
        static readonly string[] PaletteNames = { "黄", "绿", "蓝", "粉", "深色" };
        static readonly string[] ModeNames = { "智", "常", "前" };
        static readonly string[] ModeTips =
        {
            "智能显示:目标窗口该区域被其他窗口挡住时自动隐藏(点击切换)",
            "总是显示:目标窗口未最小化就一直显示(点击切换)",
            "仅前台:只有目标窗口在前台时显示(点击切换)"
        };

        public NoteForm(Manager mgr, NoteData data, float scale)
        {
            _mgr = mgr;
            Data = data;
            _scale = scale <= 0 ? 1f : scale;

            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            // 置顶通过 CreateParams 的 WS_EX_TOPMOST 实现,不用 TopMost 属性
            // (WinForms 的 TopMost 在显示时会激活窗口、抢走焦点)
            Text = "WN#0";
            _headerH = S(30);
            MinimumSize = new Size(S(210), _headerH);
            int w = Math.Max(Data.W, S(170));
            int h = Math.Max(Data.H, _headerH + S(40));
            Size = new Size(w, h);
            Location = new Point(-32000, -32000);
            try { Opacity = mgr.Cfg.Opacity; } catch { }

            _tip = new ToolTip();

            _header = new Panel();
            _header.Height = _headerH;
            _header.Dock = DockStyle.Top;
            _header.MouseDown += HeaderMouseDown;
            Controls.Add(_header);

            _lblTitle = new Label();
            _lblTitle.AutoEllipsis = true;
            _lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblTitle.Font = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _lblTitle.MouseDown += HeaderMouseDown;
            _header.Controls.Add(_lblTitle);

            _btnClose = MakeButton("✕", "隐藏便签(内容保留,可用热键或托盘再次呼出)");
            _btnClose.Click += delegate { Dismissed = true; SaveIfDirty(); Hide(); };
            _btnCollapse = MakeButton("▾", "折叠/展开(双击标题栏同效)");
            _btnCollapse.Click += delegate { ToggleCollapse(); };
            _btnMode = MakeButton(ModeNames[Data.Mode], ModeTips[Data.Mode]);
            _btnMode.Click += delegate { SetMode((Data.Mode + 1) % 3); };
            _btnMd = MakeButton("MD", "渲染 Markdown 预览(双击预览区可回到编辑)");
            _btnMd.Click += delegate { SetMdView(!Data.MdView, true); };
            _btnCopy = MakeButton("⧉", "复制全部内容到剪贴板");
            _btnCopy.Click += delegate { CopyAll(); };
            _btnMenu = MakeButton("≡", "菜单(颜色/模式/删除等)");
            _btnMenu.Click += delegate { _menu.Show(_btnMenu, new Point(0, _btnMenu.Height)); };
            _header.Resize += delegate { LayoutHeader(); };

            _box = new TextBox();
            _box.Multiline = true;
            _box.AcceptsReturn = true;
            _box.AcceptsTab = true;
            _box.BorderStyle = BorderStyle.None;
            _box.WordWrap = true;
            _box.ScrollBars = ScrollBars.None;
            _box.Font = new Font("Microsoft YaHei UI", 15f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _loadingText = true;
            _box.Text = Util.ToCrlf(Data.Text);
            _loadingText = false;
            _box.TextChanged += delegate { if (!_loadingText) { _dirty = true; _saveTimer.Stop(); _saveTimer.Start(); } };
            _box.LostFocus += delegate { SaveIfDirty(); };
            _box.KeyDown += BodyKeyDown;
            Controls.Add(_box);

            _view = new RichTextBox();
            _view.ReadOnly = true;
            _view.BorderStyle = BorderStyle.None;
            _view.DetectUrls = true;
            _view.ScrollBars = RichTextBoxScrollBars.Vertical;
            _view.Font = _box.Font;
            _view.Visible = false;
            _view.TabStop = false;
            _view.LinkClicked += delegate(object s, LinkClickedEventArgs e) { try { Process.Start(e.LinkText); } catch { } };
            _view.MouseUp += ViewMouseUp;
            _view.DoubleClick += delegate { SetMdView(false, true); _box.Focus(); };
            _view.KeyDown += BodyKeyDown;
            Controls.Add(_view);

            _saveTimer = new System.Windows.Forms.Timer();
            _saveTimer.Interval = mgr.Cfg.AutosaveMs;
            _saveTimer.Tick += delegate { _saveTimer.Stop(); SaveIfDirty(); };

            _flashTimer = new System.Windows.Forms.Timer();
            _flashTimer.Interval = 900;
            _flashTimer.Tick += delegate
            {
                _flashTimer.Stop();
                if (_flashBackup != null) { _lblTitle.Text = _flashBackup; _flashBackup = null; }
            };

            BuildMenu();
            ApplyColor(Data.ColorIndex);
            UpdateHeaderTitle(Data.LastTitle);

            if (Data.MdView) SetMdView(true, false);
            if (Data.Collapsed) SetCollapsed(true, false);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80;        // WS_EX_TOOLWINDOW: 不进 Alt-Tab
                cp.ExStyle |= 0x8;         // WS_EX_TOPMOST: 永远置顶
                cp.ClassStyle |= 0x20000;  // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; Native.DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } // Win11 圆角
        }

        int S(int v) { return (int)Math.Round(v * _scale); }

        Label MakeButton(string text, string tip)
        {
            Label b = new Label();
            b.Text = text;
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Font = new Font("Segoe UI", 13f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            b.Cursor = Cursors.Hand;
            b.MouseEnter += delegate { b.BackColor = Util.Mix(_header.BackColor, ForeColor, 0.18); };
            b.MouseLeave += delegate { b.BackColor = Color.Transparent; };
            _tip.SetToolTip(b, tip);
            _header.Controls.Add(b);
            return b;
        }

        void LayoutHeader()
        {
            int bw = S(26);
            int x = _header.Width - S(4);
            Label[] order = { _btnClose, _btnCollapse, _btnMode, _btnMd, _btnCopy, _btnMenu };
            for (int i = 0; i < order.Length; i++)
            {
                x -= bw;
                order[i].SetBounds(x, S(2), bw, _headerH - S(4));
            }
            _lblTitle.SetBounds(S(8), 0, Math.Max(10, x - S(12)), _headerH);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_box != null && !_collapsed)
            {
                _box.SetBounds(S(9), _headerH + S(5), ClientSize.Width - S(18), ClientSize.Height - _headerH - S(12));
                if (_view != null) _view.SetBounds(S(9), _headerH + S(5), ClientSize.Width - S(18), ClientSize.Height - _headerH - S(12));
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_borderPen != null)
                e.Graphics.DrawRectangle(_borderPen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        void BodyKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                TextBoxBase tb = sender as TextBoxBase;
                if (tb != null) tb.SelectAll();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                SaveIfDirty();
                if (Target != IntPtr.Zero && Native.IsWindow(Target)) Native.SetForegroundWindow(Target);
                e.SuppressKeyPress = true;
            }
        }

        void ViewMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _links == null) return;
            int idx = _view.GetCharIndexFromPosition(e.Location);
            for (int i = 0; i < _links.Count; i++)
            {
                LinkRange lr = _links[i];
                if (idx >= lr.Start && idx < lr.Start + lr.Length)
                {
                    try { Process.Start(lr.Url); } catch { }
                    break;
                }
            }
        }

        public void SetMdView(bool on, bool persist)
        {
            Data.MdView = on;
            _btnMd.Text = on ? "✎" : "MD";
            _tip.SetToolTip(_btnMd, on ? "返回编辑模式(或双击预览区)" : "渲染 Markdown 预览(双击预览区可回到编辑)");
            if (!_collapsed)
            {
                if (on)
                {
                    RenderView();
                    _view.Visible = true;
                    _box.Visible = false;
                }
                else
                {
                    _box.Visible = true;
                    _view.Visible = false;
                }
            }
            if (persist) Store.Save(SyncText());
        }

        void RenderView()
        {
            Color body = Palettes[Data.ColorIndex][0];
            Color text = Palettes[Data.ColorIndex][2];
            _links = Md.Render(_view, _box.Text, _box.Font, text, body);
        }

        void HeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (e.Clicks == 2) { ToggleCollapse(); return; }
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)2, IntPtr.Zero); // HTCAPTION
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST && !_collapsed)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) // HTCLIENT
                {
                    int sx = unchecked((short)(long)m.LParam);
                    int sy = unchecked((short)((long)m.LParam >> 16));
                    Point p = PointToClient(new Point(sx, sy));
                    int margin = S(6);
                    bool l = p.X < margin, r = p.X > ClientSize.Width - margin;
                    bool t = p.Y < margin, b = p.Y > ClientSize.Height - margin;
                    int ht = 0;
                    if (t && l) ht = 13; else if (t && r) ht = 14;
                    else if (b && l) ht = 16; else if (b && r) ht = 17;
                    else if (l) ht = 10; else if (r) ht = 11;
                    else if (t) ht = 12; else if (b) ht = 15;
                    if (ht != 0) { m.Result = (IntPtr)ht; return; }
                }
                return;
            }
            if (m.Msg == Native.WM_EXITSIZEMOVE)
            {
                OnUserMovedOrResized();
            }
            base.WndProc(ref m);
        }

        void OnUserMovedOrResized()
        {
            if (Target != IntPtr.Zero && Native.IsWindow(Target))
            {
                Rectangle tr = Util.VisualRect(Target);
                Data.AnchorDx = Left - tr.Right;
                Data.AnchorDy = Top - tr.Top;
            }
            if (!_collapsed)
            {
                Data.W = Width; Data.H = Height; Data.ExpandedH = Height;
            }
            _lastApplied = new Point(Left, Top);
            Store.Save(SyncText());
        }

        void BuildMenu()
        {
            _menu = new ContextMenuStrip();
            _miModeSmart = new ToolStripMenuItem("智能显示(被遮挡时隐藏)", null, delegate { SetMode(0); });
            _miModeAlways = new ToolStripMenuItem("总是显示", null, delegate { SetMode(1); });
            _miModeFg = new ToolStripMenuItem("仅目标窗口在前台时显示", null, delegate { SetMode(2); });
            _menu.Items.Add(_miModeSmart);
            _menu.Items.Add(_miModeAlways);
            _menu.Items.Add(_miModeFg);
            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem colors = new ToolStripMenuItem("颜色");
            for (int i = 0; i < Palettes.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem mi = new ToolStripMenuItem(PaletteNames[i], null, delegate { ApplyColor(idx); Store.Save(SyncText()); });
                Bitmap bmp = new Bitmap(16, 16);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.FillRectangle(new SolidBrush(Palettes[i][0]), 0, 0, 16, 16);
                    g.DrawRectangle(Pens.Gray, 0, 0, 15, 15);
                }
                mi.Image = bmp;
                colors.DropDownItems.Add(mi);
            }
            _menu.Items.Add(colors);

            _miCollapse = new ToolStripMenuItem("折叠", null, delegate { ToggleCollapse(); });
            _menu.Items.Add(_miCollapse);
            _menu.Items.Add(new ToolStripMenuItem("复制全部内容", null, delegate { CopyAll(); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("解除附着(内容保留)", null, delegate { _mgr.DetachNote(this, true); }));
            _menu.Items.Add(new ToolStripMenuItem("删除便签…", null, delegate { _mgr.DeleteNote(this); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("打开数据文件夹", null, delegate { _mgr.OpenDataFolder(); }));
            _header.ContextMenuStrip = _menu;
            _lblTitle.ContextMenuStrip = _menu;
            _view.ContextMenuStrip = _menu;
            UpdateMenuChecks();
        }

        void UpdateMenuChecks()
        {
            _miModeSmart.Checked = Data.Mode == 0;
            _miModeAlways.Checked = Data.Mode == 1;
            _miModeFg.Checked = Data.Mode == 2;
            _miCollapse.Text = _collapsed ? "展开" : "折叠";
        }

        public void SetMode(int mode)
        {
            Data.Mode = mode;
            _btnMode.Text = ModeNames[mode];
            _tip.SetToolTip(_btnMode, ModeTips[mode]);
            UpdateMenuChecks();
            Store.Save(SyncText());
            _mgr.RequestUpdate(this);
        }

        void ApplyColor(int idx)
        {
            if (idx < 0 || idx >= Palettes.Length) idx = 0;
            Data.ColorIndex = idx;
            Color body = Palettes[idx][0], hdr = Palettes[idx][1], text = Palettes[idx][2];
            BackColor = body;
            ForeColor = text;
            _header.BackColor = hdr;
            _lblTitle.ForeColor = Util.Mix(text, body, 0.25);
            _box.BackColor = body;
            _box.ForeColor = text;
            _view.BackColor = body;
            _view.ForeColor = text;
            Label[] btns = { _btnClose, _btnCollapse, _btnMode, _btnMd, _btnCopy, _btnMenu };
            for (int i = 0; i < btns.Length; i++) { btns[i].ForeColor = text; btns[i].BackColor = Color.Transparent; }
            if (_borderPen != null) _borderPen.Dispose();
            _borderPen = new Pen(Util.Mix(hdr, Color.Black, 0.25));
            if (Data.MdView && !_collapsed && _view.Visible) RenderView();
            Invalidate();
        }

        void ToggleCollapse() { SetCollapsed(!_collapsed, true); }

        void SetCollapsed(bool collapsed, bool persist)
        {
            _collapsed = collapsed;
            Data.Collapsed = collapsed;
            if (collapsed)
            {
                if (Height > _headerH + S(20)) Data.ExpandedH = Height;
                _box.Visible = false;
                _view.Visible = false;
                Height = _headerH;
                _btnCollapse.Text = "▸";
            }
            else
            {
                if (Data.MdView) { RenderView(); _view.Visible = true; }
                else _box.Visible = true;
                Height = Math.Max(Data.ExpandedH, _headerH + S(60));
                _btnCollapse.Text = "▾";
                OnResize(EventArgs.Empty);
            }
            UpdateMenuChecks();
            if (persist) Store.Save(SyncText());
        }

        void CopyAll()
        {
            try
            {
                if (_box.TextLength > 0)
                {
                    Clipboard.SetText(_box.Text);
                    Flash("✓ 已复制");
                }
                else Flash("(内容为空)");
            }
            catch { Flash("复制失败"); }
        }

        void Flash(string msg)
        {
            if (_flashBackup == null) _flashBackup = _lblTitle.Text;
            _lblTitle.Text = msg;
            _flashTimer.Stop();
            _flashTimer.Start();
        }

        public void UpdateHeaderTitle(string title)
        {
            LastTitleCache = title ?? "";
            string disp;
            if (Target == IntPtr.Zero)
                disp = "[未附着] " + Util.Truncate(Util.NormalizeTitle(Data.LastTitle), 30);
            else
                disp = Data.Exe + " · " + Util.Truncate(Util.NormalizeTitle(title), 34);
            if (_flashBackup != null) _flashBackup = disp;
            else _lblTitle.Text = disp;
            _tip.SetToolTip(_lblTitle, title ?? "");
        }

        public NoteData SyncText()
        {
            Data.Text = _box.Text;
            return Data;
        }

        public void SaveIfDirty()
        {
            if (_dirty)
            {
                _dirty = false;
                Store.Save(SyncText());
            }
        }

        public void SaveNow()
        {
            _dirty = false;
            Store.Save(SyncText());
        }

        public void SetTextAndSave(string text)
        {
            _loadingText = true;
            _box.Text = Util.ToCrlf(text);
            _loadingText = false;
            SaveNow();
            if (Data.MdView && !_collapsed) RenderView();
        }

        public string GetText() { return _box.Text; }

        public void RepositionTo(Rectangle tr)
        {
            int x = tr.Right + Data.AnchorDx;
            int y = tr.Top + Data.AnchorDy;
            Rectangle vs = SystemInformation.VirtualScreen;
            if (x > vs.Right - S(60)) x = vs.Right - S(60);
            if (x + Width < vs.Left + S(60)) x = vs.Left + S(60) - Width;
            if (y < vs.Top) y = vs.Top;
            if (y > vs.Bottom - S(40)) y = vs.Bottom - S(40);
            if (x == _lastApplied.X && y == _lastApplied.Y && x == Left && y == Top) return;
            _lastApplied = new Point(x, y);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void EnsureVisibleNoActivate()
        {
            // 必须走 WinForms 的 Visible(而非裸 SetWindowPos):
            // 1) 保持 WinForms 缓存的可见状态准确,Hide() 才会生效
            // 2) 首次显示时创建子控件句柄
            // ShowWithoutActivation=true 保证不抢焦点
            if (!Visible) Visible = true;
        }

        public void FocusForEdit()
        {
            Dismissed = false;
            if (_collapsed) SetCollapsed(false, false);
            if (Data.MdView) SetMdView(false, true);
            if (!Visible) Visible = true;
            Activate();
            _box.Focus();
            _box.SelectionStart = _box.TextLength;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveIfDirty();
            base.OnFormClosing(e);
        }
    }

    // ================= 便签总览 =================
    public class OverviewForm : Form
    {
        readonly Manager _mgr;
        ListView _lv;

        public OverviewForm(Manager mgr)
        {
            _mgr = mgr;
            Text = "便签总览 — WindowNotes";
            Size = new Size(680, 420);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _lv = new ListView();
            _lv.Dock = DockStyle.Fill;
            _lv.View = View.Details;
            _lv.FullRowSelect = true;
            _lv.HideSelection = false;
            _lv.Font = new Font("Microsoft YaHei UI", 9.5f);
            _lv.Columns.Add("目标窗口", 260);
            _lv.Columns.Add("便签内容", 280);
            _lv.Columns.Add("状态", 80);
            _lv.DoubleClick += delegate { ActivateSelected(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("切换到该窗口 / 重新附着", null, delegate { ActivateSelected(); }));
            menu.Items.Add(new ToolStripMenuItem("编辑便签", null, delegate
            {
                NoteForm n = Selected();
                if (n != null) n.FocusForEdit();
            }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("删除便签…", null, delegate
            {
                NoteForm n = Selected();
                if (n != null && _mgr.DeleteNote(n)) Refresh2();
            }));
            _lv.ContextMenuStrip = menu;

            Controls.Add(_lv);

            Label hint = new Label();
            hint.Dock = DockStyle.Bottom;
            hint.Height = 26;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.Text = "  双击:切换到该窗口(未附着的便签则开始重新附着)。右键更多操作。Esc 关闭。";
            hint.ForeColor = Color.Gray;
            Controls.Add(hint);
        }

        NoteForm Selected()
        {
            if (_lv.SelectedItems.Count == 0) return null;
            return _lv.SelectedItems[0].Tag as NoteForm;
        }

        void ActivateSelected()
        {
            NoteForm n = Selected();
            if (n == null) return;
            if (n.Target != IntPtr.Zero && Native.IsWindow(n.Target))
            {
                Native.SetForegroundWindow(n.Target);
                Close();
            }
            else
            {
                Close();
                _mgr.StartPickTarget(n);
            }
        }

        public void Refresh2()
        {
            _lv.BeginUpdate();
            _lv.Items.Clear();
            foreach (NoteForm n in _mgr.AllNotes().OrderByDescending(x => x.Target != IntPtr.Zero))
            {
                bool attached = n.Target != IntPtr.Zero && Native.IsWindow(n.Target);
                string title = attached
                    ? n.Data.Exe + " · " + Util.NormalizeTitle(Util.WindowText(n.Target))
                    : n.Data.Exe + " · " + Util.NormalizeTitle(n.Data.LastTitle);
                ListViewItem it = new ListViewItem(Util.Truncate(title, 60));
                it.SubItems.Add(Util.FirstLine(n.GetText(), 60));
                it.SubItems.Add(attached ? "已附着" : "未附着");
                if (!attached) it.ForeColor = Color.Gray;
                it.Tag = n;
                _lv.Items.Add(it);
            }
            _lv.EndUpdate();
        }
    }

    // ================= 重新附着倒计时 =================
    public class CountdownForm : Form
    {
        public CountdownForm(string noteHint)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(430, 84);
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = ColorTranslator.FromHtml("#2B2B31");
            Lbl = new Label();
            Lbl.Dock = DockStyle.Fill;
            Lbl.TextAlign = ContentAlignment.MiddleCenter;
            Lbl.ForeColor = Color.White;
            Lbl.Font = new Font("Microsoft YaHei UI", 11f);
            Controls.Add(Lbl);
            Hint = noteHint;
        }
        public readonly Label Lbl;
        public readonly string Hint;
        protected override bool ShowWithoutActivation { get { return true; } }
    }

    // ================= 主管理器(隐藏窗口 + 托盘) =================
    public class Manager : Form
    {
        public const string MainWindowTitle = "WindowNotesMainWindow_9F2E";
        public AppConfig Cfg;

        readonly List<NoteForm> _notes = new List<NoteForm>();
        NotifyIcon _tray;
        ContextMenuStrip _trayMenu;
        System.Windows.Forms.Timer _poll, _scan;
        Native.WinEventDelegate _winEventProc;
        OverviewForm _overview;
        EventWaitHandle _showSignal;
        RegisteredWaitHandle _regWait;
        readonly int _ourPid = Process.GetCurrentProcess().Id;
        bool _hotkeyNoteOk, _hotkeyOverviewOk;
        bool _exiting;

        public Manager()
        {
            Cfg = Store.LoadConfig();
            _winEventProc = new Native.WinEventDelegate(OnWinEvent);

            Text = "WindowNotes_initializing";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            Opacity = 0;

            IntPtr forceHandle = Handle; // 强制创建句柄

            RegisterHotkeys();
            BuildTray();
            LoadNotes();
            SetupSingleInstanceSignal();

            _poll = new System.Windows.Forms.Timer();
            _poll.Interval = Cfg.PollMs;
            _poll.Tick += delegate { PollTick(); };
            _poll.Start();

            _scan = new System.Windows.Forms.Timer();
            _scan.Interval = Cfg.ScanMs;
            _scan.Tick += delegate { ScanTick(); };
            _scan.Start();

            ScanTick(); // 启动即尝试恢复附着

            Text = MainWindowTitle; // 初始化完成后才可被 FindWindow 找到(供 --cmd 使用)
        }

        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(false); // 永不可见
        }

        public IEnumerable<NoteForm> AllNotes() { return _notes.ToList(); }

        // ---------- 托盘 ----------
        void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };
            RebuildTrayMenu();

            _tray = new NotifyIcon();
            _tray.Icon = BuildTrayIcon();
            _tray.Text = "窗口便签 WindowNotes";
            _tray.Visible = true;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { ToggleOverview(); };

            if (_notes.Count == 0)
                Balloon("已启动。按 " + Cfg.HotkeyNote + " 给当前窗口贴便签;" + Cfg.HotkeyOverview + " 打开便签总览。");
            if (!_hotkeyNoteOk)
                Balloon("热键 " + Cfg.HotkeyNote + " 注册失败(可能被其他程序占用),请在 data\\config.json 里改 HotkeyNote 后重启。");
        }

        Icon BuildTrayIcon()
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(ColorTranslator.FromHtml("#F5D543")))
                    g.FillRectangle(b, 1, 1, 14, 14);
                using (SolidBrush b2 = new SolidBrush(ColorTranslator.FromHtml("#C9A227")))
                {
                    Point[] fold = { new Point(10, 15), new Point(15, 10), new Point(15, 15) };
                    g.FillPolygon(b2, fold);
                }
                using (Pen p = new Pen(ColorTranslator.FromHtml("#8A701B")))
                    g.DrawRectangle(p, 1, 1, 13, 13);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();

            ToolStripMenuItem create = new ToolStripMenuItem("为窗口创建/打开便签");
            List<WinInfo> snap = SnapshotWindows(true);
            int added = 0;
            foreach (WinInfo wi in snap)
            {
                if (added >= 25) break;
                if (wi.Pid == _ourPid || wi.Iconic || wi.Cloaked) continue;
                if (string.IsNullOrEmpty(wi.Title)) continue;
                if (Util.ShellClasses.Contains(wi.Cls)) continue;
                int ex = Native.GetWindowLong(wi.Hwnd, -20);
                if ((ex & 0x80) != 0) continue; // toolwindow
                string exe = Util.ExeName(wi.Pid);
                ToolStripMenuItem mi = new ToolStripMenuItem("[" + exe + "]  " + Util.Truncate(wi.Title, 52));
                IntPtr h = wi.Hwnd;
                bool has = _notes.Any(delegate(NoteForm n) { return n.Target == h; });
                if (has) mi.Checked = true;
                mi.Click += delegate { CreateOrFocusNoteFor(h, true); };
                create.DropDownItems.Add(mi);
                added++;
            }
            if (added == 0) create.DropDownItems.Add(new ToolStripMenuItem("(无可用窗口)") { Enabled = false });
            _trayMenu.Items.Add(create);

            ToolStripMenuItem dormant = new ToolStripMenuItem("未附着的便签(重新附着)");
            List<NoteForm> dorm = _notes.Where(delegate(NoteForm n) { return n.Target == IntPtr.Zero; }).ToList();
            foreach (NoteForm n in dorm)
            {
                NoteForm nn = n;
                string label = Util.Truncate(Util.NormalizeTitle(n.Data.LastTitle), 30) + "  ·  " + Util.FirstLine(n.GetText(), 24);
                dormant.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate { StartPickTarget(nn); }));
            }
            if (dorm.Count == 0) dormant.DropDownItems.Add(new ToolStripMenuItem("(无)") { Enabled = false });
            _trayMenu.Items.Add(dormant);

            _trayMenu.Items.Add(new ToolStripMenuItem("便签总览  (" + Cfg.HotkeyOverview + ")", null, delegate { ToggleOverview(); }));
            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem auto = new ToolStripMenuItem("开机自启");
            auto.Checked = IsAutostartEnabled();
            auto.Click += delegate { ToggleAutostart(); };
            _trayMenu.Items.Add(auto);
            _trayMenu.Items.Add(new ToolStripMenuItem("打开数据文件夹", null, delegate { OpenDataFolder(); }));
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
        }

        public void Balloon(string msg)
        {
            try { _tray.ShowBalloonTip(3000, "窗口便签", msg, ToolTipIcon.Info); } catch { }
        }

        // ---------- 热键 ----------
        void RegisterHotkeys()
        {
            uint mods, vk;
            _hotkeyNoteOk = Util.TryParseHotkey(Cfg.HotkeyNote, out mods, out vk) && Native.RegisterHotKey(Handle, 0xA1, mods, vk);
            _hotkeyOverviewOk = Util.TryParseHotkey(Cfg.HotkeyOverview, out mods, out vk) && Native.RegisterHotKey(Handle, 0xA2, mods, vk);
        }

        // ---------- 单实例唤醒 ----------
        void SetupSingleInstanceSignal()
        {
            try
            {
                bool created;
                _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\WindowNotes_Show_9F2E", out created);
                _regWait = ThreadPool.RegisterWaitForSingleObject(_showSignal, delegate
                {
                    try { BeginInvoke((MethodInvoker)delegate { ToggleOverview(); }); } catch { }
                }, null, -1, false);
            }
            catch { }
        }

        // ---------- 数据加载 ----------
        void LoadNotes()
        {
            foreach (NoteData d in Store.LoadAll())
            {
                NoteForm f = new NoteForm(this, d, 1f);
                _notes.Add(f);
                IntPtr force = f.Handle;
            }
        }

        // ---------- 窗口快照 ----------
        public List<WinInfo> SnapshotWindows(bool withTitles)
        {
            List<WinInfo> list = new List<WinInfo>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                if (!Native.IsWindowVisible(h)) return true;
                WinInfo wi = new WinInfo();
                wi.Hwnd = h;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                wi.Pid = (int)pid;
                wi.Cls = Util.ClassName(h);
                wi.Iconic = Native.IsIconic(h);
                wi.Cloaked = Util.IsCloaked(h);
                wi.Rect = Util.VisualRect(h);
                if (withTitles) wi.Title = Util.WindowText(h);
                list.Add(wi);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // ---------- 遮挡检测(Z 序自顶向下,遇到目标窗口为止) ----------
        bool IsRegionOccluded(IntPtr target, Rectangle region, List<WinInfo> snap)
        {
            Rectangle probe = Rectangle.Inflate(region, -3, -3);
            foreach (WinInfo wi in snap)
            {
                if (wi.Hwnd == target) return false;
                if (wi.Pid == _ourPid) continue;
                if (wi.Iconic || wi.Cloaked) continue;
                if (Util.ShellClasses.Contains(wi.Cls)) continue;
                if (wi.Rect.Width <= 0 || wi.Rect.Height <= 0) continue;
                int ex = Native.GetWindowLong(wi.Hwnd, -20);
                if ((ex & 0x20) != 0 && (ex & 0x80000) != 0) continue; // 点击穿透的覆盖层
                if (wi.Rect.IntersectsWith(probe)) return true;
            }
            return false;
        }

        // ---------- 轮询 ----------
        void PollTick()
        {
            if (_exiting) return;
            IntPtr fg = Native.GetForegroundWindow();
            List<WinInfo> snap = null;
            foreach (NoteForm n in _notes.ToList())
            {
                if (n.Target == IntPtr.Zero) continue;
                if (!Native.IsWindow(n.Target)) { DetachNote(n, false); continue; }
                UpdateNote(n, fg, ref snap);
            }
        }

        void UpdateNote(NoteForm n, IntPtr fg, ref List<WinInfo> snap)
        {
            IntPtr t = n.Target;
            bool targetOk = Native.IsWindowVisible(t) && !Native.IsIconic(t) && !Util.IsCloaked(t);
            if (targetOk)
            {
                Rectangle tr = Util.VisualRect(t);
                n.LastTargetRect = tr;
                n.Data.SetLastRect(tr);
                n.RepositionTo(tr);
            }
            bool show;
            if (!targetOk) show = false;
            else if (n.Dismissed) show = false;
            else if (n.ContainsFocus) show = true;
            else if (n.Data.Mode == 1) show = true;
            else if (n.Data.Mode == 2) show = (fg == t || fg == n.Handle);
            else
            {
                if (snap == null) snap = SnapshotWindows(false);
                show = !IsRegionOccluded(t, n.Bounds, snap);
            }
            if (show && !n.Visible) n.EnsureVisibleNoActivate();
            else if (!show && n.Visible && !n.ContainsFocus) n.Hide();
        }

        public void RequestUpdate(NoteForm n)
        {
            if (n.Target == IntPtr.Zero || !Native.IsWindow(n.Target)) return;
            IntPtr fg = Native.GetForegroundWindow();
            List<WinInfo> snap = null;
            UpdateNote(n, fg, ref snap);
        }

        // ---------- 扫描:标题缓存 + 未附着便签自动匹配 ----------
        void ScanTick()
        {
            if (_exiting) return;
            List<WinInfo> snap = SnapshotWindows(true);
            Dictionary<int, string> exeCache = new Dictionary<int, string>();

            foreach (NoteForm n in _notes)
            {
                if (n.Target == IntPtr.Zero) continue;
                WinInfo wi = snap.FirstOrDefault(delegate(WinInfo x) { return x.Hwnd == n.Target; });
                if (wi != null && wi.Title != n.LastTitleCache)
                {
                    n.Data.LastTitle = wi.Title;
                    n.UpdateHeaderTitle(wi.Title);
                }
            }

            HashSet<IntPtr> claimed = new HashSet<IntPtr>(_notes.Where(delegate(NoteForm x) { return x.Target != IntPtr.Zero; })
                                                                .Select(delegate(NoteForm x) { return x.Target; }));
            foreach (NoteForm n in _notes.Where(delegate(NoteForm x) { return x.Target == IntPtr.Zero; }).ToList())
            {
                WinInfo best = null;
                int bestScore = 0;
                foreach (WinInfo wi in snap)
                {
                    if (claimed.Contains(wi.Hwnd)) continue;
                    int sc = ScoreMatch(n.Data, wi, exeCache);
                    if (sc > bestScore) { bestScore = sc; best = wi; }
                }
                if (best != null && bestScore >= 3)
                {
                    AttachTo(n, best.Hwnd, false);
                    claimed.Add(best.Hwnd);
                }
            }
        }

        int ScoreMatch(NoteData d, WinInfo wi, Dictionary<int, string> exeCache)
        {
            if (wi.Iconic || wi.Cloaked) { }
            if (wi.Pid == _ourPid) return 0;
            if (Util.ShellClasses.Contains(wi.Cls)) return 0;
            string exe;
            if (!exeCache.TryGetValue(wi.Pid, out exe))
            {
                exe = Util.ExeName(wi.Pid);
                exeCache[wi.Pid] = exe;
            }
            if (!string.Equals(exe, d.Exe, StringComparison.OrdinalIgnoreCase)) return 0;
            int sc = 1;
            string a = Util.NormalizeTitle(d.LastTitle);
            string b = Util.NormalizeTitle(wi.Title);
            if (a.Length > 0 && a == b) sc += 3;
            else if (a.Length >= 6 && b.Length >= 6 && (a.Contains(b) || b.Contains(a))) sc += 2;
            if (!string.IsNullOrEmpty(d.Cls) && d.Cls == wi.Cls) sc += 1;
            Rectangle lr = d.LastRect;
            if (lr.Width > 0)
            {
                int diff = Math.Abs(lr.Left - wi.Rect.Left) + Math.Abs(lr.Top - wi.Rect.Top)
                         + Math.Abs(lr.Width - wi.Rect.Width) + Math.Abs(lr.Height - wi.Rect.Height);
                if (diff < 32) sc += 2;
                else if (diff < 200) sc += 1;
            }
            return sc;
        }

        // ---------- 附着 / 解除 / 创建 ----------
        public void AttachTo(NoteForm n, IntPtr hwnd, bool activate)
        {
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            n.Target = hwnd;
            n.TargetPid = pid;
            n.Dismissed = false;
            n.Data.Exe = Util.ExeName((int)pid);
            n.Data.Cls = Util.ClassName(hwnd);
            string title = Util.WindowText(hwnd);
            n.Data.LastTitle = title;
            n.Text = "WN#" + hwnd.ToInt64().ToString(CultureInfo.InvariantCulture);
            n.UpdateHeaderTitle(title);

            n.HookLoc = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, _winEventProc, pid, 0, Native.WINEVENT_SKIPOWNPROCESS);
            n.HookMin = Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero, _winEventProc, pid, 0, Native.WINEVENT_SKIPOWNPROCESS);

            Rectangle tr = Util.VisualRect(hwnd);
            n.LastTargetRect = tr;
            n.Data.SetLastRect(tr);
            n.RepositionTo(tr);
            n.SaveNow();
            RequestUpdate(n);
            if (activate) n.FocusForEdit();
        }

        public void DetachNote(NoteForm n, bool byUser)
        {
            UnhookNote(n);
            n.SaveNow();
            n.Hide();
            n.Target = IntPtr.Zero;
            n.TargetPid = 0;
            n.UpdateHeaderTitle(n.Data.LastTitle);
            if (byUser) Balloon("便签已解除附着,可在托盘「未附着的便签」或便签总览中找回。");
        }

        void UnhookNote(NoteForm n)
        {
            if (n.HookLoc != IntPtr.Zero) { Native.UnhookWinEvent(n.HookLoc); n.HookLoc = IntPtr.Zero; }
            if (n.HookMin != IntPtr.Zero) { Native.UnhookWinEvent(n.HookMin); n.HookMin = IntPtr.Zero; }
        }

        public bool DeleteNote(NoteForm n)
        {
            DialogResult r = MessageBox.Show("删除这张便签?内容将无法恢复。\n\n" + Util.FirstLine(n.GetText(), 80),
                "窗口便签", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return false;
            UnhookNote(n);
            Store.Delete(n.Data.Id);
            _notes.Remove(n);
            try { n.Close(); n.Dispose(); } catch { }
            return true;
        }

        public NoteForm CreateOrFocusNoteFor(IntPtr hwnd, bool activate)
        {
            IntPtr root = Native.GetAncestor(hwnd, 2);
            if (root == IntPtr.Zero) root = hwnd;
            if (!Native.IsWindow(root)) return null;
            uint pid;
            Native.GetWindowThreadProcessId(root, out pid);
            if ((int)pid == _ourPid) return null;
            string cls = Util.ClassName(root);
            if (Util.ShellClasses.Contains(cls)) { Balloon("请先把焦点放到目标窗口,再按 " + Cfg.HotkeyNote); return null; }

            NoteForm existing = _notes.FirstOrDefault(delegate(NoteForm x) { return x.Target == root; });
            if (existing != null)
            {
                if (activate) existing.FocusForEdit();
                else { existing.Dismissed = false; RequestUpdate(existing); }
                return existing;
            }

            // 有没有匹配度高的未附着便签可以复用?
            Dictionary<int, string> exeCache = new Dictionary<int, string>();
            WinInfo wi = new WinInfo();
            wi.Hwnd = root; wi.Pid = (int)pid; wi.Cls = cls;
            wi.Title = Util.WindowText(root); wi.Rect = Util.VisualRect(root);
            NoteForm bestNote = null;
            int bestScore = 0;
            foreach (NoteForm n in _notes.Where(delegate(NoteForm x) { return x.Target == IntPtr.Zero; }))
            {
                int sc = ScoreMatch(n.Data, wi, exeCache);
                if (sc > bestScore) { bestScore = sc; bestNote = n; }
            }
            if (bestNote != null && bestScore >= 3)
            {
                AttachTo(bestNote, root, activate);
                return bestNote;
            }

            // 全新便签
            float scale = Util.DpiFor(root) / 96f;
            NoteData d = new NoteData();
            d.W = (int)(300 * scale);
            d.H = (int)(180 * scale);
            d.ExpandedH = d.H;
            d.AnchorDx = -(d.W + (int)(18 * scale));
            d.AnchorDy = (int)(44 * scale);
            NoteForm f = new NoteForm(this, d, scale);
            _notes.Add(f);
            IntPtr force = f.Handle;
            AttachTo(f, root, activate);
            f.EnsureVisibleNoActivate();
            return f;
        }

        // ---------- 手动重新附着 ----------
        public void StartPickTarget(NoteForm n)
        {
            CountdownForm cf = new CountdownForm("");
            int remain = 3;
            cf.Lbl.Text = "请在 3 秒内激活(点击)目标窗口…";
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1000;
            t.Tick += delegate
            {
                remain--;
                if (remain > 0)
                {
                    cf.Lbl.Text = "请在 " + remain + " 秒内激活(点击)目标窗口…";
                    return;
                }
                t.Stop(); t.Dispose();
                IntPtr fg = Native.GetForegroundWindow();
                cf.Close(); cf.Dispose();
                if (fg == IntPtr.Zero || !Native.IsWindow(fg)) { Balloon("没有捕捉到有效窗口。"); return; }
                IntPtr root = Native.GetAncestor(fg, 2);
                uint pid;
                Native.GetWindowThreadProcessId(root, out pid);
                if ((int)pid == _ourPid) { Balloon("那是便签自己的窗口,请激活目标窗口后重试。"); return; }
                NoteForm other = _notes.FirstOrDefault(delegate(NoteForm x) { return x.Target == root; });
                if (other != null && other != n) { Balloon("该窗口已有便签,已为你打开。"); other.FocusForEdit(); return; }
                AttachTo(n, root, true);
            };
            cf.Show();
            t.Start();
        }

        // ---------- WinEvent ----------
        void OnWinEvent(IntPtr hHook, uint ev, IntPtr hwnd, int idObject, int idChild, uint tid, uint time)
        {
            if (_exiting || hwnd == IntPtr.Zero) return;
            for (int i = 0; i < _notes.Count; i++)
            {
                NoteForm n = _notes[i];
                if (n.Target != hwnd) continue;
                if (ev == Native.EVENT_OBJECT_LOCATIONCHANGE && idObject == 0)
                {
                    if (!Native.IsIconic(hwnd)) n.RepositionTo(Util.VisualRect(hwnd));
                }
                else if (ev == Native.EVENT_SYSTEM_MINIMIZESTART)
                {
                    if (n.Visible && !n.ContainsFocus) n.Hide();
                }
                else if (ev == Native.EVENT_SYSTEM_MINIMIZEEND)
                {
                    RequestUpdate(n);
                }
            }
        }

        // ---------- 总览 ----------
        public void ToggleOverview()
        {
            if (_overview != null && !_overview.IsDisposed && _overview.Visible)
            {
                _overview.Close();
                return;
            }
            if (_overview == null || _overview.IsDisposed) _overview = new OverviewForm(this);
            _overview.Refresh2();
            _overview.Show();
            _overview.Activate();
        }

        // ---------- 自启 ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "WindowNotes";

        bool IsAutostartEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunValue) != null;
            }
            catch { return false; }
        }

        void ToggleAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k.GetValue(RunValue) != null) { k.DeleteValue(RunValue); Balloon("已关闭开机自启。"); }
                    else { k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\""); Balloon("已开启开机自启。"); }
                }
            }
            catch (Exception ex) { Balloon("设置失败:" + ex.Message); }
        }

        public void OpenDataFolder()
        {
            try { Process.Start("explorer.exe", "\"" + Store.DataDir + "\""); } catch { }
        }

        // ---------- 消息处理 ----------
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == 0xA1) HotkeyNote();
                else if (id == 0xA2) ToggleOverview();
                return;
            }
            if (m.Msg == Native.WM_COPYDATA)
            {
                try
                {
                    COPYDATASTRUCT cds = (COPYDATASTRUCT)m.GetLParam(typeof(COPYDATASTRUCT));
                    if (cds.dwData == (IntPtr)0x574E && cds.lpData != IntPtr.Zero && cds.cbData > 0)
                    {
                        string payload = Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2);
                        HandleCommand(payload);
                        m.Result = (IntPtr)1;
                        return;
                    }
                }
                catch (Exception ex) { Store.Log("copydata: " + ex); }
            }
            base.WndProc(ref m);
        }

        void HotkeyNote()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return;
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if ((int)pid == _ourPid)
            {
                // 焦点在便签上 → 跳回目标窗口
                NoteForm n = _notes.FirstOrDefault(delegate(NoteForm x) { return x.Handle == fg; });
                if (n != null && n.Target != IntPtr.Zero && Native.IsWindow(n.Target))
                    Native.SetForegroundWindow(n.Target);
                else if (_overview != null && !_overview.IsDisposed && _overview.Visible)
                    _overview.Close();
                return;
            }
            CreateOrFocusNoteFor(fg, true);
        }

        void HandleCommand(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            string cmd = payload.Split('\n')[0];
            if (cmd == "attach")
            {
                string[] p = payload.Split('\n');
                long v;
                if (p.Length >= 2 && long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    CreateOrFocusNoteFor(new IntPtr(v), false);
            }
            else if (cmd == "settext")
            {
                // settext\n<hwnd>\n<text 可含换行>
                string[] p = payload.Split(new char[] { '\n' }, 3);
                long v;
                if (p.Length >= 3 && long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                {
                    IntPtr t = new IntPtr(v);
                    NoteForm n = _notes.FirstOrDefault(delegate(NoteForm x) { return x.Target == t; });
                    if (n != null) n.SetTextAndSave(p[2]);
                }
            }
            else if (cmd == "gettext")
            {
                // gettext\n<hwnd>\n<replyHwnd>
                string[] p = payload.Split('\n');
                long v, rw;
                if (p.Length >= 3
                    && long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)
                    && long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rw))
                {
                    IntPtr t = new IntPtr(v);
                    NoteForm n = _notes.FirstOrDefault(delegate(NoteForm x) { return x.Target == t; });
                    CopyData.Send(new IntPtr(rw), CopyData.MagicReply, n != null ? n.GetText() : "");
                }
            }
            else if (cmd == "ensure")
            {
                // ensure\n<hwnd>\n<replyHwnd>\n<set|append>\n<text 可含换行>
                string[] p = payload.Split(new char[] { '\n' }, 5);
                long v, rw;
                if (p.Length >= 5
                    && long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)
                    && long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rw))
                {
                    IntPtr reply = new IntPtr(rw);
                    NoteForm n = CreateOrFocusNoteFor(new IntPtr(v), false);
                    if (n == null)
                    {
                        CopyData.Send(reply, CopyData.MagicReply, "ERR: cannot attach note to that window");
                        return;
                    }
                    string text = p[4];
                    if (p[3] == "append")
                    {
                        string cur = n.GetText();
                        if (cur.Length > 0) text = cur + "\r\n" + text;
                    }
                    n.SetTextAndSave(text);
                    CopyData.Send(reply, CopyData.MagicReply, "ok");
                }
            }
            else if (cmd == "quit")
            {
                BeginInvoke((MethodInvoker)delegate { ExitApp(); });
            }
        }

        // ---------- 退出 ----------
        public void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            try
            {
                _poll.Stop(); _scan.Stop();
                foreach (NoteForm n in _notes) { n.SaveIfDirty(); UnhookNote(n); }
                Native.UnregisterHotKey(Handle, 0xA1);
                Native.UnregisterHotKey(Handle, 0xA2);
                if (_regWait != null) _regWait.Unregister(null);
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            }
            catch { }
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing || _exiting)
            {
                foreach (NoteForm n in _notes) n.SaveIfDirty();
                base.OnFormClosing(e);
                return;
            }
            base.OnFormClosing(e);
        }
    }

    // ================= 入口 =================
    public static class Program
    {
        static Mutex _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            Store.Init();

            if (args.Length >= 1 && args[0] == "--cmd")
            {
                Environment.Exit(RunCommand(args));
                return;
            }

            TrySetDpiAwareness();

            bool createdNew;
            _mutex = new Mutex(true, "Local\\WindowNotes_Single_9F2E", out createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("Local\\WindowNotes_Show_9F2E").Set(); } catch { }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Store.Log("UI exception: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Store.Log("Fatal: " + e.ExceptionObject); };

            Application.Run(new Manager());
            GC.KeepAlive(_mutex);
        }

        static void TrySetDpiAwareness()
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
            catch
            {
                try { Native.SetProcessDPIAware(); } catch { }
            }
        }

        // 供 AI/脚本使用的 CLI:
        //   自动定位本终端所在窗口: --cmd get | set <text> | append <text> | resolve
        //   显式指定窗口句柄:       --cmd attach <hwnd> | gettext <hwnd> | settext <hwnd> <text> | appendtext <hwnd> <text>
        //   其他:                   --cmd quit
        static int RunCommand(string[] args)
        {
            try { Native.AttachConsole(0xFFFFFFFF); } catch { }
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            string verb = args.Length >= 2 ? args[1] : "";

            if (verb == "resolve")
            {
                IntPtr host = ResolveHostWindow();
                if (host == IntPtr.Zero) { Console.WriteLine("ERR: cannot resolve host window"); return 4; }
                uint rpid;
                Native.GetWindowThreadProcessId(host, out rpid);
                Console.WriteLine(host.ToInt64().ToString(CultureInfo.InvariantCulture) + "\t" + Util.ExeName((int)rpid) + "\t" + Util.WindowText(host));
                return 0;
            }

            IntPtr app = Native.FindWindow(null, Manager.MainWindowTitle);
            if (app == IntPtr.Zero) { Console.WriteLine("ERR: WindowNotes is not running"); return 2; }

            if (verb == "quit")
                return CopyData.Send(app, CopyData.MagicRequest, "quit") ? 0 : 1;
            if (verb == "attach" && args.Length >= 3)
                return CopyData.Send(app, CopyData.MagicRequest, "attach\n" + args[2]) ? 0 : 1;
            if (verb == "settext" && args.Length >= 4)
                return CopyData.Send(app, CopyData.MagicRequest, "settext\n" + args[2] + "\n" + JoinRest(args, 3)) ? 0 : 1;
            if (verb == "gettext" && args.Length >= 3)
            {
                long t;
                if (!long.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) return 3;
                return DoGet(app, new IntPtr(t));
            }
            if (verb == "appendtext" && args.Length >= 4)
            {
                long t;
                if (!long.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) return 3;
                return DoEnsure(app, new IntPtr(t), "append", JoinRest(args, 3));
            }
            if (verb == "get" || verb == "set" || verb == "append")
            {
                IntPtr host = ResolveHostWindow();
                if (host == IntPtr.Zero)
                {
                    Console.WriteLine("ERR: cannot resolve host window; use --cmd gettext/settext/appendtext <hwnd> instead");
                    return 4;
                }
                if (verb == "get") return DoGet(app, host);
                if (args.Length < 3) { Console.WriteLine("ERR: missing text"); return 3; }
                return DoEnsure(app, host, verb == "append" ? "append" : "set", JoinRest(args, 2));
            }
            Console.WriteLine("usage: WindowNotes.exe --cmd get | set <text> | append <text> | resolve | attach <hwnd> | gettext <hwnd> | settext <hwnd> <text> | appendtext <hwnd> <text> | quit");
            return 3;
        }

        static string JoinRest(string[] args, int from)
        {
            return string.Join(" ", args.Skip(from).ToArray());
        }

        static int DoGet(IntPtr app, IntPtr target)
        {
            ReplyWindow rw = new ReplyWindow();
            CopyData.Send(app, CopyData.MagicRequest,
                "gettext\n" + target.ToInt64().ToString(CultureInfo.InvariantCulture) + "\n" + rw.Handle.ToInt64().ToString(CultureInfo.InvariantCulture));
            if (rw.Received == null) { Console.WriteLine("ERR: no reply"); return 1; }
            if (rw.Received.Length > 0)
            {
                Console.Write(rw.Received);
                if (!rw.Received.EndsWith("\n")) Console.WriteLine();
            }
            return 0;
        }

        static int DoEnsure(IntPtr app, IntPtr target, string mode, string text)
        {
            ReplyWindow rw = new ReplyWindow();
            CopyData.Send(app, CopyData.MagicRequest,
                "ensure\n" + target.ToInt64().ToString(CultureInfo.InvariantCulture) + "\n" + rw.Handle.ToInt64().ToString(CultureInfo.InvariantCulture) + "\n" + mode + "\n" + text);
            if (rw.Received == null) { Console.WriteLine("ERR: no reply"); return 1; }
            Console.WriteLine(rw.Received);
            return rw.Received == "ok" ? 0 : 1;
        }

        // 接收主程序 COPYDATA 回复的隐藏窗口。发出的 SendMessage 阻塞期间,
        // 线程仍会分发"发送型"消息,所以无需消息循环即可收到回复。
        class ReplyWindow : NativeWindow
        {
            public string Received;

            public ReplyWindow()
            {
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_COPYDATA)
                {
                    try
                    {
                        COPYDATASTRUCT cds = (COPYDATASTRUCT)m.GetLParam(typeof(COPYDATASTRUCT));
                        if (cds.dwData == (IntPtr)CopyData.MagicReply)
                        {
                            Received = cds.cbData > 0 ? Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2) : "";
                            m.Result = (IntPtr)1;
                            return;
                        }
                    }
                    catch { }
                }
                base.WndProc(ref m);
            }
        }

        // ---- 定位"本进程所在的终端窗口":沿父进程链向上找第一个拥有可见顶层窗口的进程 ----
        static IntPtr ResolveHostWindow()
        {
            string conTitle = "";
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                Native.GetConsoleTitle(sb, 1024);
                conTitle = Util.NormalizeTitle(sb.ToString());
            }
            catch { }

            Dictionary<uint, uint> pmap = ParentMap();
            uint cur = (uint)Process.GetCurrentProcess().Id;
            HashSet<uint> seen = new HashSet<uint>();
            for (int depth = 0; depth < 12; depth++)
            {
                uint parent;
                if (!pmap.TryGetValue(cur, out parent) || parent == 0 || seen.Contains(parent)) break;
                seen.Add(parent);
                cur = parent;
                string exe = Util.ExeName((int)cur);
                if (string.Equals(exe, "explorer", StringComparison.OrdinalIgnoreCase)) continue; // explorer 不可能是终端宿主
                List<IntPtr> wins = TopWindowsOfPid(cur);
                if (wins.Count > 0) return PickBest(wins, conTitle);
            }

            // 兜底:全桌面按控制台标题精确匹配(适用于父链断裂的托管终端场景)
            if (conTitle.Length > 0)
            {
                IntPtr found = IntPtr.Zero;
                string ct = conTitle;
                Native.EnumWindows(delegate(IntPtr h, IntPtr lp)
                {
                    if (!Native.IsWindowVisible(h)) return true;
                    if (Util.NormalizeTitle(Util.WindowText(h)) == ct) { found = h; return false; }
                    return true;
                }, IntPtr.Zero);
                if (found != IntPtr.Zero) return found;
            }
            return IntPtr.Zero;
        }

        static List<IntPtr> TopWindowsOfPid(uint pid)
        {
            List<IntPtr> list = new List<IntPtr>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                if (!Native.IsWindowVisible(h)) return true;
                uint p;
                Native.GetWindowThreadProcessId(h, out p);
                if (p != pid) return true;
                int ex = Native.GetWindowLong(h, -20);
                if ((ex & 0x80) != 0) return true; // toolwindow
                if (Util.ShellClasses.Contains(Util.ClassName(h))) return true;
                Rectangle r = Util.VisualRect(h);
                if (r.Width < 120 || r.Height < 80) return true;
                list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        static IntPtr PickBest(List<IntPtr> wins, string conTitle)
        {
            if (wins.Count == 1) return wins[0];
            IntPtr fg = Native.GetForegroundWindow();
            IntPtr best = wins[0];
            int bestScore = -1;
            for (int i = 0; i < wins.Count; i++)
            {
                IntPtr h = wins[i];
                int sc = 0;
                string t = Util.NormalizeTitle(Util.WindowText(h));
                if (conTitle.Length > 0 && t.Length > 0)
                {
                    if (t == conTitle) sc += 4;
                    else if (t.Contains(conTitle) || conTitle.Contains(t)) sc += 2;
                }
                if (h == fg) sc += 1;
                if (sc > bestScore) { bestScore = sc; best = h; }
            }
            return best;
        }

        static Dictionary<uint, uint> ParentMap()
        {
            Dictionary<uint, uint> map = new Dictionary<uint, uint>();
            IntPtr snap = Native.CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
            try
            {
                PROCESSENTRY32W e = new PROCESSENTRY32W();
                e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (Native.Process32FirstW(snap, ref e))
                {
                    do { map[e.th32ProcessID] = e.th32ParentProcessID; } while (Native.Process32NextW(snap, ref e));
                }
            }
            finally { Native.CloseHandle(snap); }
            return map;
        }
    }
}
