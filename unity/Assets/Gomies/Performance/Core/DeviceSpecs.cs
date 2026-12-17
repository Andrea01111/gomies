namespace Gomies.Performance
{
    public enum DevicePlatform { Editor, Desktop, Android, IOS }

    /// <summary>
    /// Caractéristiques de l'appareil utiles au choix du palier (lues de SystemInfo/Screen
    /// par DeviceProbe côté Unity ; construites à la main dans les tests).
    /// </summary>
    public struct DeviceSpecs
    {
        public DevicePlatform platform;
        /// <summary>SystemInfo.deviceModel (ex. « iPhone14,2 », « samsung SM-A515F »).</summary>
        public string deviceModel;
        /// <summary>SystemInfo.graphicsDeviceName (ex. « Adreno (TM) 650 », « Mali-G72 »).</summary>
        public string gpuName;
        public int systemMemoryMB;
        public int graphicsMemoryMB;
        public int processorCount;
        /// <summary>SystemInfo.graphicsShaderLevel (30 = GLES 3.0, 35 = ES 3.1/Vulkan/Metal, 45+).</summary>
        public int shaderLevel;
        /// <summary>Petit côté de l'écran en pixels physiques.</summary>
        public int screenShortSide;
    }
}
