// WindowNotesSetup — WindowNotes 的独立安装/卸载程序(零依赖,内嵌主程序)
// 构建见 build-setup.cmd。用法:
//   WindowNotesSetup.exe                 图形界面安装
//   WindowNotesSetup.exe /S [/DIR=路径]  静默安装(可指定目录)
//   WindowNotesSetup.exe /uninstall [/S] 卸载(注册表卸载项会指向 <安装目录>\uninstall.exe)
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("WindowNotes Setup")]
[assembly: AssemblyProduct("WindowNotes")]
[assembly: AssemblyDescription("Installer for WindowNotes")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace WindowNotesSetup
{
    public static class Info
    {
        public const string AppName = "WindowNotes";
        public const string DisplayName = "WindowNotes 窗口便签";
        public const string Version = "1.0.0";
        public const string Publisher = "youdrew";
        public const string RepoUrl = "https://github.com/youdrew/WindowsNotes";
        public const string ExeName = "WindowNotes.exe";
        public const string UninstExe = "uninstall.exe";
        public const string Marker = ".installed";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WindowNotes";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValue = "WindowNotes";
        public const string StartMenuFolder = "WindowNotes";

        public static string DefaultDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", AppName);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESSENTRY32W
    {
        public uint dwSize; public uint cntUsage; public uint th32ProcessID;
        public IntPtr th32DefaultHeapID; public uint th32ModuleID; public uint cntThreads;
        public uint th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    static class Native
    {
        [DllImport("kernel32.dll")] public static extern bool AttachConsole(uint pid);
    }

    // ------- 核心动作(界面与静默共用) -------
    public static class Actions
    {
        public static void KillRunning()
        {
            foreach (string name in new string[] { Info.AppName })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                    }
                }
                catch { }
            }
            System.Threading.Thread.Sleep(300);
        }

        public static void Install(string dir, bool desktop, bool autostart)
        {
            Directory.CreateDirectory(dir);
            KillRunning();

            string exePath = Path.Combine(dir, Info.ExeName);
            // 1) 释放内嵌的主程序
            using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(Info.ExeName))
            {
                if (src == null) throw new Exception("安装包已损坏:未找到内嵌的 " + Info.ExeName);
                WriteWithRetry(exePath, src);
            }
            // 2) 安装标记:让主程序把数据存到 %AppData%(卸载可干净清理)
            try { File.WriteAllText(Path.Combine(dir, Info.Marker), Info.Version); } catch { }
            // 3) 把安装器自身复制为卸载程序
            string uninst = Path.Combine(dir, Info.UninstExe);
            try { File.Copy(Application.ExecutablePath, uninst, true); } catch { }

            // 4) 快捷方式
            string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Info.StartMenuFolder);
            Directory.CreateDirectory(startDir);
            // 注意:.lnk 文件名必须用 ASCII —— WScript.Shell 保存含中文的路径时会把中文
            // 转成 '?' 并抛异常。描述(Description)含中文没问题。
            // 快捷方式为尽力而为:单个失败不应中断安装(注册表卸载项才是关键)。
            SafeShortcut(Path.Combine(startDir, Info.AppName + ".lnk"), exePath, dir, Info.DisplayName);
            SafeShortcut(Path.Combine(startDir, "Uninstall " + Info.AppName + ".lnk"), uninst, dir, "卸载 " + Info.DisplayName);
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Info.AppName + ".lnk");
            if (desktop) SafeShortcut(desktopLnk, exePath, dir, Info.DisplayName);
            else TryDelete(desktopLnk);

            // 5) 开机自启(与主程序托盘用同一个键值)
            SetAutostart(exePath, autostart);

            // 6) 注册"添加/删除程序"卸载项
            RegisterUninstall(dir, exePath, uninst);
        }

        static void WriteWithRetry(string path, Stream src)
        {
            byte[] buf = new byte[src.Length];
            int read = 0;
            while (read < buf.Length)
            {
                int n = src.Read(buf, read, buf.Length - read);
                if (n <= 0) break;
                read += n;
            }
            Exception last = null;
            for (int i = 0; i < 6; i++)
            {
                try { File.WriteAllBytes(path, buf); return; }
                catch (Exception ex) { last = ex; System.Threading.Thread.Sleep(400); }
            }
            throw new Exception("无法写入 " + path + ":" + (last != null ? last.Message : "文件被占用"));
        }

        static void SafeShortcut(string lnkPath, string target, string workDir, string desc)
        {
            try { CreateShortcut(lnkPath, target, workDir, desc); } catch { }
        }

        public static void CreateShortcut(string lnkPath, string target, string workDir, string desc)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            finally { Marshal.ReleaseComObject(shell); }
        }

        public static void SetAutostart(string exePath, bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Info.RunKey))
                {
                    if (on) k.SetValue(Info.RunValue, "\"" + exePath + "\"");
                    else if (k.GetValue(Info.RunValue) != null) k.DeleteValue(Info.RunValue, false);
                }
            }
            catch { }
        }

        static void RegisterUninstall(string dir, string exePath, string uninst)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Info.UninstallKey))
                {
                    k.SetValue("DisplayName", Info.DisplayName);
                    k.SetValue("DisplayVersion", Info.Version);
                    k.SetValue("Publisher", Info.Publisher);
                    k.SetValue("DisplayIcon", exePath);
                    k.SetValue("InstallLocation", dir);
                    k.SetValue("UninstallString", "\"" + uninst + "\" /uninstall");
                    k.SetValue("QuietUninstallString", "\"" + uninst + "\" /uninstall /S");
                    k.SetValue("URLInfoAbout", Info.RepoUrl);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    try
                    {
                        long size = new FileInfo(exePath).Length / 1024;
                        k.SetValue("EstimatedSize", (int)size, RegistryValueKind.DWord);
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static void Uninstall(string dir, bool deleteData)
        {
            KillRunning();

            // 快捷方式
            string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Info.StartMenuFolder);
            TryDeleteDir(startDir);
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Info.AppName + ".lnk"));

            // 自启 + 卸载注册项
            SetAutostart(null, false);
            try { Registry.CurrentUser.DeleteSubKeyTree(Info.UninstallKey, false); } catch { }

            // 便签数据(安装版存于 %AppData%\WindowNotes)
            if (deleteData)
            {
                try
                {
                    string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowNotes");
                    if (Directory.Exists(data)) Directory.Delete(data, true);
                }
                catch { }
            }

            // 计划删除安装目录(卸载器自身在其中运行,交给批处理善后)
            ScheduleSelfDelete(dir);
        }

        static void ScheduleSelfDelete(string dir)
        {
            try
            {
                string bat = Path.Combine(Path.GetTempPath(), "wn_uninstall_" + Process.GetCurrentProcess().Id + ".bat");
                string content =
                    "@echo off\r\n" +
                    "ping -n 2 127.0.0.1 >nul\r\n" +
                    ":retry\r\n" +
                    "rd /s /q \"" + dir + "\" 2>nul\r\n" +
                    "if exist \"" + dir + "\\" + Info.ExeName + "\" ( ping -n 2 127.0.0.1 >nul & goto retry )\r\n" +
                    "del \"%~f0\"\r\n";
                File.WriteAllText(bat, content, Encoding.Default);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"");
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch { }
        }

        static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
        static void TryDeleteDir(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
    }

    // ------- 安装界面 -------
    public class SetupForm : Form
    {
        TextBox _dirBox;
        CheckBox _cbDesktop, _cbAuto, _cbLaunch;
        Button _install, _cancel;
        Label _status;

        public SetupForm(string defaultDir)
        {
            Text = "安装 " + Info.DisplayName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(468, 296);
            Font = new Font("Microsoft YaHei UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Label title = new Label();
            title.Text = Info.DisplayName;
            title.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            title.SetBounds(24, 18, 420, 32);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "给任意窗口(尤其是多开的 Claude Code / Codex 终端)贴一张跟随移动、\n永远置顶、可编辑、自动保存的浮动便签。";
            sub.SetBounds(24, 52, 424, 42);
            sub.ForeColor = Color.DimGray;
            Controls.Add(sub);

            Label loc = new Label();
            loc.Text = "安装位置:";
            loc.SetBounds(24, 108, 100, 22);
            Controls.Add(loc);

            _dirBox = new TextBox();
            _dirBox.SetBounds(24, 132, 336, 26);
            _dirBox.Text = defaultDir;
            Controls.Add(_dirBox);

            Button browse = new Button();
            browse.Text = "浏览…";
            browse.SetBounds(368, 131, 76, 28);
            browse.Click += delegate
            {
                FolderBrowserDialog fb = new FolderBrowserDialog();
                fb.Description = "选择安装位置";
                fb.SelectedPath = _dirBox.Text;
                if (fb.ShowDialog(this) == DialogResult.OK)
                    _dirBox.Text = Path.Combine(fb.SelectedPath, Info.AppName);
            };
            Controls.Add(browse);

            _cbDesktop = Cb("创建桌面快捷方式", 172, true);
            _cbAuto = Cb("开机自动启动(后台常驻,占用约 35MB)", 198, true);
            _cbLaunch = Cb("安装完成后立即运行", 224, true);

            _status = new Label();
            _status.SetBounds(24, 258, 236, 26);   // 必须在按钮左侧结束(按钮从 x=268 起),否则会盖住按钮文字
            _status.ForeColor = Color.DimGray;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_status);

            _install = new Button();
            _install.Text = "安装";
            _install.SetBounds(268, 252, 90, 32);
            _install.FlatStyle = FlatStyle.System;
            _install.Click += DoInstall;
            Controls.Add(_install);
            AcceptButton = _install;   // 回车即安装

            _cancel = new Button();
            _cancel.Text = "取消";
            _cancel.SetBounds(364, 252, 90, 32);
            _cancel.FlatStyle = FlatStyle.System;
            _cancel.Click += delegate { Close(); };
            Controls.Add(_cancel);
            CancelButton = _cancel;
        }

        CheckBox Cb(string text, int y, bool chk)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Checked = chk;
            c.SetBounds(24, y, 424, 24);
            Controls.Add(c);
            return c;
        }

        void DoInstall(object sender, EventArgs e)
        {
            string dir = _dirBox.Text.Trim();
            if (dir.Length == 0) { MessageBox.Show(this, "请填写安装位置。"); return; }
            _install.Enabled = _cancel.Enabled = false;
            _status.Text = "正在安装…";
            Application.DoEvents();
            try
            {
                Actions.Install(dir, _cbDesktop.Checked, _cbAuto.Checked);
                _status.Text = "";
                if (_cbLaunch.Checked)
                {
                    try { Process.Start(new ProcessStartInfo(Path.Combine(dir, Info.ExeName)) { WorkingDirectory = dir }); } catch { }
                }
                MessageBox.Show(this,
                    "安装完成!\n\n已安装到:\n" + dir + "\n\n" +
                    "热键 Ctrl+Alt+N 给当前窗口贴便签,Ctrl+Alt+M 打开便签总览。\n" +
                    "托盘的黄色便签图标里有全部菜单。",
                    "WindowNotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                _status.Text = "";
                _install.Enabled = _cancel.Enabled = true;
                MessageBox.Show(this, "安装失败:\n" + ex.Message, "WindowNotes", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] argv)
        {
            bool silent = false, uninstall = false;
            string dirArg = null;
            foreach (string a in argv)
            {
                string u = a.ToUpperInvariant();
                if (u == "/S" || u == "-S" || u == "/SILENT") silent = true;
                else if (u == "/UNINSTALL" || u == "-UNINSTALL" || u == "/U") uninstall = true;
                else if (u.StartsWith("/DIR=")) dirArg = a.Substring(5).Trim('"');
                else if (u.StartsWith("/NODESKTOP")) { /* handled below */ }
            }
            bool noDesktop = HasFlag(argv, "/nodesktop");
            bool noAuto = HasFlag(argv, "/noautostart");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (uninstall)
            {
                string dir = dirArg ?? Path.GetDirectoryName(Application.ExecutablePath);
                if (!silent)
                {
                    if (MessageBox.Show("确定要卸载 " + Info.DisplayName + " 吗?",
                        "卸载 WindowNotes", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return 0;
                }
                bool delData = false;
                if (!silent)
                {
                    delData = MessageBox.Show("是否同时删除所有便签内容(数据文件)?\n\n选“否”会保留便签数据,以后重新安装可继续使用。",
                        "卸载 WindowNotes", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                }
                else delData = HasFlag(argv, "/deletedata");
                try
                {
                    Actions.Uninstall(dir, delData);
                    if (!silent)
                        MessageBox.Show("已卸载 " + Info.DisplayName + "。", "WindowNotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                catch (Exception ex)
                {
                    ReportSilent(silent, "卸载失败:" + ex.Message);
                    if (!silent) MessageBox.Show("卸载失败:\n" + ex.Message, "WindowNotes", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            if (silent)
            {
                try
                {
                    Actions.Install(dirArg ?? Info.DefaultDir(), !noDesktop, !noAuto);
                    ReportSilent(true, "安装完成:" + (dirArg ?? Info.DefaultDir()));
                    return 0;
                }
                catch (Exception ex)
                {
                    ReportSilent(true, "安装失败:" + ex.Message);
                    return 1;
                }
            }

            Application.Run(new SetupForm(dirArg ?? Info.DefaultDir()));
            return 0;
        }

        static bool HasFlag(string[] argv, string flag)
        {
            foreach (string a in argv) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void ReportSilent(bool silent, string msg)
        {
            if (!silent) return;
            try { Native.AttachConsole(0xFFFFFFFF); Console.WriteLine(msg); } catch { }
        }
    }
}
