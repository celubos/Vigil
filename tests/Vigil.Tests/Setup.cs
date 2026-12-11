using System.Runtime.CompilerServices;
using Vigil.Core;

[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Vigil.Tests;

internal static class Setup
{
    internal static readonly string Data = Path.Combine(Path.GetTempPath(), "vigil-unit-" + Environment.ProcessId);

    [ModuleInitializer]
    internal static void Init()
    {
        Directory.CreateDirectory(Data);
        Environment.SetEnvironmentVariable("VIGIL_DATA", Data);
        Environment.SetEnvironmentVariable("VIGIL_TEST", "1");
    }

    internal static bool Scratch => Paths.DataDir == Data;
}
