// Console stand-in for Frosty's message box: the real one needs the Mod Manager window.
using System;
using System.Windows;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace Frosty.Controls {
    public class FrostyMessageBox {
        public static MessageBoxResult Show(string message) { return Show(message, ""); }
        public static MessageBoxResult Show(string message, string title) {
            Console.WriteLine("[Frosty] " + message);
            return MessageBoxResult.OK;
        }
        public static MessageBoxResult Show(string message, string title, MessageBoxButton buttons) { return Show(message, title); }
    }
}
