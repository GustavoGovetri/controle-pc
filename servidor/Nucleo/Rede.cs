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
    /// pode haver gente de fora. Recusa também este próprio PC: um programa daqui consegue ler a senha no config.json, e
    /// pelo ajudante responderia aos pedidos de administrador.
    /// </summary>
    /// <param name="destePc">Endereços deste PC; ver <see cref="TodosOsEnderecos"/>.</param>
    /// <param name="aceitarLoopback">Só para testes, em que o "celular" roda neste PC.</param>
    public static bool Aceita(IPEndPoint? daqui, IPEndPoint? deLa, IEnumerable<IPAddress> destePc, bool aceitarLoopback = false)
    {
        if (daqui is null || deLa is null) return false;
        if (IPAddress.IsLoopback(deLa.Address)) return aceitarLoopback;
        return RedeLocal(daqui.Address) && RedeLocal(deLa.Address) && !destePc.Contains(deLa.Address);
    }

    /// <summary>
    /// Todo IPv4 deste PC, sem os filtros de <see cref="Enderecos"/>: aqui um endereço esquecido seria uma brecha.
    /// Consulta as placas só quando é percorrido, e de novo a cada vez, porque os endereços mudam.
    /// </summary>
    public static IEnumerable<IPAddress> TodosOsEnderecos() =>
        from placa in NetworkInterface.GetAllNetworkInterfaces()
        from endereco in placa.GetIPProperties().UnicastAddresses
        where endereco.Address.AddressFamily == AddressFamily.InterNetwork
        select endereco.Address;

    /// <summary>Conteúdo do QR code: endereço, nome e senha. Quem vê a tela do PC não precisa digitar nada.</summary>
    public static string Convite(string endereco, int porta, string nome, string senha) =>
        $"controlepc://{endereco}:{porta}?name={Uri.EscapeDataString(nome)}&senha={Uri.EscapeDataString(senha)}";
}
