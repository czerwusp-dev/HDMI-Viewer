using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace HdmiViewer
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            Application.Run(new MainForm());
        }

        static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            MessageBox.Show("Wystąpił nieoczekiwany błąd:\n\n" + e.Exception, AppInfo.Name + " – błąd",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static class AppInfo
    {
        public const string Name = "HDMI Viewer";

        static string version;

        /// <summary>Wersja z pliku VERSION (wkompilowana jako AssemblyInformationalVersion).</summary>
        public static string Version
        {
            get
            {
                if (version == null)
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    object[] attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                    if (attrs.Length > 0) version = ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion;
                    else version = asm.GetName().Version.ToString(3);
                }
                return version;
            }
        }
    }
}
