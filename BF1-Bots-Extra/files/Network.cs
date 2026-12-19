// The window «Игра по сети» (play with friends) for the bot mod v0.4. Nothing is installed here: the window shows the
// addresses of this PC and starts bf1_no_drm.exe the way PLAY does, the friend's start gets the host's address.
// The AI patch is not used on the network: its own network part is not part of this build.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

// The address rules and the addresses of this PC. The port 25200 is the port the AI patch uses for friends too.
internal static class Friends {
    internal const int Port = 25200;

    // "192.168.1.20" becomes "192.168.1.20:25200"; "192.168.1.20 : 25201" becomes "192.168.1.20:25201". null = not an address.
    internal static string Address(string text) {
        if (text == null) return null;
        Match m = Regex.Match(text.Trim(), "^([0-9]{1,3}(?:\\.[0-9]{1,3}){3})(?:[ \\t]*[:\uFF1A][ \\t]*([0-9]{1,5}))?$");
        if (!m.Success) return null;
        string[] parts = m.Groups[1].Value.Split('.');
        int[] n = new int[4];
        for (int i = 0; i < 4; i++) {
            n[i] = int.Parse(parts[i]);
            if (n[i] > 255) return null;
        }
        if (n[0] == 0 || n[0] == 127 || n[0] >= 224) return null;
        int port = Port;
        if (m.Groups[2].Success) {
            port = int.Parse(m.Groups[2].Value);
            if (port < 1 || port > 65535) return null;
        }
        return n[0] + "." + n[1] + "." + n[2] + "." + n[3] + ":" + port;
    }

    // The IPv4 addresses of this PC, one item per address: "interface name<TAB>ip:25200". Only interfaces that are up;
    // no loopback, no 169.254.x.x, no repeats.
    internal static string[] LocalAddresses() {
        List<string> result = new List<string>();
        HashSet<string> seen = new HashSet<string>();
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces()) {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses) {
                if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                byte[] b = info.Address.GetAddressBytes();
                if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
                string address = info.Address.ToString() + ":" + Port;
                if (!seen.Add(address)) continue;
                result.Add(nic.Name + "\t" + address);
            }
        }
        return result.ToArray();
    }

    // The friend's start: only the -dataPath pair of the host's arguments (the same mods), then the host's address.
    internal static string JoinArguments(string arguments, string address) {
        Match m = Regex.Match(arguments ?? "", "-dataPath\\s+(\"[^\"]*\"|\\S+)");
        string start = m.Success ? "-dataPath " + m.Groups[1].Value + " " : "";
        return start + "-Client.ServerIp " + address;
    }
}

// The window itself: two cards (the host, the friend), and the notes about the mod set that must be the same.
internal sealed class NetworkWindow : DarkWindow {
    readonly SettingsWindow menu;
    readonly int language;
    readonly TextBox friend;

    public NetworkWindow(SettingsWindow menu, int language) : base(false, true) {
        this.menu = menu;
        this.language = language;
        Heading = Say("Игра по сети", "Play over the network", "Jugar en red");
        Subtitle("", null);

        // The host's card: the addresses of this PC, each with its copy button.
        StackPanel host = new StackPanel();
        string[] lines = Friends.LocalAddresses();
        if (lines.Length == 0)
            host.Children.Add(Ui.Margin(Ui.Note(Say("Сеть не найдена: подключите компьютер к сети или к Radmin VPN.",
                "No network found: connect this PC to a network or to Radmin VPN.", "No se encontró red: conecta este PC a una red o a Radmin VPN.")), 0, 0, 0, 8));
        foreach (string line in lines) {
            string[] p = line.Split('\t');
            string address = p[1];
            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button copy = Ui.Button(Say("Копировать", "Copy", "Copiar"), () => Clipboard.SetText(address));
            copy.Width = 110;
            copy.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(copy, Dock.Right);
            row.Children.Add(copy);
            row.Children.Add(Ui.Label(p[0] + ":  " + address));
            host.Children.Add(row);
        }
        host.Children.Add(Ui.Margin(Ui.Note(Say("Дайте другу адрес из той сети, где вы оба (домашняя или Radmin VPN / ZeroTier).",
            "Give your friend the address from the network you both share (home or Radmin VPN / ZeroTier).",
            "Dale a tu amigo la dirección de la red que compartís (la de casa o Radmin VPN / ZeroTier).")), 0, 4, 0, 10));
        Button start = Ui.Primary(Say("Запустить как хозяин", "Start as host", "Iniciar como anfitrión"), () => menu.StartNetwork(null, this));
        start.Height = 40;
        host.Children.Add(start);
        host.Children.Add(Ui.Margin(Ui.Note(Say("Зайдите в карту как обычно. Друг подключается после этого. Если Windows спросит про брандмауэр, разрешите доступ. Radmin VPN она может считать общедоступной сетью: тогда отметьте и её.",
            "Enter the map as usual. The friend connects after that. If Windows asks about the firewall, allow access. It may treat Radmin VPN as a public network: then tick that box too.",
            "Entra en el mapa como siempre. Tu amigo se conecta después. Si Windows pregunta por el cortafuegos, permite el acceso. Puede tratar Radmin VPN como red pública: entonces marca también esa casilla.")), 0, 8, 0, 0));

        // The friend's card: the host's address, remembered in menu.ini.
        StackPanel joinBody = new StackPanel();
        friend = Ui.Field(menu.FriendAddress, false);
        friend.Height = 34;
        friend.FontSize = 14;
        friend.VerticalContentAlignment = VerticalAlignment.Center;
        joinBody.Children.Add(friend);
        joinBody.Children.Add(Ui.Margin(Ui.Note(Say("например 192.168.1.20 или 192.168.1.20:25200",
            "for example 192.168.1.20 or 192.168.1.20:25200", "por ejemplo 192.168.1.20 o 192.168.1.20:25200")), 0, 4, 0, 10));
        Button join = Ui.Primary(Say("Подключиться", "Connect", "Conectar"), Join);
        join.Height = 40;
        joinBody.Children.Add(join);

        Grid cards = Ui.Columns(1, 1);
        cards.Margin = new Thickness(12, 12, 12, 0);
        cards.Children.Add(Ui.At(Ui.Margin(Ui.Card(Say("Я хозяин", "I am the host", "Soy el anfitrión"), host), 0, 0, 8, 0), 0));
        cards.Children.Add(Ui.At(Ui.Margin(Ui.Card(Say("Подключиться к другу", "Connect to a friend", "Conectar con un amigo"), joinBody), 8, 0, 0, 0), 1));

        Options options = menu.CurrentOptions();
        string set = options.NeedsMods ? options.Code : Say("без модов", "no mods", "sin mods");
        TextBlock sets = Ui.Note(Say("Набор модов: ", "Mod set: ", "Conjunto de mods: ") + set
            + Say(". У друга должен быть такой же: те же галочки и те же настройки оружия и техники.",
                ". The friend must have the same: the same ticks and the same weapon and vehicle settings.",
                ". El amigo debe tener el mismo: las mismas casillas y los mismos ajustes de armas y vehículos."));
        TextBlock warn = Ui.Note(Say("Каждому нужна своя купленная Battlefield 1, та же версия игры и бот-мод v0.4. ИИ-патч по сети не работает. На серверы EA с этим не заходить.",
            "Each player needs their own bought Battlefield 1, the same game version and bot mod v0.4. The AI patch does not work over the network. Do not join EA servers with this.",
            "Cada uno necesita su Battlefield 1 comprado, la misma versión del juego y el mod de bots v0.4. El parche de IA no funciona en red. No entres con esto a servidores de EA."));

        GrowStack body = new GrowStack { Width = 780 };
        body.Add(cards).Add(Ui.Margin(sets, 12, 10, 12, 0)).Add(Ui.Margin(warn, 12, 4, 12, 12));
        Body = body;
    }

    string Say(string ru, string en, string es) { return language == 0 ? ru : language == 1 ? en : es; }

    // The friend's address: checked, remembered in menu.ini, then the game starts with it.
    void Join() {
        string address = Friends.Address(friend.Text);
        if (address == null) {
            Dialog.Show(this, Say("Адрес не подходит. Нужен IPv4 вида 192.168.1.20 или 192.168.1.20:25200.",
                "The address does not fit. Use an IPv4 like 192.168.1.20 or 192.168.1.20:25200.",
                "La dirección no sirve. Usa una IPv4 como 192.168.1.20 o 192.168.1.20:25200."), "BF1 Bots Extra", DialogKind.Warning);
            return;
        }
        menu.SaveFriend(friend.Text.Trim());
        menu.StartNetwork(address, this);
    }
}
