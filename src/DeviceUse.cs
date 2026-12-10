using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Capsule
{
    // Which apps are using the microphone or the camera right now, as Windows records it for its own privacy indicator
    // (Settings > Privacy & security). Read only, from the current user's consent store: an app is using a device while
    // its LastUsedTimeStart is set and its LastUsedTimeStop is still 0.
    public static class DeviceUse
    {
        const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

        public sealed class Now
        {
            public List<string> Microphone = new List<string>();
            public List<string> Camera = new List<string>();
            public bool Any { get { return Microphone.Count > 0 || Camera.Count > 0; } }
        }

        public static Now Read()
        {
            var now = new Now();
            try
            {
                Collect("microphone", now.Microphone);
                Collect("webcam", now.Camera);
            }
            catch (Exception) { }   // no consent store (an old Windows), or it can't be read: nothing in use
            return now;
        }

        static void Collect(string device, List<string> apps)
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(Store + device))
            {
                if (root == null) return;
                foreach (string name in root.GetSubKeyNames())
                {
                    if (name == "NonPackaged")
                    {
                        using (RegistryKey desktop = root.OpenSubKey(name))
                            if (desktop != null)
                                foreach (string app in desktop.GetSubKeyNames()) Check(desktop, app, apps);
                    }
                    else Check(root, name, apps);
                }
            }
        }

        static void Check(RegistryKey parent, string name, List<string> apps)
        {
            using (RegistryKey app = parent.OpenSubKey(name))
            {
                if (app == null) return;
                long start = Long(app.GetValue("LastUsedTimeStart")), stop = Long(app.GetValue("LastUsedTimeStop"));
                if (start <= 0 || stop != 0) return;
                string label = AppName(name);
                if (label != "" && !apps.Contains(label)) apps.Add(label);
            }
        }

        static long Long(object value) { return value is long ? (long)value : value is int ? (int)value : 0; }

        // "C:#Program Files#Zoom#bin#Zoom.exe" → "Zoom"; "Microsoft.WindowsCamera_8wekyb3d8bbwe" → "WindowsCamera".
        internal static string AppName(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (key.Contains("#"))
            {
                string file = key.Substring(key.LastIndexOf('#') + 1);
                return Path.GetFileNameWithoutExtension(file);
            }
            string package = key.Split('_')[0];
            int dot = package.LastIndexOf('.');
            return dot >= 0 ? package.Substring(dot + 1) : package;
        }
    }
}
