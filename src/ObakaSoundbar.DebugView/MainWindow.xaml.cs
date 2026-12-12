using System.Windows;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.DebugView;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm, MixerService mixer)
    {
        InitializeComponent();
        DataContext = vm;
        // 30 Hz while visible, 4 Hz while minimised – the plan's CPU budget.
        StateChanged += (_, _) => mixer.Audio.SampleInterval =
            WindowState == WindowState.Minimized ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromMilliseconds(33);
    }
}
