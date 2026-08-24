using System.Configuration;
using System.Data;
using System.Windows;

namespace EplanAutoDraw.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    static App()
    {
        const string eplanDirs =
            @"C:\Program Files\EPLAN\Platform\2.7.3\Bin;C:\Program Files\EPLAN\Electric P8\2.7.3\Bin";
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!currentPath.Contains(@"EPLAN\Platform\2.7.3\Bin", StringComparison.OrdinalIgnoreCase))
        {
            Environment.SetEnvironmentVariable("PATH", eplanDirs + ";" + currentPath);
        }

        Environment.CurrentDirectory = @"C:\Program Files\EPLAN\Platform\2.7.3\Bin";

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var name = new System.Reflection.AssemblyName(args.Name).Name;
            string[] directories =
            {
                @"C:\Program Files\EPLAN\Platform\2.7.3\Bin",
                @"C:\Program Files\EPLAN\Electric P8\2.7.3\Bin",
                AppContext.BaseDirectory
            };
            foreach (var directory in directories)
            {
                var path = System.IO.Path.Combine(directory, name + ".dll");
                if (System.IO.File.Exists(path))
                {
                    return System.Reflection.Assembly.LoadFrom(path);
                }
            }

            return null;
        };
    }
}

