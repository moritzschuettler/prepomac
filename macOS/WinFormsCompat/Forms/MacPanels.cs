// PrePoMax for macOS - the file panels of macOS after they close. Avalonia gives a panel with file types an accessory
// view to choose the type with and keeps the panel when it closes; macOS then goes on computing the layout of that
// accessory view on the main thread for as long as the application runs, which takes a seventh of the thread and makes
// the whole window answer late. A closed panel loses its accessory view here and is closed for good.

using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace System.Windows.Forms
{
    internal static class MacPanels
    {
        private const string ObjC = "/usr/lib/libobjc.A.dylib";

        [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr argument);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nint index);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint SendCount(IntPtr receiver, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte SendBool(IntPtr receiver, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte SendBool(IntPtr receiver, IntPtr selector, IntPtr argument);

        // The panels are found among the windows of the application: Avalonia does not hand them out
        private static int ForEachPanel(bool visible, Action<IntPtr> action)
        {
            if (!OperatingSystem.IsMacOS()) return 0;
            int count = 0;
            try
            {
                IntPtr application = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
                IntPtr windows = Send(application, sel_registerName("windows"));
                IntPtr panelClass = objc_getClass("NSSavePanel");
                nint windowCount = SendCount(windows, sel_registerName("count"));
                for (nint i = 0; i < windowCount; i++)
                {
                    IntPtr window = SendIndex(windows, sel_registerName("objectAtIndex:"), i);
                    // An open panel is a save panel too
                    if (SendBool(window, sel_registerName("isKindOfClass:"), panelClass) == 0) continue;
                    if ((SendBool(window, sel_registerName("isVisible")) != 0) != visible) continue;
                    action(window);
                    count++;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("The file panels could not be released: " + ex.Message);
            }
            return count;
        }
        public static int ReleaseClosedPanels()
        {
            return ForEachPanel(false, panel =>
            {
                Send(panel, sel_registerName("setAccessoryView:"), IntPtr.Zero);
                Send(panel, sel_registerName("close"));
            });
        }
        // The menu bar of macOS: the titles of its menus, by which the menu bridge tells that its menu arrived there
        private static IntPtr MainMenu()
        {
            IntPtr application = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            return Send(application, sel_registerName("mainMenu"));
        }
        private static List<(string Title, IntPtr Item)> MenuItems(IntPtr menu)
        {
            List<(string, IntPtr)> items = new List<(string, IntPtr)>();
            if (menu == IntPtr.Zero) return items;
            nint count = SendCount(menu, sel_registerName("numberOfItems"));
            for (nint i = 0; i < count; i++)
            {
                IntPtr item = SendIndex(menu, sel_registerName("itemAtIndex:"), i);
                IntPtr title = Send(item, sel_registerName("title"));
                IntPtr text = title == IntPtr.Zero ? IntPtr.Zero : Send(title, sel_registerName("UTF8String"));
                items.Add((text == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(text), item));
            }
            return items;
        }
        public static List<string> MainMenuTitles()
        {
            List<string> titles = new List<string>();
            if (!OperatingSystem.IsMacOS()) return titles;
            try { foreach (var entry in MenuItems(MainMenu())) titles.Add(entry.Title); }
            catch (Exception ex) { Console.Error.WriteLine("The menu bar could not be read: " + ex.Message); }
            return titles;
        }
        // Test hooks of the automation: the menus of the menu bar with their items, and a click on the item the
        // variable PPM_MENU_CLICK names (File/New), as the menu bar sends it
        public static void DumpMainMenu()
        {
            foreach (var entry in MenuItems(MainMenu()))
            {
                IntPtr sub = Send(entry.Item, sel_registerName("submenu"));
                List<string> names = new List<string>();
                foreach (var item in MenuItems(sub))
                    names.Add(item.Title + (SendBool(item.Item, sel_registerName("isEnabled")) != 0 ? "" : " (off)"));
                Console.Error.WriteLine("[automation] menu bar " + entry.Title + ": " + string.Join(" | ", names));
            }
        }
        public static void ActivateApplication()
        {
            IntPtr application = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            SendIndex(application, sel_registerName("activateIgnoringOtherApps:"), 1);
        }
        public static void ClickMainMenuItem()
        {
            string path = Environment.GetEnvironmentVariable("PPM_MENU_CLICK") ?? "";
            IntPtr menu = MainMenu();
            string[] names = path.Split('/');
            for (int i = 0; i < names.Length; i++)
            {
                var items = MenuItems(menu);
                int index = items.FindIndex(item => item.Title == names[i]);
                if (index < 0) throw new InvalidOperationException("No item " + names[i] + " in the menu bar");
                if (i == names.Length - 1) SendIndex(menu, sel_registerName("performActionForItemAtIndex:"), index);
                else menu = Send(items[index].Item, sel_registerName("submenu"));
            }
            Console.Error.WriteLine("[automation] menu bar item " + path + " clicked");
        }
        // A test hook of the automation: cancels the panels that are open, as their Cancel button does
        public static void CancelOpenPanels()
        {
            int count = ForEachPanel(true, panel => Send(panel, sel_registerName("cancel:"), IntPtr.Zero));
            Console.Error.WriteLine("[automation] " + count + " file panels cancelled");
        }
    }
}
