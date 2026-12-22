using ControlePC;

namespace Testes;

/// <summary>A janela que aparece enquanto o Windows pede a confirmação de administrador.</summary>
public sealed class EsperaTestes
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Janela_continua_viva_e_devolve_o_resultado(bool resultado)
    {
        var batidas = 0;
        nint recebida = 0;
        var devolvido = await NaThreadDeJanelas(() =>
        {
            using var relogio = new System.Windows.Forms.Timer { Interval = 20 };
            relogio.Tick += (_, _) => Interlocked.Increment(ref batidas);
            relogio.Start();
            return Espera.Rodar(janela =>
            {
                recebida = janela;
                return SpinWait.SpinUntil(() => Volatile.Read(ref batidas) >= 5, 5000) && resultado;
            });
        });
        Assert.True(batidas >= 5, "a janela congelou durante a espera");
        Assert.NotEqual(0, recebida);
        Assert.Equal(resultado, devolvido);
    }

    [Fact]
    public async Task Pedido_para_fechar_no_meio_da_instalacao_espera_ela_acabar()
    {
        var pediu = new ManualResetEventSlim();
        var devolvido = await NaThreadDeJanelas(() =>
        {
            using var relogio = new System.Windows.Forms.Timer { Interval = 50 };
            relogio.Tick += (_, _) => { relogio.Stop(); Application.Exit(); pediu.Set(); };
            relogio.Start();
            return Espera.Rodar(_ =>
            {
                var chegou = pediu.Wait(5000);
                Thread.Sleep(200);
                return chegou;
            });
        });
        Assert.True(devolvido);
    }

    [Fact]
    public async Task Desistir_solta_o_programa_mesmo_com_o_pedido_parado()
    {
        var soltar = new ManualResetEventSlim();
        try
        {
            var devolvido = await NaThreadDeJanelas(() =>
            {
                using var relogio = new System.Windows.Forms.Timer { Interval = 100 };
                relogio.Tick += (_, _) => { relogio.Stop(); Application.OpenForms.OfType<Espera>().Single().Close(); };
                relogio.Start();
                return Espera.Rodar(_ => soltar.Wait(20000));
            });
            Assert.False(devolvido);
        }
        finally { soltar.Set(); }
    }

    static Task<bool> NaThreadDeJanelas(Func<bool> acao)
    {
        var fim = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { fim.SetResult(acao()); }
            catch (Exception e) { fim.SetException(e); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return fim.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}