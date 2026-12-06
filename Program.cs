namespace EndfieldCloud;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // One instance only: two hosts must not fight over the same WebView2 profile.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\EndfieldCloud.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args));
    }
}
