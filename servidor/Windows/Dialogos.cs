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
