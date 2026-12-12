using System.Windows;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.DebugView;

public partial class App : Application
{
    MixerService? mixer;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        mixer = new MixerService();
        var vm = new MainViewModel(mixer, Dispatcher);
        new MainWindow(vm, mixer).Show();
        await mixer.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        mixer?.Dispose();
        base.OnExit(e);
    }
}
