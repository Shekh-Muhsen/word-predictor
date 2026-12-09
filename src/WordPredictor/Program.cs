namespace WordPredictor;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\WordPredictor.SingleInstance", out bool first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WordPredictor.Show");
        if (!first)
        {
            // Already running: let that copy take the foreground and open its settings.
            AllowSetForegroundWindow(-1);
            showSignal.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        bool minimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        var app = new TrayApp(minimized);

        var sync = SynchronizationContext.Current!;
        var listener = new Thread(() =>
        {
            while (showSignal.WaitOne()) sync.Post(_ => app.BringToFront(), null);
        }) { IsBackground = true };
        listener.Start();

        Application.Run(app);
    }
}
