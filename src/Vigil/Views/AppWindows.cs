using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

internal interface IOpensLock
{
    bool LockAfter { get; }
}

internal static class AppWindows
{
    internal static Window Create(VigilConfig config) =>
        config.HasPin && ConfigStore.PinReadable(config) ? new SettingsWindow(config) : new OnboardingWindow(config);
}
