using ControlePC;

namespace Testes;

/// <summary>"Iniciar com o Windows" depois de instalar, sem tocar no registro.</summary>
public sealed class InicioTestes
{
    const string Instalada = "\"C:\\Program Files\\ControlePC\\ControlePC.exe\" --minimizado";

    [Theory]
    [InlineData(null, false)] // opção desligada: continua desligada
    [InlineData(Instalada, false)]
    [InlineData("\"C:\\Users\\Ana\\Downloads\\ControlePC.exe\" --minimizado", true)]
    public void So_corrige_a_opcao_ligada_em_outra_copia(string? atual, bool corrigir) =>
        Assert.Equal(corrigir, InicioComWindows.PrecisaCorrigir(atual, Instalada));

    [Theory]
    [InlineData("--minimizado", false, true, true)]
    [InlineData("--minimizado", true, true, false)]            // já é a instalada
    [InlineData("--minimizado", false, false, false)]          // não há instalada
    [InlineData("", false, true, false)]                       // aberto pelo usuário: pergunta sobre a versão
    [InlineData("--minimizado --local", false, true, false)]
    [InlineData("--minimizado --dados C:\\x", false, true, false)]
    public void Copia_antiga_chamada_pelo_Windows_abre_a_instalada(string args, bool rodandoInstalado, bool instalado, bool abre) =>
        Assert.Equal(abre, Instalacao.DeveAbrirInstalada(args.Split(' ', StringSplitOptions.RemoveEmptyEntries), rodandoInstalado, instalado));
}
