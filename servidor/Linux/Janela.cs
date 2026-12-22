using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using QRCoder;

namespace ControlePC;

sealed class Aplicativo : Application
{
    TrayIcon? _bandeja;

    public override void Initialize()
    {
        Name = "Controle PC";
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Default; // claro ou escuro, como no sistema
    }

    public void CriarBandeja(Janela janela)
    {
        NativeMenuItem Item(string texto, Action acao)
        {
            var item = new NativeMenuItem(texto);
            item.Click += (_, _) => acao();
            return item;
        }
        _bandeja = new()
        {
            Icon = Janela.Icone(),
            ToolTipText = "Controle PC",
            Menu = [Item("Abrir", janela.Mostrar), Item("Pasta dos controles", janela.AbrirPasta), new NativeMenuItemSeparator(), Item("Sair", janela.Sair)],
            IsVisible = true,
        };
        _bandeja.Clicked += (_, _) => janela.Mostrar();
        TrayIcon.SetIcons(this, [_bandeja]); // só aqui o ícone passa a existir
        janela.Avisar = texto => _bandeja.ToolTipText = texto;
    }
}

/// <summary>Janela com o QR code. Fechar só a esconde; o programa continua na bandeja.</summary>
sealed class Janela : Window
{
    readonly Servidor _servidor;
    readonly PastaDeControles _pasta;
    readonly Configuracao _config;
    readonly Func<string?> _problema;
    readonly bool _local;
    readonly Action _sair;
    readonly Image _qr = new() { Width = 250, Height = 250 };
    readonly TextBlock _endereco = Rotulo(), _senha = Rotulo(), _celulares = Rotulo(), _entrada = Rotulo(), _erros = Rotulo();
    string _conteudoDoQr = "";
    bool _saindo;

    public Action<string> Avisar { get; set; } = _ => { };

    public Janela(Servidor servidor, PastaDeControles pasta, Configuracao config, Func<string?> problema, bool local, Action sair)
    {
        (_servidor, _pasta, _config, _problema, _local, _sair) = (servidor, pasta, config, problema, local, sair);
        Title = "Controle PC";
        Icon = Icone();
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _erros.Foreground = _entrada.Foreground = Brushes.IndianRed;

        var iniciar = new CheckBox { Content = "Iniciar com o Linux", IsChecked = InicioComLinux.Ativo };
        iniciar.IsCheckedChanged += (_, _) => InicioComLinux.Ativo = iniciar.IsChecked == true;

        var info = new StackPanel { Spacing = 10, Width = 340 };
        info.Children.AddRange([
            new TextBlock { Text = Environment.MachineName, FontSize = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            _endereco, _senha, _celulares, _entrada, iniciar,
            Linha(Botao("Senha e celulares", TrocarSenha), Botao("Pasta dos controles", AbrirPasta)),
            _erros,
        ]);
        var esquerda = new StackPanel { Spacing = 10, Width = 270 };
        esquerda.Children.Add(new Border { Background = Brushes.White, Padding = new(10), Child = _qr });
        esquerda.Children.Add(new TextBlock
        {
            Text = "No app do celular, toque em \"Ler QR code\" e aponte para cá.",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        });
        var tudo = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new(24) };
        tudo.Children.AddRange([esquerda, info]);
        Content = tudo;

        servidor.Mudou += () => Dispatcher.UIThread.Post(Atualizar);
        Atualizar();
    }

    public void Mostrar()
    {
        Atualizar();
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    public void Sair()
    {
        _saindo = true;
        Close();
        _sair();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_saindo && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    public void Atualizar()
    {
        string[] enderecos = _local ? ["127.0.0.1"] : [.. Rede.Enderecos().Select(e => e.Ip.ToString())];
        _endereco.Text = enderecos switch
        {
            [] => "Sem rede. Conecte o PC à mesma rede do celular.",
            [var unico] => $"Endereço: {unico}:{_config.Porta}",
            [var principal, .. var outros] => $"Endereço: {principal}:{_config.Porta}\nOutras redes: {string.Join(", ", outros)}",
        };
        _senha.Text = $"Senha: {_config.Senha}";

        var conteudo = enderecos.Length == 0 ? "" : Rede.Convite(enderecos[0], _config.Porta, Environment.MachineName, _config.Senha);
        if (conteudo != _conteudoDoQr)
        {
            _conteudoDoQr = conteudo;
            (_qr.Source as Bitmap)?.Dispose();
            _qr.Source = conteudo.Length == 0 ? null : Desenhar(conteudo);
        }

        var conectados = _servidor.Conectados.ToArray();
        _celulares.Text = conectados.Length == 0 ? "Nenhum celular conectado" : $"Conectado: {string.Join(", ", conectados)}";
        Avisar(conectados.Length == 0 ? "Controle PC" : $"Controle PC: {conectados.Length} conectado(s)");

        Mostrar(_entrada, _problema() is { } p ? $"O mouse e o teclado não estão liberados. Rode o instalar.sh de novo.\n{p}" : "");
        Mostrar(_erros, _pasta.Erros.Count == 0 ? "" : "Controles com erro:\n" + string.Join("\n", _pasta.Erros));

        static void Mostrar(TextBlock rotulo, string texto) => (rotulo.Text, rotulo.IsVisible) = (texto, texto.Length > 0);
    }

    public void AbrirPasta() => Process.Start("xdg-open", [_pasta.Caminho]).Dispose();

    async void TrocarSenha()
    {
        var senha = new TextBox { Text = _config.Senha, MaxLength = 64, Width = 320 };
        var esquecer = new CheckBox { Content = $"Esquecer os celulares aprovados ({_config.QuantosAprovados})", IsEnabled = _config.QuantosAprovados > 0 };
        var d = Dialogo("Senha e celulares", this);
        var salvar = Botao("Salvar", () => d.Close(true));
        senha.TextChanged += (_, _) => salvar.IsEnabled = (senha.Text ?? "").Trim().Length >= Configuracao.SenhaMinima;
        d.Content = Pilha(Rotulo($"Senha (pelo menos {Configuracao.SenhaMinima} caracteres):"), senha,
            Rotulo("Trocar a senha desconecta os celulares, e cada um pede a nova."), esquecer,
            Linha(salvar, Botao("Cancelar", () => d.Close(false))));
        if (!await d.ShowDialog<bool>(this)) return;

        var nova = (senha.Text ?? "").Trim();
        if (esquecer.IsChecked == true) _config.EsquecerAparelhos();
        if (nova != _config.Senha) _config.TrocarSenha(nova);
        else if (esquecer.IsChecked != true) return;
        _servidor.Desconectar();
        Atualizar();
    }

    /// <summary>Chamado pelo servidor, fora da thread da janela.</summary>
    public async Task<bool> PedirAprovacao(string celular, CancellationToken desistiu)
    {
        var resposta = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() =>
        {
            if (desistiu.IsCancellationRequested) { resposta.TrySetResult(false); return; }
            var permitiu = false;
            var d = Pergunta(celular, sim => permitiu = sim);
            var cancelar = desistiu.Register(() => Dispatcher.UIThread.Post(d.Close));
            d.Closed += (_, _) =>
            {
                cancelar.Dispose();
                resposta.TrySetResult(permitiu);
            };
            d.Show();
            d.Activate();
        });
        return await resposta.Task;
    }

    internal static Window Pergunta(string celular, Action<bool> responder)
    {
        var d = Dialogo("Controle PC", null);
        d.Topmost = true; // o programa costuma estar só na bandeja, e a pergunta não pode nascer atrás das outras janelas
        d.Content = Pilha(
            new TextBlock { Text = $"Permitir que \"{celular}\" controle este PC?", FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            Rotulo("O celular vai usar o mouse, o teclado e os controles deste PC, e nas próximas vezes entra direto.\n\nSe você não está conectando um celular agora, clique em Recusar."),
            Linha(Botao("Permitir", () => { responder(true); d.Close(); }), Botao("Recusar", d.Close)));
        return d;
    }

    static Window Dialogo(string titulo, Window? dono) => new()
    {
        Title = titulo,
        Icon = Icone(),
        SizeToContent = SizeToContent.WidthAndHeight,
        CanResize = false,
        WindowStartupLocation = dono is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
    };

    static Bitmap Desenhar(string conteudo)
    {
        using var gerador = new QRCodeGenerator();
        using var dados = gerador.CreateQrCode(conteudo, QRCodeGenerator.ECCLevel.M);
        using var png = new MemoryStream(new PngByteQRCode(dados).GetGraphic(10));
        return new(png);
    }

    public static WindowIcon Icone()
    {
        using var png = Assembly.GetExecutingAssembly().GetManifestResourceStream("icone.png")!;
        return new(png);
    }

    static TextBlock Rotulo(string texto = "") => new() { Text = texto, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };

    static Button Botao(string texto, Action acao)
    {
        var b = new Button { Content = texto };
        b.Click += (_, _) => acao();
        return b;
    }

    static StackPanel Linha(params Control[] itens) => Painel(new() { Orientation = Orientation.Horizontal, Spacing = 8 }, itens);
    static StackPanel Pilha(params Control[] itens) => Painel(new() { Spacing = 14, Margin = new(24) }, itens);

    static StackPanel Painel(StackPanel painel, Control[] itens)
    {
        painel.Children.AddRange(itens);
        return painel;
    }
}
