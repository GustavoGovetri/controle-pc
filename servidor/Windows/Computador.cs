using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ControlePC;

sealed class ComputadorWindows(LigacaoComAjudante ajudante) : IComputador
{
    readonly Entrada _entrada = new();

    // Pelo ajudante, quando instalado, os comandos chegam também às janelas de administrador.
    public void Mover(int dx, int dy)
    {
        if (!ajudante.Enviar(c => { c.Write(Canal.Mover); c.Write(dx); c.Write(dy); })) _entrada.Mover(dx, dy);
    }

    public void Rolar(int x, int y)
    {
        if (!ajudante.Enviar(c => { c.Write(Canal.Rolar); c.Write(x); c.Write(y); })) _entrada.Rolar(x, y);
    }

    public void Botao(string botao, bool apertar)
    {
        if (botao is not ("left" or "right" or "middle")) throw new ArgumentException($"Botão desconhecido: {botao}");
        if (!ajudante.Enviar(c => { c.Write(Canal.Botao); c.Write(botao); c.Write(apertar); })) _entrada.Botao(botao, apertar);
    }

    public void Texto(string texto)
    {
        if (!ajudante.Enviar(c => { c.Write(Canal.Texto); c.Write(texto); })) _entrada.Texto(texto);
    }

    public void Teclas(IReadOnlyList<string> teclas)
    {
        var codigos = teclas.Take(16).Select(Teclado.Codigo).ToArray();
        if (!ajudante.Enviar(c =>
            {
                c.Write(Canal.Teclas);
                c.Write((byte)codigos.Length);
                foreach (var codigo in codigos) c.Write(codigo);
            })) _entrada.Teclas(codigos);
    }

    // Sempre no programa normal: pelo ajudante, o que fosse aberto teria poder total sobre o PC.
    public void Abrir(string alvo, string? argumentos)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(alvo))
            {
                Arguments = Environment.ExpandEnvironmentVariables(argumentos ?? ""),
                UseShellExecute = true,
            });
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Não foi possível abrir \"{alvo}\": {e.Message}");
        }
    }

    public void Sistema(string acao)
    {
        switch (acao)
        {
            case "lock": LockWorkStation(); break;
            case "sleep": Application.SetSuspendState(PowerState.Suspend, false, false); break;
            case "hibernate": Application.SetSuspendState(PowerState.Hibernate, false, false); break;
            case "shutdown": Desligar("/s /t 0"); break;
            case "restart": Desligar("/r /t 0"); break;
            case "logoff": Desligar("/l"); break;
            case "displayoff": SendNotifyMessage(HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER, 2); break;
            default: throw new ArgumentException($"Ação de sistema desconhecida: {acao}");
        }
    }

    static void Desligar(string argumentos)
    {
        using var _ = Process.Start(new ProcessStartInfo("shutdown.exe", argumentos) { CreateNoWindow = true });
    }

    public string? Impedimento()
    {
        if (ajudante.Ligado) return null;
        const string solucao = "No computador, abra o Controle PC e clique em \"Instalar no Windows\" para o celular controlar também isso.";
        if (Entrada.AreaProtegidaNaTela()) return "O Windows está mostrando um pedido de administrador ou a tela de bloqueio. " + solucao;
        return !Environment.IsPrivilegedProcess && JanelaDeAdministrador() ? "A janela em uso é de administrador. " + solucao : null;
    }

    /// <summary>O Windows descarta, sem avisar, os comandos de um programa comum para uma janela de administrador.</summary>
    static bool JanelaDeAdministrador()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        if (pid == 0) return false;
        var processo = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (processo == 0) return false;
        try
        {
            if (!OpenProcessToken(processo, TOKEN_QUERY, out var token))
                return Marshal.GetLastPInvokeError() == ERROR_ACCESS_DENIED;
            try
            {
                return GetTokenInformation(token, TokenElevation, out var elevado, sizeof(int), out _) && elevado != 0;
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(processo); }
    }

    const int TokenElevation = 20, ERROR_ACCESS_DENIED = 5;
    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, TOKEN_QUERY = 0x0008, WM_SYSCOMMAND = 0x0112;
    const nint HWND_BROADCAST = 0xFFFF, SC_MONITORPOWER = 0xF170;

    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll")] static extern bool SendNotifyMessage(nint janela, uint msg, nint w, nint l);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint janela, out uint pid);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint acesso, bool herdar, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(nint processo, uint acesso, out nint token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(nint token, int classe, out int valor, int tamanho, out int usado);
}
