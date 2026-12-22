extern alias linux;

using ControlePC;
using ComputadorLinux = linux::ControlePC.ComputadorLinux;
using MapaDoTeclado = linux::ControlePC.MapaDoTeclado;
using TecladoLinux = linux::ControlePC.TecladoLinux;
using Toque = linux::ControlePC.Toque;

namespace Testes;

public sealed class LinuxTestes
{
    // Um pedaço do teclado brasileiro (ABNT2), como o xkbcommon descreve: tecla, símbolo e caractere em cada nível.
    static readonly MapaDoTeclado Abnt2 = new([
        N(30, 'a'), N(30, 'A', shift: true), N(16, 'q'), N(16, '/', altGr: true), N(24, 'o'), N(49, 'n'), N(46, 'c'),
        N(39, 'ç'), N(39, 'Ç', shift: true), N(3, '2'), N(3, '@', shift: true), N(9, '8'), N(9, '*', shift: true), N(55, '*'),
        N(57, ' '), N(89, '/'), N(89, '?', shift: true), N(40, 0xFE53, 0), N(40, 0xFE52, 0, shift: true),
        N(26, 0xFE51, 0), N(26, 0xFE50, 0, shift: true), N(28, 0xFF0D, 0x0D),
    ]);

    static MapaDoTeclado.Nivel N(int codigo, uint simbolo, uint? caractere = null, bool shift = false, bool altGr = false) =>
        new(new(codigo, shift, altGr), simbolo, caractere ?? simbolo);

    [Fact]
    public void Texto_vira_as_teclas_do_teclado_brasileiro()
    {
        Assert.Equal([new(30, Shift: true), new(39), new(40), new(30), new(24)], Abnt2.Planejar("Ação"[..1] + "ção"));
        Assert.Equal([new Toque(26), new(30)], Abnt2.Planejar("á"));
        Assert.Equal([new Toque(26, Shift: true), new(30, Shift: true)], Abnt2.Planejar("À"));
        Assert.Equal([new Toque(40, Shift: true), new(57)], Abnt2.Planejar("^"));
        Assert.Equal([new Toque(3, Shift: true), new(28), new(15)], Abnt2.Planejar("@\r\n\t"));
    }

    [Fact]
    public void Prefere_o_jeito_com_menos_teclas()
    {
        Assert.Equal([new Toque(89)], Abnt2.Planejar("/"));
        Assert.Equal([new Toque(9, Shift: true)], Abnt2.Planejar("*")); // e não o * do teclado numérico, que dispensa o Shift
    }

    [Theory]
    [InlineData("👍")]
    [InlineData("a日")]
    [InlineData("é")] // este pedaço de teclado não tem a letra "e"
    public void Sem_a_tecla_o_texto_vai_pela_area_de_transferencia(string texto) => Assert.Null(Abnt2.Planejar(texto));

    [Fact]
    public void Caps_lock_vale_para_letras_inclusive_cedilha()
    {
        Assert.True(Abnt2.Letra(30));
        Assert.True(Abnt2.Letra(39));
        Assert.False(Abnt2.Letra(3));
        Assert.False(Abnt2.Letra(40));
    }

    [Fact]
    public void Atalho_usa_a_posicao_da_letra_no_teclado_do_usuario()
    {
        Assert.Equal(16, new MapaDoTeclado([N(16, 'a'), N(30, 'q')]).Tecla('a')); // francês
        Assert.Null(Abnt2.Tecla('@'));
    }

    [Fact]
    public void Tem_todas_as_teclas_do_protocolo_sem_repetir_codigo()
    {
        Assert.Equal(Nomes.Teclas.Order(), TecladoLinux.Codigos.Keys.Order());
        Assert.Equal(TecladoLinux.Codigos.Count, TecladoLinux.Codigos.Values.Distinct().Count());
        Assert.All(TecladoLinux.Codigos.Values, c => Assert.InRange(c, 1, TecladoLinux.UltimaTecla));
        Assert.Equal((11, 25, 50, 68, 88, 183, 194), (C("0"), C("p"), C("m"), C("f10"), C("f12"), C("f13"), C("f24")));
        static int C(string nome) => TecladoLinux.Codigos[nome];
    }

    [Fact]
    public void Controles_do_linux_sao_validos()
    {
        var dados = Directory.CreateTempSubdirectory("controlepc-teste").FullName;
        try
        {
            using var pasta = new PastaDeControles(Path.Combine(dados, "controles"), typeof(ComputadorLinux).Assembly);
            Assert.Empty(pasta.Erros);
            Assert.Equal(["midia", "video", "apresentacao", "navegador", "janelas", "programas", "energia"], pasta.Controles.Select(c => c.Id));
        }
        finally { Directory.Delete(dados, true); }
    }
}
