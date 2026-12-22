using System.Diagnostics;
using System.Reflection;
using QRCoder;

namespace ControlePC;

/// <summary>Janela com o QR code e o ícone da bandeja. Fechar a janela só a esconde.</summary>
sealed class Janela : Form
{
    readonly Servidor _servidor;
    readonly PastaDeControles _pasta;
    readonly Configuracao _config;
    readonly LigacaoComAjudante _ajudante;
    readonly bool _local;
    readonly NotifyIcon _bandeja;
    readonly PictureBox _qr = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Dock = DockStyle.Fill, Margin = new(0) };
    readonly Label _endereco = Rotulo(), _senha = Rotulo(), _celulares = Rotulo(), _firewall = Rotulo(), _admin = Rotulo(), _erros = Rotulo();
    readonly Button _liberar = Botao("Só liberar no firewall"), _instalar = Botao("Instalar no Windows");
    string _conteudoDoQr = "";

    public Janela(Servidor servidor, PastaDeControles pasta, Configuracao config, LigacaoComAjudante ajudante, bool local)
    {
        (_servidor, _pasta, _config, _ajudante, _local) = (servidor, pasta, config, ajudante, local);

        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        Text = "Controle PC";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(680, 430);
        using (var icone = Assembly.GetExecutingAssembly().GetManifestResourceStream("icone.ico")!) Icon = new(icone);

        var titulo = Rotulo(Environment.MachineName);
        titulo.Font = new("Segoe UI Semibold", 18);
        _erros.ForeColor = Color.IndianRed;

        var iniciar = new CheckBox { Text = "Iniciar com o Windows", AutoSize = true, Checked = InicioComWindows.Ativo, Margin = new(3, 14, 3, 8) };
        iniciar.CheckedChanged += (_, _) => InicioComWindows.Ativo = iniciar.Checked;

        _liberar.Click += (_, _) => { Espera.Elevar($"--liberar-firewall {_config.Porta}", "Liberando no firewall..."); Atualizar(); };
        _instalar.Click += (_, _) => Instalar();
        _instalar.Visible = !_local && !Instalacao.RodandoInstalado;
        var abrirPasta = Botao("Pasta dos controles");
        abrirPasta.Click += (_, _) => AbrirPasta();
        var trocar = Botao("Senha e celulares");
        trocar.Click += (_, _) => TrocarSenha();

        var botoes = new FlowLayoutPanel { AutoSize = true, Margin = new(0) };
        botoes.Controls.AddRange([trocar, abrirPasta]);
        var instalacao = new FlowLayoutPanel { AutoSize = true, Margin = new(0) };
        instalacao.Controls.AddRange([_instalar, _liberar]);

        var info = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(16, 0, 0, 0) };
        info.Controls.AddRange([titulo, _endereco, _senha, _celulares, _firewall, _admin, instalacao, iniciar, botoes, _erros]);

        var esquerda = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        esquerda.RowStyles.Add(new(SizeType.Absolute, 270));
        esquerda.RowStyles.Add(new(SizeType.Percent, 100));
        esquerda.Controls.Add(_qr, 0, 0);
        esquerda.Controls.Add(new Label
        {
            Text = "No app do celular, toque em \"Ler QR code\" e aponte para cá.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopCenter,
            Padding = new(0, 10, 0, 0),
        }, 0, 1);

        var tudo = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(20) };
        tudo.ColumnStyles.Add(new(SizeType.Absolute, 270));
        tudo.ColumnStyles.Add(new(SizeType.Percent, 100));
        tudo.Controls.Add(esquerda, 0, 0);
        tudo.Controls.Add(info, 1, 0);
        Controls.Add(tudo);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => Mostrar());
        menu.Items.Add("Pasta dos controles", null, (_, _) => AbrirPasta());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => Sair());
        _bandeja = new() { Icon = Icon, Text = "Controle PC", ContextMenuStrip = menu, Visible = true };
        _bandeja.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Mostrar(); };

        _ = Handle; // cria a janela já, para receber avisos mesmo escondida
        servidor.Mudou += () => NaJanela(Atualizar);
    }

    public void NaJanela(Action acao)
    {
        try { BeginInvoke(acao); }
        catch (InvalidOperationException) { /* o programa está fechando */ }
    }

    public void Mostrar()
    {
        Atualizar();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    public void Atualizar()
    {
        var enderecos = _local ? ["127.0.0.1"] : Rede.Enderecos().Select(e => e.Ip.ToString()).ToArray();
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
            _qr.Image?.Dispose();
            _qr.Image = conteudo.Length == 0 ? null : Desenhar(conteudo);
        }

        var conectados = _servidor.Conectados.ToArray();
        _celulares.Text = conectados.Length == 0 ? "Nenhum celular conectado" : $"Conectado: {string.Join(", ", conectados)}";
        _bandeja.Text = conectados.Length == 0 ? "Controle PC" : $"Controle PC: {conectados.Length} conectado(s)";

        var liberado = _local || Firewall.Liberado(_config.Porta);
        _firewall.Text = liberado ? "Firewall: liberado para a rede local" : "Firewall: ainda não liberado para o celular";
        _liberar.Visible = !liberado;
        _admin.Text = _ajudante.Ligado ? "Janelas de administrador: o celular controla"
            : _local ? "Janelas de administrador: desligado no modo de teste"
            : Instalacao.RodandoInstalado ? "Janelas de administrador: ligando o serviço..."
            : "Janelas de administrador: só depois de instalar";

        _erros.Text = _pasta.Erros.Count == 0 ? "" : "Controles com erro:\n" + string.Join("\n", _pasta.Erros);
    }

    /// <summary>Verdadeiro se instalou; aí esta cópia deve fechar.</summary>
    public bool OferecerInstalacao()
    {
        var resposta = MessageBox.Show(
            "Instalar o Controle PC neste computador?\n\n" +
            "• Libera o firewall para o celular se conectar pela rede local.\n" +
            "• Deixa o celular controlar também os pedidos de administrador e a tela de bloqueio, com um serviço do Windows.\n\n" +
            "O Windows vai pedir a sua confirmação. Dá para remover depois em Configurações > Aplicativos.",
            "Controle PC", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        return resposta == DialogResult.Yes && (Programa.AbrirInstalado = Espera.Elevar($"--instalar {_config.Porta}", "Instalando..."));
    }

    void Instalar()
    {
        if (OferecerInstalacao()) Sair();
        else Atualizar();
    }

    void TrocarSenha()
    {
        using var d = new SenhaECelulares(_config, Font, Icon!);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (d.Esquecer) _config.EsquecerAparelhos();
        if (d.Senha != _config.Senha) _config.TrocarSenha(d.Senha);
        else if (!d.Esquecer) return;
        _servidor.Desconectar();
        Atualizar();
    }

    /// <summary>Chamado pelo servidor, fora da thread da janela.</summary>
    public async Task<bool> PedirAprovacao(string celular, CancellationToken desistiu)
    {
        var resposta = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        NaJanela(() =>
        {
            if (desistiu.IsCancellationRequested) { resposta.TrySetResult(false); return; }
            var pergunta = new Pergunta(celular, Font, Icon!);
            var cancelar = desistiu.Register(() => NaJanela(pergunta.Close));
            pergunta.FormClosed += (_, _) =>
            {
                cancelar.Dispose();
                resposta.TrySetResult(pergunta.Permitiu);
                pergunta.Dispose();
            };
            pergunta.Show();
            pergunta.Activate();
            System.Media.SystemSounds.Question.Play();
        });
        return await resposta.Task;
    }

    void AbrirPasta() => Process.Start(new ProcessStartInfo(_pasta.Caminho) { UseShellExecute = true })?.Dispose();

    void Sair()
    {
        _bandeja.Visible = false;
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bandeja.Dispose();
        base.Dispose(disposing);
    }

    static Bitmap Desenhar(string conteudo)
    {
        using var gerador = new QRCodeGenerator();
        using var dados = gerador.CreateQrCode(conteudo, QRCodeGenerator.ECCLevel.M);
        using var png = new MemoryStream(new PngByteQRCode(dados).GetGraphic(10));
        using var imagem = Image.FromStream(png);
        return new(imagem);
    }

    internal static Label Rotulo(string texto = "") => new() { Text = texto, AutoSize = true, MaximumSize = new(340, 0), Margin = new(3, 3, 3, 6) };
    internal static Button Botao(string texto) => new() { Text = texto, AutoSize = true, Padding = new(8, 4, 8, 4), Margin = new(3, 3, 6, 6) };
}
