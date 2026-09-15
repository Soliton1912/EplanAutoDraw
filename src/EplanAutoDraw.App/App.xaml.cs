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
        var platformBin =
            Environment.GetEnvironmentVariable("EPLAN_BIN_DIR") ??
            @"D:\Eplan\Program Files\EPLAN\Platform\2.9.4\Bin";
        var productBin =
            Environment.GetEnvironmentVariable("EPLAN_VARIANT_BIN_DIR") ??
            @"D:\Eplan\Program Files\EPLAN\Electric P8\2.9.4\Bin";

        var eplanDirs = platformBin + ";" + productBin;
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!currentPath.Contains(platformBin, StringComparison.OrdinalIgnoreCase))
        {
            Environment.SetEnvironmentVariable("PATH", eplanDirs + ";" + currentPath);
        }

        Environment.CurrentDirectory = platformBin;

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var name = new System.Reflection.AssemblyName(args.Name).Name;
            string[] directories =
            {
                platformBin,
                productBin,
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

