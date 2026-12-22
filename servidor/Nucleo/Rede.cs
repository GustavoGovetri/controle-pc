using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ControlePC;

static class Rede
{
    /// <summary>Endereços IPv4 deste PC com o índice da placa; o da rede de casa vem primeiro.</summary>
    public static List<(IPAddress Ip, int Placa)> Enderecos()
    {
        var principal = SaidaParaInternet();
        return
        [.. from placa in NetworkInterface.GetAllNetworkInterfaces()
            where placa.OperationalStatus == OperationalStatus.Up
               && placa.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
               && placa.Supports(NetworkInterfaceComponent.IPv4)
            let ip = placa.GetIPProperties()
            let temRoteador = ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
            from endereco in ip.UnicastAddresses
            where endereco.Address.AddressFamily == AddressFamily.InterNetwork && !endereco.Address.ToString().StartsWith("169.254.")
            // VPNs como Radmin e Hamachi também têm roteador, mas usam faixas que não são de rede local.
            orderby temRoteador && RedeLocal(endereco.Address) descending, endereco.Address.Equals(principal) descending
            select (endereco.Address, ip.GetIPv4Properties().Index)];
    }

    public static bool RedeLocal(IPAddress ip) =>
        ip.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..];

    // "Conectar" um socket UDP não envia nada; só faz o Windows escolher a placa de saída.
    static IPAddress? SaidaParaInternet()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("192.0.2.1", 9);
            return (s.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException) { return null; }
    }

    /// <summary>
    /// Só aceita quem está na rede de casa. A regra de "rede local" do firewall inclui VPNs como a Radmin, onde
    /// pode haver gente de fora.
    /// </summary>
    public static bool Aceita(IPEndPoint? daqui, IPEndPoint? deLa) =>
        daqui is not null && deLa is not null && (IPAddress.IsLoopback(deLa.Address) || RedeLocal(daqui.Address) && RedeLocal(deLa.Address));

    /// <summary>Conteúdo do QR code: endereço, nome e senha. Quem vê a tela do PC não precisa digitar nada.</summary>
    public static string Convite(string endereco, int porta, string nome, string senha) =>
        $"controlepc://{endereco}:{porta}?name={Uri.EscapeDataString(nome)}&senha={Uri.EscapeDataString(senha)}";
}
