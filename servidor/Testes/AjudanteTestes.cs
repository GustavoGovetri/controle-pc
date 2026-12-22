using ControlePC;

namespace Testes;

/// <summary>O canal de verdade entre o programa e o ajudante, os dois neste processo e sem o serviço.</summary>
public sealed class AjudanteTestes
{
    [Fact]
    public async Task Programa_liga_manda_comandos_e_o_ajudante_sai_quando_ele_fecha()
    {
        var saiu = new TaskCompletionSource<Exception?>();
        var ligado = new TaskCompletionSource();
        var canal = "ControlePC.teste." + Guid.NewGuid().ToString("N");
        var ligacao = new LigacaoComAjudante(_ => new Thread(() =>
        {
            try { Ajudante.Rodar(canal); saiu.TrySetResult(null); }
            catch (Exception e) { saiu.TrySetResult(e); }
        }).Start(), canal);
        ligacao.Mudou += () => ligado.TrySetResult();
        var pc = new ComputadorWindows(ligacao);
        ligacao.Iniciar();
        await ligado.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(ligacao.Ligado);
        Assert.Null(pc.Impedimento());

        // Comandos sem efeito visível: o ponteiro fica onde está e F24 não faz nada.
        pc.Mover(0, 0);
        pc.Rolar(0, 0);
        pc.Texto("");
        pc.Teclas(["f24"]);
        Assert.True(ligacao.Ligado);
        Assert.Throws<ArgumentException>(() => pc.Botao("quarto", true));

        ligacao.Dispose();
        Assert.Null(await saiu.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(ligacao.Ligado);
    }

    [Fact]
    public void Ajudante_entende_a_sequencia_e_para_no_que_nao_conhece()
    {
        var dados = new MemoryStream();
        using (var w = new BinaryWriter(dados, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Canal.Mover); w.Write(0); w.Write(0);
            w.Write(Canal.Texto); w.Write("");
            w.Write(Canal.Teclas); w.Write((byte)0);
            w.Write((byte)99);
            w.Write(Canal.Mover);
        }
        dados.Position = 0;
        Ajudante.Atender(dados, new Entrada());
    }
}
