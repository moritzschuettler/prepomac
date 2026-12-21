// PrePoMax for macOS - the main menu of a form in the menu bar of macOS. A WinForms form shows its menu strip inside the
// window; on a Mac the menu belongs at the top of the screen. The items of the menu strip stay what they are - the code
// of PrePoMax enables, checks and clicks them - and the menu bar mirrors them: a menu is filled again from its items
// each time it opens, after the opening event of the item that lets PrePoMax update them.

using Avalonia.Controls;

namespace System.Windows.Forms
{
    internal static class NativeMenuBridge
    {
        // PPM_NATIVE_MENU=0 leaves the menu in the window
        public static void Attach(Form form, Window window)
        {
            if (!OperatingSystem.IsMacOS() || CompatApplication.IsHeadless) return;
            if (Environment.GetEnvironmentVariable("PPM_NATIVE_MENU") == "0") return;
            MenuStrip strip = form.MainMenuStrip;
            if (strip == null || window == null || NativeMenu.GetMenu(window) != null) return;
            try
            {
                NativeMenu menu = new NativeMenu();
                Fill(menu, strip.Items);
                // The code of PrePoMax turns whole menus on and off with the view it shows
                foreach (ToolStripItem item in strip.Items.List)
                {
                    EventHandler refill = (s, e) => Toolkit.OnUiThread(() => Fill(menu, strip.Items));
                    item.EnabledChanged += refill;
                    item.VisibleChanged += refill;
                }
                NativeMenu.SetMenu(window, menu);
                // macOS shows the menu of a window when the window becomes the active one. The strip keeps its items
                // and their shortcuts and gives up its place in the window only when its menus are seen in the menu
                // bar, so the form is never without a menu
                EventHandler confirm = null;
                confirm = (s, e) => Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                {
                    if (!strip.Visible || !window.IsActive) return;
                    System.Collections.Generic.List<string> titles = MacPanels.MainMenuTitles();
                    foreach (ToolStripItem item in strip.Items.List)
                        if (item is ToolStripMenuItem && item.VisibleSelf && !titles.Contains(Clean(item.Text))) return;
                    strip.Visible = false;
                    window.Activated -= confirm;
                }, TimeSpan.FromSeconds(0.3));
                window.Activated += confirm;
                confirm(window, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("The menu could not be moved to the menu bar: " + ex.Message);
            }
        }
        private static void Fill(NativeMenu menu, ToolStripItemCollection items)
        {
            menu.Items.Clear();
            bool separatorPending = false;
            foreach (ToolStripItem item in items.List)
            {
                if (!item.VisibleSelf) continue;
                if (item is ToolStripSeparator)
                {
                    // No separator first, last or twice in a row, as hidden items leave them behind
                    separatorPending = menu.Items.Count > 0;
                    continue;
                }
                if (!(item is ToolStripMenuItem source)) continue;
                if (separatorPending) menu.Items.Add(new NativeMenuItemSeparator());
                separatorPending = false;
                //
                NativeMenuItem target = new NativeMenuItem(Clean(source.Text)) { IsEnabled = source.EnabledSelf };
                if (source.HasDropDownItems)
                {
                    NativeMenu sub = new NativeMenu();
                    Fill(sub, source.DropDownItems);
                    EventHandler<EventArgs> update = (s, e) =>
                    {
                        // A dialog owns the application while it is open; its menus are not updated behind it
                        if (!Application.IsModal) Toolkit.Dispatch(() => source.OnDropDownOpening(EventArgs.Empty));
                        Fill(sub, source.DropDownItems);
                    };
                    sub.NeedsUpdate += update;
                    target.Menu = sub;
                }
                else
                {
                    if (source.Checked || source.CheckOnClick)
                    {
                        target.ToggleType = NativeMenuItemToggleType.CheckBox;
                        target.IsChecked = source.Checked;
                    }
                    target.Click += (s, e) =>
                    {
                        // As the window of the form is disabled under a dialog, so is its menu
                        if (Application.IsModal || !source.EnabledSelf) return;
                        Toolkit.Dispatch(() => source.PerformClick());
                    };
                }
                menu.Items.Add(target);
            }
        }
        private static string Clean(string text)
        {
            return (text ?? "").Replace("&", "");
        }
    }
}
