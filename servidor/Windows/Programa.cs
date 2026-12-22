using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.ServiceProcess;

namespace ControlePC;

static class Programa
{
    const string EventoSair = @"Local\ControlePC.sair";

    /// <summary>Depois de instalar, esta cópia fecha e abre a instalada.</summary>
    public static bool AbrirInstalado { get; set; }

    /* Opções de linha de comando:
         --minimizado      abre só na bandeja
         --dados <pasta>   usa outra pasta em vez de %APPDATA%\ControlePC
         --local           atende só este PC, sem firewall nem anúncio (testes)
         --servico, --ajudante, --instalar <porta> <ficha>, --desinstalar, --liberar-firewall <porta> <ficha>   uso interno */
    [STAThread]
    static int Main(string[] args)
    {
        switch (args)
        {
            case ["--servico"]:
                ServiceBase.Run(new Servico());
                return 0;
            case ["--ajudante"]:
                // Em outra thread: a principal pode ter janelas invisíveis do COM, e com elas o Windows não deixa mudar de área.
                var ajudante = new Thread(() =>
                {
                    try { Ajudante.Rodar(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* já existe um nesta sessão */ }
                });
                ajudante.Start();
                ajudante.Join();
                return 0;
        }

        try
        {
            ApplicationConfiguration.Initialize();
            switch (args)
            {
                case ["--instalar", var porta, var ficha]:
                    if (!Ficha.Pegar(ficha)) return 1; // desistiram antes do "Sim"
                    FecharOutraCopia();
                    Instalacao.Instalar(int.Parse(porta));
                    return 0;
                case ["--liberar-firewall", var porta, var ficha]:
                    if (!Ficha.Pegar(ficha)) return 1;
                    Firewall.Liberar(int.Parse(porta), Environment.ProcessPath!);
                    return 0;
                case ["--desinstalar"]:
                    if (!Environment.IsPrivilegedProcess) return Sistema.Elevar("--desinstalar") ? 0 : 1;
                    if (MessageBox.Show("Remover o Controle PC deste computador?", "Controle PC", MessageBoxButtons.YesNo) != DialogResult.Yes) return 1;
                    FecharOutraCopia();
                    Instalacao.Remover();
                    return 0;
            }
            // No modo escuro, SetColorMode manda uma mensagem para a janela da outra cópia aberta e espera a resposta.
            // Por isso fica depois do Initialize, que não aceita janelas criadas antes dele, e fora da instalação, em que
            // a outra cópia está esperando por esta.
            Application.SetColorMode(SystemColorMode.System);
            Abrir(args);
            return 0;
        }
        catch (Exception e)
        {
            MostrarErro(e.Message);
            return 1;
        }
    }

    public static void MostrarErro(string mensagem)
    {
        using var naFrente = new Form { TopMost = true }; // atrás de outra janela, a instalação ficaria parada sem ninguém saber
        MessageBox.Show(naFrente, mensagem, "Controle PC", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    static void FecharOutraCopia()
    {
        if (!EventWaitHandle.TryOpenExisting(EventoSair, out var sair)) return;
        using (sair) sair.Set();
    }

    static void Abrir(string[] args)
    {
        if (Instalacao.DeveAbrirInstalada(args, Instalacao.RodandoInstalado, File.Exists(Instalacao.Exe)))
        {
            Process.Start(new ProcessStartInfo(Instalacao.Exe, "--minimizado") { UseShellExecute = true })?.Dispose();
            return;
        }
        var local = args.Contains("--local");
        // Aqui, e não na instalação: ela roda como administrador, que pode ser outra conta.
        if (!local && Instalacao.RodandoInstalado) InicioComWindows.ApontarParaEsteExe();
        var i = Array.IndexOf(args, "--dados");
        var dados = i >= 0 && i + 1 < args.Length
            ? Path.GetFullPath(args[i + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ControlePC");
        var config = new Configuracao(Path.Combine(dados, "config.json"));

        if (!local && Instalacao.Desatualizada && MessageBox.Show("Este PC já tem outra versão do Controle PC instalada.\n\nTrocar por esta?",
                "Controle PC", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            AbrirInstalado = Espera.Elevar($"--instalar {config.Porta}", "Instalando...");

        if (!AbrirInstalado)
        {
            // Abrir o programa de novo mostra a janela do que já está rodando.
            var sufixo = local ? ".teste" : "";
            using var mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ControlePC.mostrar" + sufixo);
            using var sair = Sistema.CriarEvento(EventoSair + sufixo);
            using var unico = new Mutex(false, @"Local\ControlePC.unico" + sufixo);
            try
            {
                if (!unico.WaitOne(3000)) // a cópia anterior pode estar terminando de fechar
                {
                    mostrar.Set();
                    return;
                }
            }
            catch (AbandonedMutexException) { /* a cópia anterior foi encerrada à força; agora é nosso */ }
            try { Rodar(config, dados, local, args.Contains("--minimizado"), mostrar, sair); }
            finally { unico.ReleaseMutex(); }
        }
        if (AbrirInstalado) Process.Start(new ProcessStartInfo(Instalacao.Exe) { UseShellExecute = true })?.Dispose();
    }

    static void Rodar(Configuracao config, string dados, bool local, bool minimizado, EventWaitHandle mostrar, EventWaitHandle sair)
    {
        using var ajudante = new LigacaoComAjudante(Servico.Ligar);
        using var pasta = new PastaDeControles(Path.Combine(dados, "controles"), Assembly.GetExecutingAssembly());
        using var servidor = new Servidor(new ComputadorWindows(ajudante), pasta, config, Environment.MachineName) { AceitarLoopback = local };
        using var anuncio = new Anuncio();
        using var janela = new Janela(servidor, pasta, config, ajudante, local);
        servidor.PedirAprovacao = janela.PedirAprovacao;

        // Pergunta antes de escutar a porta; senão o Windows mostra o aviso dele, que não explica nada.
        if (!local && !minimizado && !Instalacao.RodandoInstalado && !Firewall.Liberado(config.Porta) && janela.OferecerInstalacao()) return;
        sair.Reset(); // uma instalação que falhou no meio pode ter pedido para esta cópia fechar

        try
        {
            servidor.Iniciar(local ? IPAddress.Loopback : IPAddress.Any, config.Porta);
        }
        catch (SocketException e)
        {
            throw new InvalidOperationException(
                $"Não foi possível usar a porta {config.Porta}: {e.Message}\n\nPara trocar a porta, edite {Path.Combine(dados, "config.json")}.");
        }

        void Anunciar()
        {
            if (!local && Rede.Enderecos() is [var (ip, placa), ..]) anuncio.Registrar(Environment.MachineName, ip, placa, config.Porta);
            janela.Atualizar();
        }
        Anunciar();
        NetworkChange.NetworkAddressChanged += (_, _) => janela.NaJanela(Anunciar);

        ajudante.Mudou += () => janela.NaJanela(janela.Atualizar);
        // Nunca com --local: um programa daqui abriria a cópia instalada com uma senha dele e chegaria ao ajudante.
        if (Instalacao.RodandoInstalado && !local) ajudante.Iniciar();

        var esperas = new[]
        {
            ThreadPool.RegisterWaitForSingleObject(mostrar, (_, _) => janela.NaJanela(janela.Mostrar), null, -1, false),
            ThreadPool.RegisterWaitForSingleObject(sair, (_, _) => janela.NaJanela(Application.Exit), null, -1, false),
        };
        if (!minimizado) janela.Mostrar();
        Application.Run();
        foreach (var espera in esperas) espera.Unregister(null);
    }
}
