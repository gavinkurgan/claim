using UnityEngine;
using Vaultbreakers.Core.Save;
using Vaultbreakers.Runtime.Save;

namespace Vaultbreakers.Runtime.Platform
{
    /// <summary>
    /// Every platform difference goes behind this interface, chosen once at boot. Gameplay code never contains
    /// #if UNITY_SWITCH — only implementations of this interface do. Keeps the ifdef surface to ~3 files.
    /// </summary>
    public interface IPlatformServices
    {
        string PlatformName { get; }
        ISaveStorage CreateSaveStorage();
        void UnlockAchievement(string id);
        bool SupportsMouse { get; }
        int MaxLocalPlayers { get; }
    }

    public static class PlatformInfo
    {
#if UNITY_SWITCH
        public const bool IsSwitch = true;
        public const int TargetFrameRate = 30; // turn-based: a locked, stable 30 beats an unstable 60
#else
        public const bool IsSwitch = false;
        public const int TargetFrameRate = 60;
#endif
    }

    public static class PlatformServicesFactory
    {
        public static IPlatformServices Create()
        {
#if UNITY_SWITCH && !UNITY_EDITOR
            return new SwitchPlatformServices();
#else
            return new DesktopPlatformServices();
#endif
        }
    }

    public sealed class DesktopPlatformServices : IPlatformServices
    {
        public string PlatformName => "Desktop";
        public ISaveStorage CreateSaveStorage() => new FileSaveStorage();
        public void UnlockAchievement(string id) => Debug.Log($"[Achievement] {id}"); // Steamworks.NET / Facepunch later
        public bool SupportsMouse => true;
        public int MaxLocalPlayers => 6;
    }

#if UNITY_SWITCH
    public sealed class SwitchPlatformServices : IPlatformServices
    {
        public string PlatformName => "Switch";
        public ISaveStorage CreateSaveStorage() => new SwitchSaveStorage();
        public void UnlockAchievement(string id) { } // Switch has no achievement system
        public bool SupportsMouse => false;
        public int MaxLocalPlayers => 6; // controller applet allows up to 8; our UI is designed for 6
    }
#endif
}
