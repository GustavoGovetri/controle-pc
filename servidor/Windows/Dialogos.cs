namespace ControlePC;

/// <summary>"Permitir este celular?", na primeira vez de cada um.</summary>
sealed class Pergunta : Form
{
    public bool Permitiu { get; private set; }

    public Pergunta(string celular, Font fonte, Icon icone)
    {
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        (Font, Icon, Text) = (fonte, icone, "Controle PC");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true; // o programa costuma estar só na bandeja, e a pergunta não pode nascer atrás das outras janelas
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var titulo = Janela.Rotulo($"Permitir que \"{celular}\" controle este PC?");
        titulo.Font = new("Segoe UI Semibold", 13);
        var texto = Janela.Rotulo("O celular vai usar o mouse, o teclado e os controles deste PC, e nas próximas vezes entra direto.\n\nSe você não está conectando um celular agora, clique em Recusar.");
        var permitir = Janela.Botao("Permitir");
        var recusar = Janela.Botao("Recusar");
        permitir.Click += (_, _) => { Permitiu = true; Close(); };
        recusar.Click += (_, _) => Close();
        CancelButton = recusar;

        var botoes = new FlowLayoutPanel { AutoSize = true, Margin = new(0, 12, 0, 0) };
        botoes.Controls.AddRange([permitir, recusar]);
        var tudo = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(20) };
        tudo.Controls.AddRange([titulo, texto, botoes]);
        Controls.Add(tudo);
        ActiveControl = recusar; // um Enter digitado sem querer não libera ninguém
    }
}

/// <summary>
/// Fica na tela enquanto o Windows pede a confirmação de administrador e a outra cópia do programa trabalha.
/// O trabalho roda em outra thread: na da janela, o programa parecia travado.
/// </summary>
sealed class Espera : Form
{
    readonly Func<nint, bool> _trabalho;
    readonly Ficha _ficha;
    readonly string _emAndamento;
    readonly Label _titulo = Janela.Rotulo("Esperando a sua confirmação..."), _texto = Janela.Rotulo(
        "Responda \"Sim\" ao pedido do Windows, aqui no computador.\n\nSe ele não apareceu, clique no escudo que está piscando na barra de tarefas.");
    readonly Button _desistir = Janela.Botao("Desistir");
    bool _pronto, _resultado;

    /// <summary>Falso se o usuário recusar, desistir ou se der erro.</summary>
    /// <param name="argumentos">A opção da linha de comando; a ficha vai no fim.</param>
    /// <param name="emAndamento">O que a janela diz quando não dá mais para desistir.</param>
    public static bool Elevar(string argumentos, string emAndamento)
    {
        string? erro = null;
        using var ficha = new Ficha();
        var certo = Rodar(janela =>
        {
            try { return Sistema.Elevar($"{argumentos} {ficha.Id}", janela); }
            catch (InvalidOperationException e) { erro = e.Message; return false; }
        }, ficha, emAndamento);
        if (erro is not null) Programa.MostrarErro(erro);
        return certo;
    }

    /// <param name="trabalho">Recebe a janela que está esperando.</param>
    internal static bool Rodar(Func<nint, bool> trabalho, Ficha ficha, string emAndamento)
    {
        using var espera = new Espera(trabalho, ficha, emAndamento);
        espera.ShowDialog();
        return espera._resultado;
    }

    Espera(Func<nint, bool> trabalho, Ficha ficha, string emAndamento)
    {
        (_trabalho, _ficha, _emAndamento) = (trabalho, ficha, emAndamento);
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        (Font, Text) = (new("Segoe UI", 10), "Controle PC");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _titulo.Font = new("Segoe UI Semibold", 13);
        _desistir.Click += (_, _) => Close();

        var tudo = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(20) };
        tudo.Controls.AddRange([_titulo, _texto, _desistir]);
        Controls.Add(tudo);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var janela = Handle;
        var resultado = await Task.Run(() => _trabalho(janela));
        if (IsDisposed) return; // desistiu
        (_pronto, _resultado) = (true, resultado);
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_pronto)
            e.Cancel = e.CloseReason switch
            {
                CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing => false,
                // A cópia que instala manda esta fechar. É preciso esperar a instalação acabar, para depois abrir a instalada.
                CloseReason.ApplicationExitCall => true,
                _ => !Desistir(),
            };
        base.OnFormClosing(e);
    }

    /// <summary>Falso se já responderam "Sim": aí o jeito é esperar o fim.</summary>
    bool Desistir()
    {
        if (_ficha.Pegar()) return true;
        _titulo.Text = _emAndamento;
        _texto.Text = "Já começou e não dá mais para desistir. Espere um instante.";
        _desistir.Enabled = false;
        return false;
    }
}

/// <summary>Trocar a senha e esquecer os celulares aprovados.</summary>
sealed class SenhaECelulares : Form
{
    readonly TextBox _senha = new() { Width = 260, MaxLength = 64 };
    readonly CheckBox _esquecer = new() { AutoSize = true, Margin = new(3, 14, 3, 3) };

    public string Senha => _senha.Text.Trim();
    public bool Esquecer => _esquecer.Checked;

    public SenhaECelulares(Configuracao config, Font fonte, Icon icone)
    {
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        (Font, Icon, Text) = (fonte, icone, "Senha e celulares");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _senha.Text = config.Senha;
        _esquecer.Text = $"Esquecer os celulares aprovados ({config.QuantosAprovados})";
        _esquecer.Enabled = config.QuantosAprovados > 0;
        var salvar = Janela.Botao("Salvar");
        var cancelar = Janela.Botao("Cancelar");
        salvar.DialogResult = DialogResult.OK;
        cancelar.DialogResult = DialogResult.Cancel;
        (AcceptButton, CancelButton) = (salvar, cancelar);
        _senha.TextChanged += (_, _) => salvar.Enabled = Senha.Length >= Configuracao.SenhaMinima;

        var botoes = new FlowLayoutPanel { AutoSize = true, Margin = new(0, 12, 0, 0) };
        botoes.Controls.AddRange([salvar, cancelar]);
        var tudo = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(20) };
        tudo.Controls.AddRange([Janela.Rotulo($"Senha (pelo menos {Configuracao.SenhaMinima} caracteres):"), _senha,
            Janela.Rotulo("Trocar a senha desconecta os celulares, e cada um pede a nova."), _esquecer, botoes]);
        Controls.Add(tudo);
    }
}
