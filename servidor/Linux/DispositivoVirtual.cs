using System.Runtime.InteropServices;

namespace ControlePC;

/// <summary>
/// Um mouse ou teclado criado no kernel (/dev/uinput). Para o Wayland é como se estivesse ligado na USB, então vale em
/// qualquer janela, inclusive no pedido de senha de administrador e na tela de bloqueio.
/// </summary>
sealed class DispositivoVirtual : IDisposable
{
    public const ushort EV_SYN = 0, EV_KEY = 1, EV_REL = 2;
    readonly int _fd;

    /// <exception cref="InvalidOperationException">Sem permissão ou sem o módulo uinput.</exception>
    public DispositivoVirtual(string nome, ushort produto, IEnumerable<int> teclas, IEnumerable<int> eixos, bool luzDoCaps = false)
    {
        _fd = open("/dev/uinput", O_WRONLY | O_NONBLOCK | O_CLOEXEC);
        if (_fd < 0) throw Erro("abrir /dev/uinput");
        try
        {
            Ajustar(UI_SET_EVBIT, EV_KEY);
            foreach (var t in teclas) Ajustar(UI_SET_KEYBIT, t);
            foreach (var (e, primeiro) in eixos.Select((e, i) => (e, i == 0)))
            {
                if (primeiro) Ajustar(UI_SET_EVBIT, EV_REL);
                Ajustar(UI_SET_RELBIT, e);
            }

            if (luzDoCaps)
            {
                Ajustar(UI_SET_EVBIT, EV_LED);
                Ajustar(UI_SET_LEDBIT, LED_CAPSL);
            }

            // struct uinput_setup: input_id (tipo de barramento, fabricante, produto, versão), nome[80], ff_effects_max
            var dados = new byte[92];
            MemoryMarshal.Cast<byte, ushort>(dados.AsSpan(0, 8))[0] = BUS_VIRTUAL;
            MemoryMarshal.Cast<byte, ushort>(dados.AsSpan(0, 8))[1] = 0x1209;
            MemoryMarshal.Cast<byte, ushort>(dados.AsSpan(0, 8))[2] = produto;
            MemoryMarshal.Cast<byte, ushort>(dados.AsSpan(0, 8))[3] = 1;
            System.Text.Encoding.UTF8.GetBytes(nome, dados.AsSpan(8, 79));
            if (ioctl(_fd, UI_DEV_SETUP, dados) < 0) throw Erro("configurar o dispositivo");
            if (ioctl(_fd, UI_DEV_CREATE, 0) < 0) throw Erro("criar o dispositivo");
        }
        catch
        {
            close(_fd);
            throw;
        }
    }

    void Ajustar(nuint pedido, int valor)
    {
        if (ioctl(_fd, pedido, valor) < 0) throw Erro("configurar o dispositivo");
    }

    static InvalidOperationException Erro(string etapa) =>
        new($"Não foi possível {etapa}: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}");

    /// <summary>Manda os eventos juntos, fechados por um SYN, como um aparelho de verdade.</summary>
    public void Enviar(params (ushort Tipo, int Codigo, int Valor)[] eventos)
    {
        var dados = new InputEvent[eventos.Length + 1]; // o último, todo zero, é o SYN_REPORT
        for (var i = 0; i < eventos.Length; i++)
            dados[i] = new() { type = eventos[i].Tipo, code = (ushort)eventos[i].Codigo, value = eventos[i].Valor };
        write(_fd, dados, dados.Length * Marshal.SizeOf<InputEvent>());
    }

    /// <summary>Nome no sistema ("event17"), para achar o dispositivo no KWin.</summary>
    public string? NomeNoSistema()
    {
        var nome = new byte[64];
        if (ioctl(_fd, UI_GET_SYSNAME_64, nome) < 0) return null;
        var pasta = "/sys/devices/virtual/input/" + System.Text.Encoding.UTF8.GetString(nome).TrimEnd('\0');
        return Directory.Exists(pasta) ? Directory.GetDirectories(pasta, "event*").Select(Path.GetFileName).FirstOrDefault() : null;
    }

    public void Dispose() => close(_fd); // o kernel remove o dispositivo e solta o que estiver pressionado

    [StructLayout(LayoutKind.Sequential)]
    struct InputEvent { public long sec, usec; public ushort type, code; public int value; }

    const int O_WRONLY = 1, O_NONBLOCK = 0x800, O_CLOEXEC = 0x80000;
    const ushort BUS_VIRTUAL = 6;
    const int EV_LED = 0x11, LED_CAPSL = 1;
    // Números de <linux/uinput.h>, iguais em x86-64 e ARM64.
    const nuint UI_DEV_CREATE = 0x5501, UI_DEV_SETUP = 0x405C5503, UI_SET_EVBIT = 0x40045564, UI_SET_KEYBIT = 0x40045565,
        UI_SET_RELBIT = 0x40045566, UI_SET_LEDBIT = 0x40045569, UI_GET_SYSNAME_64 = 0x8040552C;

    [DllImport("libc.so.6", SetLastError = true)] static extern int open(string caminho, int opcoes);
    [DllImport("libc.so.6")] static extern int close(int fd);
    [DllImport("libc.so.6", SetLastError = true)] static extern int ioctl(int fd, nuint pedido, nint valor);
    [DllImport("libc.so.6", SetLastError = true)] static extern int ioctl(int fd, nuint pedido, [In, Out] byte[] dados);
    [DllImport("libc.so.6")] static extern nint write(int fd, [In] InputEvent[] dados, nint tamanho);
}
