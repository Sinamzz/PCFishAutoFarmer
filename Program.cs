namespace PCFishAutoFarmer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "--selftest-prices"))
        {
            SelfTest.Run(args[0] == "--selftest-prices");
            return;
        }
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (_, e) => Logger.Write("UI THREAD EXCEPTION: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Logger.Write("UNHANDLED EXCEPTION: " + e.ExceptionObject);
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            try { Logger.Write("FATAL STARTUP ERROR: " + ex); } catch { }
            MessageBox.Show("Fatal startup error: " + ex.Message, "PCFish Auto Farmer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
