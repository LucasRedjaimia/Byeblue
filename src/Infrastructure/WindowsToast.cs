using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace WinCrashDoctor
{
    /// <summary>
    /// Windows 10/11 notifications. Unlike the balloons of a tray icon, they wait in the notification centre when
    /// "do not disturb" is on, which Windows turns on by itself during games.
    /// A click opens a byeblue: link, so it works long after the banner is gone. The WinRT types are reached by
    /// reflection: no extra library, and an older Windows simply gets the balloon.
    /// </summary>
    internal static class WindowsToast
    {
        private const string AppId = "Byeblue.Sentinel";
        private const string AppKey = @"Software\Classes\AppUserModelId\" + AppId;
        private const string LinkKey = @"Software\Classes\byeblue";
        public const string OpenArg = "--open";
        private const string LinkPrefix = "byeblue:";

        /// <summary>Name, icon and link of the notifications, for this Windows user. Called at each start: the exe may have moved.</summary>
        public static void Register()
        {
            try
            {
                string exe = Elevation.ExePath;
                string icon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DumpFinder", "notification.png");
                if (!File.Exists(icon))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(icon));
                    using (Icon i = Icon.ExtractAssociatedIcon(exe))
                    using (Bitmap b = i.ToBitmap()) b.Save(icon, ImageFormat.Png);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(AppKey))
                {
                    k.SetValue("DisplayName", "Byeblue");
                    k.SetValue("IconUri", icon);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(LinkKey))
                {
                    k.SetValue("", "URL:Byeblue");
                    k.SetValue("URL Protocol", "");
                    using (RegistryKey c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" " + OpenArg + " \"%1\"");
                }
            }
            catch (Exception ex) { Log.Warn(ex, "Toast registration"); }
        }

        public static void Unregister()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(AppKey, false);
                Registry.CurrentUser.DeleteSubKeyTree(LinkKey, false);
            }
            catch (Exception ex) { Log.Warn(ex, "Toast registration"); }
        }

        /// <summary>False when Windows cannot show it: the caller then uses a balloon.</summary>
        public static bool Show(string title, string message, string navCommand)
        {
            try
            {
                Type manager = WinRt("Windows.UI.Notifications.ToastNotificationManager", "Windows.UI.Notifications");
                Type toastType = WinRt("Windows.UI.Notifications.ToastNotification", "Windows.UI.Notifications");
                Type notifierType = WinRt("Windows.UI.Notifications.ToastNotifier", "Windows.UI.Notifications");
                Type xmlType = WinRt("Windows.Data.Xml.Dom.XmlDocument", "Windows.Data.Xml.Dom");
                if (manager == null || toastType == null || notifierType == null || xmlType == null) return false;

                object xml = Activator.CreateInstance(xmlType);
                xmlType.GetMethod("LoadXml", new[] { typeof(string) }).Invoke(xml, new object[] { Xml(title, message, navCommand) });
                object toast = Activator.CreateInstance(toastType, xml);
                object notifier = manager.GetMethod("CreateToastNotifier", new[] { typeof(string) }).Invoke(null, new object[] { AppId });
                notifierType.GetMethod("Show", new[] { toastType }).Invoke(notifier, new[] { toast });
                return true;
            }
            catch (Exception ex) { Log.Warn(ex, "Toast"); return false; }
        }

        private static Type WinRt(string type, string ns)
        {
            return Type.GetType(type + ", " + ns + ", ContentType=WindowsRuntime", false);
        }

        internal static string Xml(string title, string message, string navCommand)
        {
            return "<toast activationType=\"protocol\" launch=\"" + SecurityElement.Escape(LinkFor(navCommand)) + "\"><visual><binding template=\"ToastGeneric\"><text>"
                + SecurityElement.Escape(title) + "</text><text>" + SecurityElement.Escape(message) + "</text></binding></visual></toast>";
        }

        internal static string LinkFor(string navCommand)
        {
            return LinkPrefix + Uri.EscapeDataString(navCommand ?? "nav:home");
        }

        /// <summary>
        /// Command of a byeblue: link, or null. Any web page can open such a link: only in-app navigation is accepted,
        /// it shows a page and never changes anything.
        /// </summary>
        internal static string CommandOf(string link)
        {
            if (link == null || link.Length > 2000 || !link.StartsWith(LinkPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            string cmd = Uri.UnescapeDataString(link.Substring(LinkPrefix.Length));
            return cmd.StartsWith("nav:", StringComparison.Ordinal) ? cmd : null;
        }
    }
}
