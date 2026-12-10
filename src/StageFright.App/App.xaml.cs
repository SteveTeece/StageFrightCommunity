namespace StageFright.App;

public partial class App : Application
{
    private const double RestoreWidth = 1024;
    private const double RestoreHeight = 768;

    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        DisplayInfo displayInfo = DeviceDisplay.Current.MainDisplayInfo;
        double density = displayInfo.Density;
        double screenWidth = displayInfo.Width / density;
        double screenHeight = displayInfo.Height / density;

        Window window = new Window(new MainPage())
        {
            Title = "StageFright Community"
        };

#if MACCATALYST
        // The app starts maximised. MAUI has no maximise call on Mac Catalyst, so the
        // window fills the main display; macOS keeps it clear of the menu bar and Dock.
        window.X = 0;
        window.Y = 0;
        window.Width = screenWidth;
        window.Height = screenHeight;
#else
        // A 1024x768 window centred on the display (issue #383). On Windows the app starts
        // maximised (MauiProgram.ConfigureWindowLifecycle), so this is the size it restores
        // to. Math.Max stops a display smaller than the window pushing it off-screen.
        window.X = Math.Max(0, (screenWidth - RestoreWidth) / 2);
        window.Y = Math.Max(0, (screenHeight - RestoreHeight) / 2);
        window.Width = RestoreWidth;
        window.Height = RestoreHeight;
#endif

        return window;
    }
}
