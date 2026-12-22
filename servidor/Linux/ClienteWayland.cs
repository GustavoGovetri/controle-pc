using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ControlePC;

/// <summary>
/// Pergunta ao compositor qual é o mapa do teclado em uso (br, us, dvorak...). Fala o protocolo do Wayland direto no
/// socket: é um pedido só, e a biblioteca oficial não se deixa chamar por C#.
/// </summary>
static unsafe class ClienteWayland
{
    const uint Display = 1, Registro = 2, Assento = 3, Teclado = 4;

    /// <exception cref="IOException">Sem compositor, ou resposta inesperada.</exception>
    public static string LerMapaDoTeclado()
    {
        var nome = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } w ? w : "wayland-0";
        var caminho = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "", nome);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 2000 };
        try { socket.Connect(new UnixDomainSocketEndPoint(caminho)); }
        catch (SocketException e) { throw new IOException($"Sem resposta do Wayland em {caminho}: {e.Message}"); }

        socket.Send(Mensagem(Display, 1, Registro)); // wl_display.get_registry
        var dados = new byte[64 * 1024];
        var usados = 0;
        var arquivos = new Queue<int>();
        try
        {
            while (true)
            {
                usados += Receber(socket, dados.AsSpan(usados), arquivos);
                var inicio = 0;
                while (usados - inicio >= 8)
                {
                    var objeto = Ler(dados, inicio);
                    var tamanho = (int)(Ler(dados, inicio + 4) >> 16);
                    var tipo = Ler(dados, inicio + 4) & 0xFFFF;
                    if (tamanho < 8) throw new IOException("Resposta inválida do Wayland.");
                    if (usados - inicio < tamanho) break;
                    var corpo = dados.AsSpan(inicio + 8, tamanho - 8);
                    inicio += tamanho;

                    if (objeto == Display && tipo == 0) throw new IOException("O Wayland recusou o pedido.");
                    // wl_registry.global: número, interface, versão
                    if (objeto == Registro && tipo == 0 && corpo.Length >= 20 && corpo[8..].StartsWith("wl_seat\0"u8))
                    {
                        // wl_registry.bind leva também a interface e a versão do objeto novo.
                        socket.Send(Mensagem(Registro, 0, Ler(corpo, 0), 8, 0x735F6C77, 0x00746165, 1, Assento));
                        socket.Send(Mensagem(Assento, 1, Teclado)); // wl_seat.get_keyboard
                    }
                    if (objeto == Teclado && tipo == 0) // wl_keyboard.keymap: formato, [arquivo], tamanho
                    {
                        if (Ler(corpo, 0) != 1 || !arquivos.TryDequeue(out var fd)) throw new IOException("O Wayland não informou o teclado.");
                        using var arquivo = new SafeFileHandle(fd, ownsHandle: true);
                        return LerTexto(arquivo, (int)Ler(corpo, 4));
                    }
                }
                dados.AsSpan(inicio, usados - inicio).CopyTo(dados);
                usados -= inicio;
            }
        }
        finally { while (arquivos.TryDequeue(out var fd)) new SafeFileHandle(fd, ownsHandle: true).Dispose(); }
    }

    static uint Ler(ReadOnlySpan<byte> dados, int posicao) => BinaryPrimitives.ReadUInt32LittleEndian(dados[posicao..]);

    static byte[] Mensagem(uint objeto, uint tipo, params uint[] argumentos)
    {
        uint[] m = [objeto, (uint)(8 + argumentos.Length * 4) << 16 | tipo, .. argumentos];
        return MemoryMarshal.AsBytes(m.AsSpan()).ToArray();
    }

    static string LerTexto(SafeFileHandle arquivo, int tamanho)
    {
        if (tamanho is <= 0 or > 4 << 20) throw new IOException("Mapa de teclado com tamanho inválido.");
        var texto = new byte[tamanho];
        for (int lido, total = 0; total < tamanho; total += lido)
            if ((lido = RandomAccess.Read(arquivo, texto.AsSpan(total), total)) == 0) break;
        return Encoding.UTF8.GetString(texto).TrimEnd('\0');
    }

    /// <summary>Lê dados e também arquivos abertos, que só vêm por recvmsg.</summary>
    static int Receber(Socket socket, Span<byte> destino, Queue<int> arquivos)
    {
        if (destino.IsEmpty) throw new IOException("Resposta grande demais do Wayland.");
        var controle = stackalloc byte[256];
        nint lidos;
        MsgHdr msg;
        fixed (byte* p = destino)
        {
            var parte = new IoVec { Base = p, Len = (nuint)destino.Length };
            msg = new() { Iov = &parte, IovLen = 1, Control = controle, ControlLen = 256 };
            do lidos = recvmsg((int)socket.Handle, &msg, MSG_CMSG_CLOEXEC);
            while (lidos < 0 && Marshal.GetLastPInvokeError() == EINTR); // um programa auxiliar terminou bem na hora
        }
        if (lidos <= 0) throw new IOException("O Wayland não respondeu.");
        // Cada bloco: tamanho (8 bytes), nível (4), tipo (4) e os números dos arquivos.
        for (nuint i = 0; i + 16 <= msg.ControlLen;)
        {
            var tamanho = *(nuint*)(controle + i);
            if (tamanho < 16 || i + tamanho > msg.ControlLen) break;
            if (*(int*)(controle + i + 8) == SOL_SOCKET && *(int*)(controle + i + 12) == SCM_RIGHTS)
                for (nuint f = 16; f + 4 <= tamanho; f += 4) arquivos.Enqueue(*(int*)(controle + i + f));
            i += (tamanho + 7) & ~(nuint)7;
        }
        return (int)lidos;
    }

    struct IoVec { public byte* Base; public nuint Len; }
    struct MsgHdr { public void* Name; public uint NameLen; public IoVec* Iov; public nuint IovLen; public byte* Control; public nuint ControlLen; public int Flags; }
    const int SOL_SOCKET = 1, SCM_RIGHTS = 1, MSG_CMSG_CLOEXEC = 0x40000000, EINTR = 4;

    [DllImport("libc.so.6", SetLastError = true)] static extern nint recvmsg(int fd, MsgHdr* msg, int opcoes);
}
