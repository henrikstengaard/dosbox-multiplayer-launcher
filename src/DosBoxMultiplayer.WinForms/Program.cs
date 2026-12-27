using System;
using System.IO;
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
                DataStore store = new DataStore(DataStore.GetDataDirectory(portable), AppDomain.CurrentDomain.BaseDirectory);
                Directory.CreateDirectory(store.ProfilesDirectory);
                Directory.CreateDirectory(store.Games.DirectoryPath);
                Application.Run(new MainForm(store));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "DOSBox Multiplayer Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
