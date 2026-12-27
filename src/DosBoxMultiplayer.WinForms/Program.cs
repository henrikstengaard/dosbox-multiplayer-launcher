using System;
using System.Windows.Forms;
using DosBoxMultiplayer.Core;

namespace DosBoxMultiplayer.WinForms
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                bool portable = args.Length == 1 && args[0] == "--portable";
                if (args.Length != 0 && !portable)
                    throw new ArgumentException("Usage: DosBoxMultiplayer.exe [--portable]");
                Application.Run(new MainForm(new DataStore(DataStore.GetDataDirectory(portable))));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "DOSBox Multiplayer Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
