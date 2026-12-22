using System.Net;
using System.Runtime.InteropServices;

namespace ControlePC;

/// <summary>Anuncia o PC na rede com o mDNS do próprio Windows, para o app achá-lo sozinho.</summary>
sealed class Anuncio : IDisposable
{
    const uint DNS_REQUEST_PENDING = 9506;

    // O Windows chama de volta depois que Registrar termina; a referência impede o coletor de lixo de removê-la.
    readonly Retorno _retorno;
    nint _instancia;
    uint _placa;

    public Anuncio() => _retorno = (_, _, copia) => { if (copia != 0) DnsServiceFreeInstance(copia); };

    public bool Registrar(string nome, IPAddress ip, int placa, int porta)
    {
        Cancelar();
        // O ponto separa os níveis do nome DNS; dentro do nome do PC ele precisa de escape.
        var servico = $"{nome.Replace("\\", "\\\\").Replace(".", "\\.")}._controlepc._tcp.local";
        var endereco = BitConverter.ToUInt32([.. ip.GetAddressBytes().Reverse()]);
        _instancia = DnsServiceConstructInstance(servico, $"{Dns.GetHostName()}.local", ref endereco, 0, (ushort)porta, 0, 0, 0, 0, 0);
        _placa = (uint)placa;
        return _instancia != 0 && Pedir(DnsServiceRegister);
    }

    public void Cancelar()
    {
        if (_instancia == 0) return;
        Pedir(DnsServiceDeRegister);
        DnsServiceFreeInstance(_instancia);
        _instancia = 0;
    }

    bool Pedir(Func<PEDIDO, nint, uint> funcao) => funcao(new()
    {
        Version = 1,
        InterfaceIndex = _placa,
        pServiceInstance = _instancia,
        pRegisterCompletionCallback = Marshal.GetFunctionPointerForDelegate(_retorno),
    }, 0) == DNS_REQUEST_PENDING;

    public void Dispose() => Cancelar();

    delegate void Retorno(uint status, nint contexto, nint instancia);

    static uint DnsServiceRegister(PEDIDO p, nint cancelar) => Registrar(ref p, cancelar);
    static uint DnsServiceDeRegister(PEDIDO p, nint cancelar) => Desregistrar(ref p, cancelar);

    [StructLayout(LayoutKind.Sequential)]
    struct PEDIDO
    {
        public uint Version, InterfaceIndex;
        public nint pServiceInstance, pRegisterCompletionCallback, pQueryContext, hCredentials;
        public int unicastEnabled;
    }

    [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
    static extern nint DnsServiceConstructInstance(string servico, string maquina, ref uint ip4, nint ip6,
        ushort porta, ushort prioridade, ushort peso, uint propriedades, nint chaves, nint valores);
    [DllImport("dnsapi.dll")] static extern void DnsServiceFreeInstance(nint instancia);
    [DllImport("dnsapi.dll", EntryPoint = "DnsServiceRegister")] static extern uint Registrar(ref PEDIDO pedido, nint cancelar);
    [DllImport("dnsapi.dll", EntryPoint = "DnsServiceDeRegister")] static extern uint Desregistrar(ref PEDIDO pedido, nint cancelar);
}
