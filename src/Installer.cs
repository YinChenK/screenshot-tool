using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace StudySnapInstaller
{
    internal static class Program
    {
        private const string AppName = "截图工具";
        private const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\StudySnap";

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--uninstall")
            {
                return Uninstall();
            }
            return Install();
        }

        private static string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
            }
        }

        private static string ExeSource
        {
            get
            {
                return Path.Combine(
                    Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "StudySnap.exe");
            }
        }

        private static int Install()
        {
            try
            {
                if (!File.Exists(ExeSource))
                {
                    MessageBox.Show("未找到 StudySnap.exe。\n请把安装程序和 StudySnap.exe 放在同一文件夹里再运行。",
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }

                foreach (Process process in Process.GetProcessesByName("StudySnap"))
                {
                    try { process.Kill(); process.WaitForExit(2000); } catch { }
                }

                Directory.CreateDirectory(InstallDir);
                string destExe = Path.Combine(InstallDir, "StudySnap.exe");
                File.Copy(ExeSource, destExe, true);

                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
                    destExe);
                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"),
                    destExe);

                string setupPath = Assembly.GetExecutingAssembly().Location;
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    key.SetValue("DisplayName", AppName);
                    key.SetValue("DisplayVersion", "1.0.0");
                    key.SetValue("DisplayIcon", destExe);
                    key.SetValue("UninstallString", "\"" + setupPath + "\" --uninstall");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    key.SetValue("Publisher", "StudySnap");
                }

                if (MessageBox.Show(
                        "安装完成！\n\n安装位置：" + InstallDir +
                        "\n已创建开始菜单和桌面快捷方式。\n\n现在启动" + AppName + "吗？",
                        AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    Process.Start(destExe);
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("安装失败：" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object link = shell.GetType().InvokeMember("CreateShortcut",
                BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            link.GetType().InvokeMember("TargetPath",
                BindingFlags.SetProperty, null, link, new object[] { targetExe });
            link.GetType().InvokeMember("WorkingDirectory",
                BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(targetExe) });
            link.GetType().InvokeMember("Description",
                BindingFlags.SetProperty, null, link, new object[] { "截图工具：框选屏幕区域，钉在桌面最顶层查看" });
            link.GetType().InvokeMember("Save",
                BindingFlags.InvokeMethod, null, link, null);
        }

        private static int Uninstall()
        {
            try
            {
                foreach (Process process in Process.GetProcessesByName("StudySnap"))
                {
                    try { process.Kill(); process.WaitForExit(2000); } catch { }
                }

                string[] links = new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk")
                };
                foreach (string link in links)
                {
                    try { File.Delete(link); } catch { }
                }

                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
                try { Directory.Delete(InstallDir, true); } catch { }

                MessageBox.Show("已卸载" + AppName + "。", AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("卸载失败：" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
