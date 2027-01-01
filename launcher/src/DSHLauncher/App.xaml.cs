using System.Windows;

namespace DSHLauncher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        PclAnim.Register();
        base.OnStartup(e);
    }
}
