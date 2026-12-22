using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace ControlePC;

sealed class ComputadorLinux : IComputador, IDisposable
{
    const int REL_X = 0, REL_Y = 1, REL_HWHEEL = 6, REL_WHEEL = 8, REL_WHEEL_HI_RES = 11, REL_HWHEEL_HI_RES = 12;
    const int Shift = 42, AltGr = 100, MaximoDigitado = 200;

    // Os comandos de vários celulares e dos controles chegam de threads diferentes.
    readonly Lock _trava = new();
    DispositivoVirtual? _mouse, _teclado;
    long _proximaTentativa, _ultimoBotao;
    int _restoVertical, _restoHorizontal;
    MapaDoTeclado? _mapa;
    (string Texto, uint Idiomas, uint Grupo) _mapaLido;
    long _mapaVence;

    /// <summary>Por que o mouse e o teclado não funcionam; nulo quando estão prontos.</summary>
    public string? Problema { get; private set; } = "ainda não iniciado";

    public ComputadorLinux() => Pronto();

    bool Pronto()
    {
        if (_teclado is not null) return true;
        if (Environment.TickCount64 < _proximaTentativa) return false;
        _proximaTentativa = Environment.TickCount64 + 2000;
        try
        {
            _mouse = new("Controle PC Mouse", 1, [0x110, 0x111, 0x112], [REL_X, REL_Y, REL_HWHEEL, REL_WHEEL, REL_WHEEL_HI_RES, REL_HWHEEL_HI_RES]);
            // Com o alfabeto inteiro o sistema o reconhece como teclado. 116 e 142 são os botões de desligar e suspender.
            _teclado = new("Controle PC Teclado", 2, Enumerable.Range(1, TecladoLinux.UltimaTecla).Except([116, 142]), [], luzDoCaps: true);
            Problema = null;
            _ = TirarAceleracao(_mouse.NomeNoSistema());
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or DllNotFoundException)
        {
            _mouse?.Dispose();
            _mouse = null;
            Problema = e.Message;
            return false;
        }
    }

    // O app já aplica aceleração; a do KDE somaria outra. O KWin leva um instante para enxergar o mouse novo.
    static async Task TirarAceleracao(string? evento)
    {
        for (var i = 0; evento is not null && i < 10; i++)
        {
            await Task.Delay(500);
            if (Comando.Rodar("busctl", "--user", "set-property", "org.kde.KWin", $"/org/kde/KWin/InputDevice/{evento}",
                    "org.kde.KWin.InputDevice", "pointerAccelerationProfileFlat", "b", "true")) return;
        }
    }

    public void Mover(int dx, int dy)
    {
        lock (_trava)
            if (Pronto()) _mouse!.Enviar((DispositivoVirtual.EV_REL, REL_X, dx), (DispositivoVirtual.EV_REL, REL_Y, dy));
    }

    public void Rolar(int x, int y)
    {
        lock (_trava)
        {
            if (!Pronto()) return;
            Eixo(y, REL_WHEEL_HI_RES, REL_WHEEL, ref _restoVertical);
            Eixo(x, REL_HWHEEL_HI_RES, REL_HWHEEL, ref _restoHorizontal);
        }
    }

    // Rolagem fina (120 = um passo) mais o passo inteiro, que programas antigos esperam.
    void Eixo(int valor, int fino, int inteiro, ref int resto)
    {
        if (valor == 0) return;
        resto += valor;
        var passos = resto / 120;
        resto -= passos * 120;
        if (passos == 0) _mouse!.Enviar((DispositivoVirtual.EV_REL, fino, valor));
        else _mouse!.Enviar((DispositivoVirtual.EV_REL, fino, valor), (DispositivoVirtual.EV_REL, inteiro, passos));
    }

    public void Botao(string botao, bool apertar)
    {
        var codigo = botao switch
        {
            "left" => 0x110,
            "right" => 0x111,
            "middle" => 0x112,
            _ => throw new ArgumentException($"Botão desconhecido: {botao}"),
        };
        lock (_trava)
        {
            if (!Pronto()) return;
            // A libinput toma por mau contato um botão que muda duas vezes em menos de 25 ms, e o duplo clique viraria um só.
            var falta = 30 - (Environment.TickCount64 - _ultimoBotao);
            if (falta > 0) Thread.Sleep((int)falta);
            _mouse!.Enviar((DispositivoVirtual.EV_KEY, codigo, apertar ? 1 : 0));
            _ultimoBotao = Environment.TickCount64;
        }
    }

    public void Teclas(IReadOnlyList<string> teclas)
    {
        lock (_trava)
        {
            var mapa = teclas.Any(t => t.Length == 1 && char.IsAsciiLetter(t[0])) ? MapaAtual() : null;
            var codigos = teclas.Take(16).Select(t =>
                (t.Length == 1 && char.IsAsciiLetter(t[0]) ? mapa?.Tecla(char.ToLowerInvariant(t[0])) : null)
                ?? (TecladoLinux.Codigos.TryGetValue(t, out var c) ? c : throw new ArgumentException($"Tecla desconhecida: {t}"))).ToArray();
            if (Pronto()) Apertar(codigos);
        }
    }

    void Apertar(params int[] codigos)
    {
        foreach (var c in codigos) Tecla(c, true);
        foreach (var c in codigos.Reverse()) Tecla(c, false);
    }

    void Tecla(int codigo, bool apertar)
    {
        _teclado!.Enviar((DispositivoVirtual.EV_KEY, codigo, apertar ? 1 : 0));
        // A fila do kernel guarda poucas dezenas de eventos; sem respiro, um texto longo perderia letras.
        Thread.Sleep(2);
    }

    public void Texto(string texto)
    {
        lock (_trava)
        {
            if (!Pronto() || texto.Length == 0) return;
            if (texto.Length > MaximoDigitado || MapaAtual()?.Planejar(texto) is not { } toques)
            {
                Colar(texto);
                return;
            }
            var caps = CapsLigado();
            foreach (var t in toques)
            {
                var shift = t.Shift ^ (caps && _mapa!.Letra(t.Codigo));
                Apertar([.. shift ? [Shift] : Array.Empty<int>(), .. t.AltGr ? [AltGr] : Array.Empty<int>(), t.Codigo]);
            }
        }
    }

    /// <summary>Para emoji, outros alfabetos e textos longos: passa pela área de transferência.</summary>
    void Colar(string texto)
    {
        if (!Comando.Rodar("busctl", "--user", "--", "call", "org.kde.klipper", "/klipper", "org.kde.klipper.klipper", "setClipboardContents", "s", texto)
            && !Comando.Rodar("wl-copy", "--", texto))
            throw new InvalidOperationException("Este texto tem caracteres que o teclado do PC não tem, e não foi possível colar.");
        Thread.Sleep(50);
        Apertar(Shift, TecladoLinux.Codigos["insert"]); // cola em editores e também em terminais
    }

    MapaDoTeclado? MapaAtual()
    {
        if (Environment.TickCount64 < _mapaVence) return _mapa;
        _mapaVence = Environment.TickCount64 + 5000; // o usuário pode trocar o idioma do teclado
        try
        {
            var texto = ClienteWayland.LerMapaDoTeclado();
            var idiomas = _mapaLido.Texto == texto ? _mapaLido.Idiomas : MapaDoTeclado.QuantosIdiomas(texto);
            var grupo = idiomas > 1 ? IdiomaAtivo() : 0;
            if (_mapa is null || _mapaLido != (texto, idiomas, grupo)) _mapa = MapaDoTeclado.Ler(texto, grupo);
            _mapaLido = (texto, idiomas, grupo);
        }
        catch (Exception e) when (e is IOException or DllNotFoundException or EntryPointNotFoundException)
        {
            Console.Error.WriteLine($"Mapa do teclado: {e.Message}");
            _mapa = null; // sem o mapa, tudo vai pela área de transferência
        }
        return _mapa;
    }

    // Resposta do busctl: "u 1"
    static uint IdiomaAtivo() =>
        Comando.Ler("busctl", "--user", "call", "org.kde.keyboard", "/Layouts", "org.kde.KeyboardLayouts", "getLayout") is ['u', ' ', .. var n]
        && uint.TryParse(n.Trim(), out var grupo) ? grupo : 0;

    // O KWin acende a luz do Caps Lock em todos os teclados, inclusive no virtual; por ela se sabe o estado.
    static bool CapsLigado()
    {
        try
        {
            return Directory.GetDirectories("/sys/class/leds", "*::capslock")
                .Any(d => File.ReadAllText(Path.Combine(d, "brightness")).Trim() != "0");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    [SupportedOSPlatform("linux")]
    public void Abrir(string alvo, string? argumentos)
    {
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (alvo == "~" || alvo.StartsWith("~/")) alvo = casa + alvo[1..];
        var endereco = alvo.Contains("://") || alvo.StartsWith("mailto:") || Directory.Exists(alvo)
            || File.Exists(alvo) && (File.GetUnixFileMode(alvo) & UnixFileMode.UserExecute) == 0;
        try
        {
            using var _ = Process.Start(endereco
                ? new ProcessStartInfo("xdg-open", [alvo]) { WorkingDirectory = casa }
                : new ProcessStartInfo(alvo, argumentos ?? "") { WorkingDirectory = casa });
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Não foi possível abrir \"{alvo}\": {e.Message}");
        }
    }

    public void Sistema(string acao)
    {
        // Primeiro do jeito do KDE, que fecha os programas com calma; depois do jeito que vale em qualquer ambiente.
        var ok = acao switch
        {
            "lock" => Kde("org.freedesktop.ScreenSaver", "/ScreenSaver", "org.freedesktop.ScreenSaver", "Lock") || Comando.Rodar("loginctl", "lock-session"),
            "sleep" => Comando.Rodar("systemctl", "suspend"),
            "hibernate" => Comando.Rodar("systemctl", "hibernate"),
            "shutdown" => Kde("org.kde.Shutdown", "/Shutdown", "org.kde.Shutdown", "logoutAndShutdown") || Comando.Rodar("systemctl", "poweroff"),
            "restart" => Kde("org.kde.Shutdown", "/Shutdown", "org.kde.Shutdown", "logoutAndReboot") || Comando.Rodar("systemctl", "reboot"),
            "logoff" => Kde("org.kde.Shutdown", "/Shutdown", "org.kde.Shutdown", "logout")
                || Environment.GetEnvironmentVariable("XDG_SESSION_ID") is { } sessao && Comando.Rodar("loginctl", "terminate-session", sessao),
            "displayoff" => Comando.Rodar("kscreen-doctor", "--dpms", "off"),
            _ => throw new ArgumentException($"Ação de sistema desconhecida: {acao}"),
        };
        if (!ok) throw new InvalidOperationException("O Linux recusou essa ação.");
    }

    static bool Kde(string servico, string objeto, string tipo, string metodo) => Comando.Rodar("busctl", "--user", "call", servico, objeto, tipo, metodo);

    public string? Impedimento() => Problema is null ? null : "O Controle PC não tem permissão para usar o mouse e o teclado. No PC, rode o instalar.sh de novo.";

    /// <summary>O que "controle-pc --testar" mostra no terminal.</summary>
    public IEnumerable<string> Diagnostico()
    {
        yield return Problema is null ? "ok    mouse e teclado virtuais criados" : $"FALHA mouse e teclado: {Problema}";
        string mapa = "", erro = "";
        // A conta da senha usa o OpenSSL do sistema; este é o primeiro exemplo do PROTOCOLO.md.
        try { erro = Configuracao.Chave("k7m2xq9p", "AAECAwQFBgcICQoLDA0ODw==") is [0x64, 0x20, 0x5B, ..] ? "" : "resultado errado"; }
        catch (Exception e) { erro = e.Message; }
        yield return erro == "" ? "ok    conta da senha" : $"FALHA conta da senha: {erro}";
        erro = "";
        try { mapa = ClienteWayland.LerMapaDoTeclado(); }
        catch (IOException e) { erro = e.Message; }
        yield return erro == "" ? $"ok    mapa do teclado recebido do Wayland ({mapa.Length} caracteres)" : $"FALHA mapa do teclado: {erro}";
        if (erro != "") yield break;
        MapaDoTeclado? lido = null;
        try { lido = MapaDoTeclado.Ler(mapa, MapaDoTeclado.QuantosIdiomas(mapa) > 1 ? IdiomaAtivo() : 0); }
        catch (Exception e) when (e is IOException or DllNotFoundException or EntryPointNotFoundException) { erro = e.Message; }
        yield return lido is null ? $"FALHA xkbcommon: {erro}" : "ok    mapa do teclado entendido";
        foreach (var texto in lido is null ? [] : new[] { "abc XYZ 123", "ação, avó, você", "@#$%&*()[]{}/?|\\", "~^`\"'" })
            yield return $"{(lido!.Planejar(texto) is not null ? "ok    digita" : "aviso cola  ")} {texto}";
    }

    public void Dispose()
    {
        lock (_trava)
        {
            _mouse?.Dispose();
            _teclado?.Dispose();
            (_mouse, _teclado) = (null, null);
            _proximaTentativa = long.MaxValue;
        }
    }
}

/// <summary>Programas auxiliares do sistema.</summary>
static class Comando
{
    public static bool Rodar(string programa, params string[] argumentos) => Ler(programa, argumentos) is not null;

    /// <summary>O que o programa escreveu; nulo se ele não existir, falhar ou passar de 5 segundos.</summary>
    public static string? Ler(string programa, params string[] argumentos)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(programa, argumentos) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var saida = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(5000))
            {
                p.Kill();
                return null;
            }
            return p.ExitCode == 0 && saida.Wait(1000) ? saida.Result : null; // um neto pode segurar a saída aberta
        }
        catch (Win32Exception) { return null; }
    }
}
