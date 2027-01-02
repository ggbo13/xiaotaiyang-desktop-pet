using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

[assembly: AssemblyTitle("奶油蛙")]
[assembly: AssemblyProduct("奶油蛙")]
[assembly: AssemblyDescription("奶油蛙桌面伙伴")]
[assembly: AssemblyCompany("奶油蛙")]

namespace SunFrog
{
    public static class FrogApp
    {
        public const string WakeName = @"Local\MilkFrog.Wake";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupName = "奶油蛙";

        public static string DataFolder
        {
            get
            {
                string path = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(path)) throw new IOException("无法定位本地数据目录。");
                return Path.Combine(path, "MilkFrog", "data");
            }
        }

        static string RegisteredCommand()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key == null ? "" : Convert.ToString(key.GetValue(StartupName, ""));
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // 只允许手动开关当前这一份程序的登录启动项。
        static void SetLogin(string command, bool enabled)
        {
            if (enabled && command.Length > 260) throw new IOException("启动路径过长，请使用较短的安装目录。");
            using (var key = enabled ? Registry.CurrentUser.CreateSubKey(RunKey) : Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key == null) return;
                string current = Convert.ToString(key.GetValue(StartupName, ""));
                if (current.Length > 0 && !Same(current, command))
                    throw new IOException("其他位置已开启自启，请先在原位置关闭。");
                if (enabled) key.SetValue(StartupName, command, RegistryValueKind.String);
                else if (Same(current, command)) key.DeleteValue(StartupName, false);
            }
        }

        public static void Configure(Companion pet, string command, bool atLogin)
        {
            pet.ConfigureStartup(() => Same(RegisteredCommand(), command), enabled => SetLogin(command, enabled), atLogin);
        }

        [STAThread]
        static int Main(string[] args)
        {
            bool verify = args.Length == 1 && args[0] == "--verify";
            bool atLogin = args.Length == 1 && args[0] == "--at-login";
            if (args.Length != 0 && !verify && !atLogin) return 2;
            try
            {
                // 验收时不触碰用户数据、桌面图标或正在运行的实例。
                if (verify)
                {
                    var probe = new Companion(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), null);
                    probe.ConfigureStartup(() => false, enabled => { }, true);
                    var handle = new WindowInteropHelper(probe).EnsureHandle();
                    bool valid = handle != IntPtr.Zero && !probe.ShowActivated && !probe.IsVisible;
                    probe.Close();
                    return valid ? 0 : 3;
                }
                bool created;
                using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName, out created))
                {
                    if (!created)
                    {
                        if (!atLogin) wake.Set();
                        return 0;
                    }
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var pet = new Companion(DataFolder, wake);
                    Configure(pet, "\"" + Assembly.GetExecutingAssembly().Location + "\" --at-login", atLogin);
                    return app.Run(pet);
                }
            }
            catch (Exception ex)
            {
                if (!verify) MessageBox.Show("奶油蛙启动失败。\n" + ex.Message, "奶油蛙", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
