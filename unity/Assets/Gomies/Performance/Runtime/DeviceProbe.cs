using UnityEngine;

namespace Gomies.Performance
{
    /// <summary>Lit les caractéristiques de l'appareil (SystemInfo, Screen).</summary>
    public static class DeviceProbe
    {
        public static DeviceSpecs Read()
        {
            var platform = Application.isEditor ? DevicePlatform.Editor
                : Application.platform == RuntimePlatform.Android ? DevicePlatform.Android
                : Application.platform == RuntimePlatform.IPhonePlayer ? DevicePlatform.IOS
                : DevicePlatform.Desktop;
            // résolution native (Screen.currentResolution) : Screen.width suit déjà la résolution réduite éventuelle
            var res = Screen.currentResolution;
            int w = res.width > 0 ? res.width : Screen.width, h = res.height > 0 ? res.height : Screen.height;
            return new DeviceSpecs
            {
                platform = platform,
                deviceModel = SystemInfo.deviceModel,
                gpuName = SystemInfo.graphicsDeviceName,
                systemMemoryMB = SystemInfo.systemMemorySize,
                graphicsMemoryMB = SystemInfo.graphicsMemorySize,
                processorCount = SystemInfo.processorCount,
                shaderLevel = SystemInfo.graphicsShaderLevel,
                screenShortSide = Mathf.Min(w, h),
            };
        }

        public static string Describe(DeviceSpecs d) =>
            $"{d.deviceModel} · {d.gpuName} · {d.systemMemoryMB} Mo · {d.processorCount} cœurs · SM {d.shaderLevel} · écran {d.screenShortSide}px";
    }
}
