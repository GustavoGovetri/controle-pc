using System.ComponentModel;
using System.Diagnostics;

namespace ControlePC;

/// <summary>Anuncia o PC na rede pelo Avahi, para o celular achar sozinho. Usar sempre da thread principal.</summary>
sealed class Anuncio : IDisposable
{
    Process? _processo;
    string? _ip;

    public void Registrar(string nome, int porta, string? ip)
    {
        if (_processo is not null && ip == _ip) return;
        Dispose();
        _ip = ip;
        try
        {
            // setpriv encerra o anúncio junto com este programa, mesmo em uma queda; senão o próximo viraria "PC #2".
            // O IP vai no texto porque o Android 13 e anteriores podem receber só o endereço IPv6, que o servidor não atende.
            _processo = Process.Start(new ProcessStartInfo("setpriv",
                ["--pdeathsig", "TERM", "avahi-publish", "--no-fail", "-s", nome, "_controlepc._tcp", porta.ToString(), .. ip is null ? Array.Empty<string>() : [$"ip={ip}"]])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            _processo.OutputDataReceived += (_, _) => { };
            _processo.ErrorDataReceived += (_, _) => { };
            _processo.BeginOutputReadLine();
            _processo.BeginErrorReadLine();
        }
        catch (Win32Exception) { /* sobram o QR code e o IP digitado */ }
    }

    public void Dispose()
    {
        try { _processo?.Kill(); }
        catch (InvalidOperationException) { }
        _processo?.Dispose();
        _processo = null;
    }
}

static class InicioComLinux
{
    static readonly string Arquivo = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "controle-pc.desktop");

    public static bool Ativo
    {
        get => File.Exists(Arquivo);
        set
        {
            if (!value)
            {
                File.Delete(Arquivo);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Arquivo)!);
            File.WriteAllText(Arquivo, $"""
                [Desktop Entry]
                Type=Application
                Name=Controle PC
                Icon=controle-pc
                Exec="{Environment.ProcessPath}" --minimizado

                """);
        }
    }
}
