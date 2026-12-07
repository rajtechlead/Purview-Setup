using System.Windows;

namespace PurviewCopilot.UI;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        FitToWorkArea();
    }

    /// <summary>
    /// Sizes the shell to the usable desktop instead of a fixed 1440x900 window: a smaller laptop
    /// or a scaled display gets a window that fits, and a display that cannot hold the design size
    /// opens maximised rather than off-screen.
    /// </summary>
    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width <= 0 || area.Height <= 0) return;

        MinWidth = System.Math.Min(MinWidth, area.Width);
        MinHeight = System.Math.Min(MinHeight, area.Height);

        var width = System.Math.Min(Width, area.Width * 0.92);
        var height = System.Math.Min(Height, area.Height * 0.92);

        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = width;
        Height = height;
        Left = area.Left + System.Math.Max(0, (area.Width - width) / 2);
        Top = area.Top + System.Math.Max(0, (area.Height - height) / 2);

        if (area.Width < 1200 || area.Height < 760)
        {
            WindowState = WindowState.Maximized;
        }
    }
}
