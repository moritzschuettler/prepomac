// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PrePoMax.Forms
{
    // The windows shown at startup must not come in front of an application the user has switched to meanwhile
    public static class ForegroundWindowTools
    {
        // Variables
        [StructLayout(LayoutKind.Sequential)]
        private struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        private static extern bool FlashWindowEx(ref FLASHWINFO flashInfo);
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x0008;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint FLASHW_TRAY = 0x0002;
        private const uint FLASHW_TIMERNOFG = 0x000C;
        private static readonly uint _processId = (uint)Process.GetCurrentProcess().Id;


        // Static methods
        public static IntPtr GetForegroundWindowOfAnotherApplication()
        {
            IntPtr foregroundWindow = GetForegroundWindow();
            if (foregroundWindow == IntPtr.Zero) return IntPtr.Zero;
            //
            uint processId;
            GetWindowThreadProcessId(foregroundWindow, out processId);
            if (processId == _processId) return IntPtr.Zero;
            return foregroundWindow;
        }
        public static bool IsAnotherApplicationInForeground()
        {
            return GetForegroundWindowOfAnotherApplication() != IntPtr.Zero;
        }
        public static void PlaceBehind(IntPtr window, IntPtr windowInFront)
        {
            // A window placed behind a top most window would become top most itself
            if ((GetWindowLong(windowInFront, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0) return;
            //
            SetWindowPos(window, windowInFront, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }
        public static void FlashTaskbarButtonUntilActivated(IntPtr window)
        {
            FLASHWINFO flashInfo = new FLASHWINFO();
            flashInfo.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
            flashInfo.hwnd = window;
            flashInfo.dwFlags = FLASHW_TRAY | FLASHW_TIMERNOFG;
            flashInfo.uCount = uint.MaxValue;
            flashInfo.dwTimeout = 0;
            FlashWindowEx(ref flashInfo);
        }
    }
}
