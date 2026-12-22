using System.Runtime.InteropServices;

namespace ControlePC;

/// <summary>Movimentos, cliques e teclas simulados com SendInput.</summary>
sealed class Entrada
{
    /// <summary>
    /// Só o ajudante (que roda como SYSTEM) consegue: passa para a área de trabalho que está na tela, inclusive a
    /// protegida, onde ficam o pedido de administrador e o bloqueio. Vale para a thread que chama.
    /// </summary>
    public bool SeguirAreaProtegida { get; init; }
    nint _area;

    public void Mover(int dx, int dy)
    {
        Acompanhar();
        // Posição absoluta em vez de relativa: o app já aplica aceleração, e a do Windows somaria outra.
        if (!GetCursorPos(out var p)) return;
        int esquerda = GetSystemMetrics(76), topo = GetSystemMetrics(77), largura = GetSystemMetrics(78), altura = GetSystemMetrics(79);
        var x = Math.Clamp(p.X - esquerda + dx, 0, largura - 1);
        var y = Math.Clamp(p.Y - topo + dy, 0, altura - 1);
        Enviar(Mouse(MOVE | ABSOLUTE | VIRTUALDESK, Normalizar(x, largura), Normalizar(y, altura)));
    }

    // O Windows converte de volta com divisão truncada; arredondar para cima devolve o pixel exato.
    static int Normalizar(int pixel, int tamanho) => (int)((pixel * 65536L + tamanho - 1) / tamanho);

    public void Rolar(int x, int y)
    {
        Acompanhar();
        if (y != 0) Enviar(Mouse(WHEEL, dados: y));
        if (x != 0) Enviar(Mouse(HWHEEL, dados: x));
    }

    public void Botao(string botao, bool apertar)
    {
        Acompanhar();
        // Com os botões invertidos no Windows (canhotos), "left" continua sendo o clique principal.
        if (GetSystemMetrics(SM_SWAPBUTTON) != 0)
            botao = botao switch { "left" => "right", "right" => "left", _ => botao };
        uint baixo = botao switch { "left" => 0x0002, "right" => 0x0008, _ => 0x0020 };
        Enviar(Mouse(apertar ? baixo : baixo << 1));
    }

    public void Texto(string texto)
    {
        Acompanhar();
        var eventos = new List<INPUT>(texto.Length * 2);
        foreach (var c in texto)
        {
            if (c == '\r') continue;
            if (c is '\n' or '\t')
            {
                var tecla = Teclado.Codigos[c == '\n' ? "enter" : "tab"];
                eventos.Add(Tecla(tecla, true));
                eventos.Add(Tecla(tecla, false));
                continue;
            }
            eventos.Add(Unicode(c, 0));
            eventos.Add(Unicode(c, KEYUP));
        }
        Enviar([.. eventos]);
    }

    public void Teclas(IReadOnlyList<ushort> codigos)
    {
        Acompanhar();
        Enviar([.. codigos.Select(c => Tecla(c, true)), .. codigos.Reverse().Select(c => Tecla(c, false))]);
    }

    void Acompanhar()
    {
        if (!SeguirAreaProtegida) return;
        var atual = OpenInputDesktop(0, false, GENERIC_ALL);
        if (atual == 0) return;
        if (SetThreadDesktop(atual)) (atual, _area) = (_area, atual);
        if (atual != 0) CloseDesktop(atual);
    }

    /// <summary>O Windows não deixa um programa comum abrir a área protegida; é assim que se sabe que ela está na tela.</summary>
    public static bool AreaProtegidaNaTela()
    {
        var area = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
        if (area == 0) return Marshal.GetLastPInvokeError() == 5;
        CloseDesktop(area);
        return false;
    }

    static void Enviar(params INPUT[] eventos)
    {
        if (eventos.Length > 0) SendInput((uint)eventos.Length, eventos, Marshal.SizeOf<INPUT>());
    }

    static INPUT Mouse(uint flags, int x = 0, int y = 0, int dados = 0) => new()
    {
        type = 0,
        u = new() { mi = new() { dx = x, dy = y, mouseData = dados, dwFlags = flags } },
    };

    static INPUT Tecla(ushort codigo, bool apertar) => new()
    {
        type = 1,
        u = new()
        {
            ki = new()
            {
                wVk = codigo,
                wScan = (ushort)MapVirtualKey(codigo, 0),
                dwFlags = (apertar ? 0 : KEYUP) | (Teclado.Estendida(codigo) ? EXTENDEDKEY : 0),
            },
        },
    };

    static INPUT Unicode(char c, uint flags) => new()
    {
        type = 1,
        u = new() { ki = new() { wScan = c, dwFlags = UNICODE | flags } },
    };

    const uint MOVE = 0x0001, WHEEL = 0x0800, HWHEEL = 0x1000, VIRTUALDESK = 0x4000, ABSOLUTE = 0x8000;
    const uint EXTENDEDKEY = 0x0001, KEYUP = 0x0002, UNICODE = 0x0004;
    const uint GENERIC_ALL = 0x10000000, DESKTOP_READOBJECTS = 0x0001;
    const int SM_SWAPBUTTON = 23;

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public UNIAO u; }

    [StructLayout(LayoutKind.Explicit)]
    struct UNIAO { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public nuint dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nuint dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] eventos, int tamanho);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int indice);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint codigo, uint tipo);
    [DllImport("user32.dll", SetLastError = true)] static extern nint OpenInputDesktop(uint opcoes, bool herdar, uint acesso);
    [DllImport("user32.dll")] static extern bool SetThreadDesktop(nint area);
    [DllImport("user32.dll")] static extern bool CloseDesktop(nint area);
}
