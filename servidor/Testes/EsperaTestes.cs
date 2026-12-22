using System.Security.AccessControl;
using System.Security.Principal;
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
            return Rodar(janela =>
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
            return Rodar(_ =>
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
                return Rodar(_ => soltar.Wait(20000));
            });
            Assert.False(devolvido);
        }
        finally { soltar.Set(); }
    }

    [Fact]
    public async Task Desistir_antes_do_sim_impede_a_instalacao()
    {
        using var ficha = new Ficha();
        var devolvido = await NaThreadDeJanelas(() =>
        {
            using var relogio = new System.Windows.Forms.Timer { Interval = 50 };
            relogio.Tick += (_, _) => { relogio.Stop(); Application.OpenForms.OfType<Espera>().Single().Close(); };
            relogio.Start();
            return Espera.Rodar(_ => { Thread.Sleep(300); return true; }, ficha, "Instalando...");
        });
        Assert.False(devolvido);
        Assert.False(Ficha.Pegar(ficha.Id), "um \"Sim\" atrasado ainda instalaria");
    }

    [Fact]
    public async Task Desistir_depois_do_sim_espera_o_fim_e_devolve_o_resultado()
    {
        using var ficha = new Ficha();
        var comecou = new ManualResetEventSlim();
        var tentou = new ManualResetEventSlim();
        var (aberta, texto) = (false, "");
        var devolvido = await NaThreadDeJanelas(() =>
        {
            using var relogio = new System.Windows.Forms.Timer { Interval = 50 };
            relogio.Tick += (_, _) =>
            {
                if (!comecou.IsSet) return;
                relogio.Stop();
                var janela = Application.OpenForms.OfType<Espera>().Single();
                janela.Close();
                (aberta, texto) = (janela.Visible, janela.Controls[0].Controls[0].Text);
                tentou.Set();
            };
            relogio.Start();
            return Espera.Rodar(_ =>
            {
                var pegou = Ficha.Pegar(ficha.Id);
                comecou.Set();
                return tentou.Wait(5000) && pegou;
            }, ficha, "Instalando...");
        });
        Assert.True(aberta, "a janela fechou no meio da instalação");
        Assert.Equal("Instalando...", texto);
        Assert.True(devolvido);
    }

    [Fact]
    public void Ficha_vale_uma_vez_e_so_enquanto_quem_pediu_existe()
    {
        var ficha = new Ficha();
        Assert.True(Ficha.Pegar(ficha.Id));
        Assert.False(Ficha.Pegar(ficha.Id));
        Assert.False(ficha.Pegar());
        ficha.Dispose();
        var outra = new Ficha();
        outra.Dispose();
        Assert.False(Ficha.Pegar(outra.Id));
    }

    [Fact]
    public void Administrador_de_outra_conta_consegue_abrir_os_eventos()
    {
        using var evento = Sistema.CriarEvento(@"Local\ControlePC.teste." + Guid.NewGuid().ToString("N"));
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var regra = evento.GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<EventWaitHandleAccessRule>().Single(r => r.IdentityReference.Equals(admins));
        Assert.True(regra.EventWaitHandleRights.HasFlag(EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize));
    }

    static bool Rodar(Func<nint, bool> trabalho)
    {
        using var ficha = new Ficha();
        return Espera.Rodar(trabalho, ficha, "Instalando...");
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