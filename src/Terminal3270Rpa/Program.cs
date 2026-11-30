using Terminal3270Rpa.Config;
using Terminal3270Rpa.UI;

namespace Terminal3270Rpa;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var config = new AppConfig();
        Application.Run(new MainForm(config));
    }
}
