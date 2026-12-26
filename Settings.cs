using System;
using System.IO;
using UnityEngine;

namespace WTMouseAimFlight
{
    /// <summary>Saved in GameData/WTMouseAimFlight/PluginData/settings.cfg (never in a save or on the server).</summary>
    public static class Settings
    {
        public static KeyCode ToggleKey = KeyCode.P;
        public static KeyCode CursorKey = KeyCode.Tab;
        public static float Sensitivity = 1f;
        public static bool InvertY = false;
        public static float Response = 1f;
        public static float MaxAoA = 20f;
        public static float MaxG = 12f;
        public static bool CameraFollow = true;
        public static float CameraSpeed = 8f;    // higher = tighter
        public static float CameraHeight = 8f;   // degrees the circle sits above the plane
        public static float CircleSize = 44f;    // pixels

        static string FilePath
        {
            get { return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/WTMouseAimFlight/PluginData/settings.cfg"); }
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                ConfigNode file = ConfigNode.Load(FilePath);
                ConfigNode n = file == null ? null : file.GetNode("WTMouseAimFlight");
                if (n == null) return;
                Key(n, "ToggleKey", ref ToggleKey);
                Key(n, "CursorKey", ref CursorKey);
                n.TryGetValue("Sensitivity", ref Sensitivity);
                n.TryGetValue("InvertY", ref InvertY);
                n.TryGetValue("Response", ref Response);
                n.TryGetValue("MaxAoA", ref MaxAoA);
                n.TryGetValue("MaxG", ref MaxG);
                n.TryGetValue("CameraFollow", ref CameraFollow);
                n.TryGetValue("CameraSpeed", ref CameraSpeed);
                n.TryGetValue("CameraHeight", ref CameraHeight);
                n.TryGetValue("CircleSize", ref CircleSize);
            }
            catch (Exception e) { Debug.LogWarning("[WTMouseAimFlight] Could not read settings, using defaults: " + e.Message); }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var file = new ConfigNode();
                ConfigNode n = file.AddNode("WTMouseAimFlight");
                n.AddValue("ToggleKey", ToggleKey.ToString());
                n.AddValue("CursorKey", CursorKey.ToString());
                n.AddValue("Sensitivity", Sensitivity);
                n.AddValue("InvertY", InvertY);
                n.AddValue("Response", Response);
                n.AddValue("MaxAoA", MaxAoA);
                n.AddValue("MaxG", MaxG);
                n.AddValue("CameraFollow", CameraFollow);
                n.AddValue("CameraSpeed", CameraSpeed);
                n.AddValue("CameraHeight", CameraHeight);
                n.AddValue("CircleSize", CircleSize);
                file.Save(FilePath);
            }
            catch (Exception e) { Debug.LogWarning("[WTMouseAimFlight] Could not save settings: " + e.Message); }
        }

        static void Key(ConfigNode n, string name, ref KeyCode key)
        {
            string v = n.GetValue(name);
            if (string.IsNullOrEmpty(v)) return;
            try { key = (KeyCode)Enum.Parse(typeof(KeyCode), v, true); }
            catch (ArgumentException) { Debug.LogWarning("[WTMouseAimFlight] Unknown key '" + v + "' for " + name); }
        }
    }
}
