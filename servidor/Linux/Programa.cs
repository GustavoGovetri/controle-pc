using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ControlePC;

static class Programa
{
    /* Opções de linha de comando:
         --minimizado      abre só na bandeja
         --dados <pasta>   usa outra pasta em vez de ~/.config/ControlePC
         --local           atende só este PC, sem anúncio (testes)
         --testar          confere mouse, teclado e mapa do teclado e mostra o resultado no terminal */
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--testar"))
        {
            using var pc = new ComputadorLinux();
            Thread.Sleep(500);
            foreach (var linha in pc.Diagnostico()) Console.WriteLine(linha);
            return 0;
        }

        var local = args.Contains("--local");
        var i = Array.IndexOf(args, "--dados");
        var dados = i >= 0 && i + 1 < args.Length
            ? Path.GetFullPath(args[i + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ControlePC");

        // Abrir o programa de novo mostra a janela do que já está rodando.
        var canal = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath(), local ? "controle-pc-teste.sock" : "controle-pc.sock");
        using (var outro = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
            try
            {
                outro.Connect(new UnixDomainSocketEndPoint(canal));
                return 0;
            }
            catch (SocketException) { File.Delete(canal); /* sobrou de uma cópia encerrada à força, ou não existe */ }

        try
        {
            Rodar(args, dados, canal, local);
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e.Message);
            try
            {
                using var aviso = Process.Start("kdialog", ["--title", "Controle PC", "--error", e.Message]);
                aviso.WaitForExit();
            }
            catch (System.ComponentModel.Win32Exception) { /* fora do KDE fica só no terminal */ }
            return 1;
        }
    }

    static void Rodar(string[] args, string dados, string canal, bool local)
    {
        var config = new Configuracao(Path.Combine(dados, "config.json"));
        var nome = Environment.MachineName;
        using var pc = new ComputadorLinux();
        using var pasta = new PastaDeControles(Path.Combine(dados, "controles"), Assembly.GetExecutingAssembly());
        using var servidor = new Servidor(pc, pasta, config, nome) { AceitarLoopback = local };
        using var anuncio = new Anuncio();
        using var pedidos = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        pedidos.Bind(new UnixDomainSocketEndPoint(canal));
        pedidos.Listen();

        AppBuilder.Configure<Aplicativo>().UsePlatformDetect().Start((app, argumentos) =>
        {
            using var fim = new CancellationTokenSource();
            var janela = new Janela(servidor, pasta, config, () => pc.Problema, local, fim.Cancel);
            servidor.PedirAprovacao = janela.PedirAprovacao;
            // Só agora, com quem responda à pergunta de aprovação.
            try { servidor.Iniciar(local ? IPAddress.Loopback : IPAddress.Any, config.Porta); }
            catch (SocketException e)
            {
                throw new InvalidOperationException(
                    $"Não foi possível usar a porta {config.Porta}: {e.Message}\n\nPara trocar a porta, edite {Path.Combine(dados, "config.json")}.");
            }
            ((Aplicativo)app).CriarBandeja(janela);

            void RedeMudou()
            {
                if (!local) anuncio.Registrar(nome, config.Porta, Rede.Enderecos().Select(e => e.Ip.ToString()).FirstOrDefault());
                janela.Atualizar();
            }
            RedeMudou();
            NetworkChange.NetworkAddressChanged += (_, _) => Dispatcher.UIThread.Post(RedeMudou);
            _ = EsperarPedidos(pedidos, janela, fim.Token);
            // Desligar ou sair da conta manda SIGTERM; fechar por aqui solta o mouse e tira o anúncio da rede.
            using var termino = System.Runtime.InteropServices.PosixSignalRegistration.Create(
                System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; Dispatcher.UIThread.Post(fim.Cancel); });
            if (!args.Contains("--minimizado")) janela.Mostrar();
            app.Run(fim.Token);
        }, args);
        File.Delete(canal);
    }

    static async Task EsperarPedidos(Socket pedidos, Janela janela, CancellationToken fim)
    {
        try
        {
            while (true)
            {
                using var _ = await pedidos.AcceptAsync(fim);
                Dispatcher.UIThread.Post(janela.Mostrar);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }
}
