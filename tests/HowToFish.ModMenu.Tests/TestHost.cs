using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace HowToFish.ModMenu.Tests;

// the plugin is compiled against the game's managed dlls but only the two unity value-math
// assemblies are copied next to the test binary. anything else a reflected signature drags in
// (assembly-csharp, fishnet, other unity modules) is resolved from the install on demand, which
// is cheaper and less fragile than mirroring the plugin's whole reference list here
internal static class TestHost
{
    internal static readonly string ManagedDir = ReadManagedDir();

    [ModuleInitializer]
    internal static void Install()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var simpleName = new AssemblyName(args.Name).Name;
            var path = Path.Combine(ManagedDir, simpleName + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
    }

    private static string ReadManagedDir()
        => typeof(TestHost).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(a => a.Key == "GameManagedDir")
            .Value;
}
