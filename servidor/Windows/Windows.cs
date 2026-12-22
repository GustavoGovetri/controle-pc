using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;

namespace ControlePC;

/// <summary>Regra de entrada no Firewall do Windows. Vale só para aparelhos da rede local.</summary>
static class Firewall
{
    const string Regra = "Controle PC";

    public static bool Liberado(int porta)
    {
        try
        {
            dynamic politica = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
            var regra = politica.Rules.Item(Regra);
            return regra.Enabled && regra.LocalPorts == porta.ToString()
                && string.Equals(regra.ApplicationName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; } // a regra ainda não existe
    }

    /// <summary>Precisa de administrador.</summary>
    public static void Liberar(int porta, string exe)
    {
        // Se o aviso do Windows foi fechado antes, ficou uma regra de bloqueio, que vence a de permissão.
        Sistema.Rodar("netsh.exe", "advfirewall", "firewall", "delete", "rule", "name=all", "dir=in", $"program={exe}");
        Remover();
        Sistema.Exigir("netsh.exe", "advfirewall", "firewall", "add", "rule", $"name={Regra}", "dir=in", "action=allow",
            $"program={exe}", "protocol=TCP", $"localport={porta}", "remoteip=localsubnet", "profile=any");
    }

    public static void Remover() => Sistema.Rodar("netsh.exe", "advfirewall", "firewall", "delete", "rule", $"name={Regra}");
}

static class InicioComWindows
{
    const string Chave = @"Software\Microsoft\Windows\CurrentVersion\Run", Nome = "ControlePC";
    static string Comando => $"\"{Environment.ProcessPath}\" --minimizado";

    public static bool Ativo
    {
        get
        {
            using var chave = Registry.CurrentUser.OpenSubKey(Chave);
            return chave?.GetValue(Nome) as string == Comando;
        }
        set
        {
            using var chave = Registry.CurrentUser.CreateSubKey(Chave);
            if (value) chave.SetValue(Nome, Comando);
            else chave.DeleteValue(Nome, throwOnMissingValue: false);
        }
    }

    /// <summary>Se a opção foi marcada em outra cópia do programa, passa a abrir esta. Não liga a opção de quem a desligou.</summary>
    public static void ApontarParaEsteExe()
    {
        using var chave = Registry.CurrentUser.OpenSubKey(Chave, writable: true);
        if (PrecisaCorrigir(chave?.GetValue(Nome) as string, Comando)) chave!.SetValue(Nome, Comando);
    }

    internal static bool PrecisaCorrigir(string? atual, string esperado) => atual is not null && atual != esperado;
}

/// <summary>
/// Cópia em Arquivos de Programas, com o serviço que alcança as janelas de administrador. Tem de ser lá: um serviço
/// com poder total não pode rodar um arquivo que qualquer programa do usuário consiga trocar.
/// </summary>
static class Instalacao
{
    static readonly string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ControlePC");
    public static readonly string Exe = Path.Combine(Pasta, "ControlePC.exe");
    static readonly string Atalho = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Controle PC.lnk");
    const string Desinstalar = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ControlePC";

    public static bool RodandoInstalado => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// O Windows ligou e chamou a cópia antiga, de antes da instalação: quem deve abrir é a instalada, que liga o ajudante.
    /// Com --dados não, porque a instalada abriria com outra pasta.
    /// </summary>
    internal static bool DeveAbrirInstalada(string[] args, bool rodandoInstalado, bool instalado) =>
        instalado && !rodandoInstalado && args.Contains("--minimizado") && !args.Contains("--local") && !args.Contains("--dados");

    /// <summary>Há uma cópia instalada, e ela é diferente deste programa.</summary>
    public static bool Desatualizada
    {
        get
        {
            if (RodandoInstalado || !File.Exists(Exe)) return false;
            using FileStream esta = File.OpenRead(Environment.ProcessPath!), instalada = File.OpenRead(Exe);
            return esta.Length != instalada.Length || !SHA256.HashData(esta).AsSpan().SequenceEqual(SHA256.HashData(instalada));
        }
    }

    /// <summary>Precisa de administrador.</summary>
    public static void Instalar(int porta)
    {
        Directory.CreateDirectory(Pasta);
        var antigo = Exe + ".antigo";
        File.Delete(antigo);
        if (File.Exists(Exe)) File.Move(Exe, antigo); // o Windows deixa mudar o nome de um programa aberto, mas não gravar por cima
        File.Copy(Environment.ProcessPath!, Exe);
        try { File.Delete(antigo); }
        catch (UnauthorizedAccessException) { /* ainda aberto; sai na próxima vez */ }

        var comando = $"\"{Exe}\" --servico";
        if (Sistema.Rodar("sc.exe", "config", Servico.Nome, "binPath=", comando, "start=", "demand") != 0)
            Sistema.Exigir("sc.exe", "create", Servico.Nome, "binPath=", comando, "start=", "demand", "DisplayName=", "Controle PC");
        Sistema.Rodar("sc.exe", "description", Servico.Nome, "Permite que o celular controle também as janelas de administrador e a tela de bloqueio.");
        // O padrão do Windows mais "RP" para IU: quem está usando o PC pode ligar o serviço, mas não alterá-lo.
        Sistema.Exigir("sc.exe", "sdset", Servico.Nome, "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)");
        Firewall.Liberar(porta, Exe);

        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var atalho = shell.CreateShortcut(Atalho);
        atalho.TargetPath = Exe;
        atalho.Save();

        using var chave = Registry.LocalMachine.CreateSubKey(Desinstalar);
        chave.SetValue("DisplayName", "Controle PC");
        chave.SetValue("DisplayVersion", Application.ProductVersion);
        chave.SetValue("DisplayIcon", Exe);
        chave.SetValue("UninstallString", $"\"{Exe}\" --desinstalar");
        chave.SetValue("NoModify", 1);
        chave.SetValue("NoRepair", 1);
    }

    /// <summary>Precisa de administrador. A senha e os controles do usuário ficam onde estão.</summary>
    public static void Remover()
    {
        Sistema.Rodar("sc.exe", "delete", Servico.Nome);
        Firewall.Remover();
        InicioComWindows.Ativo = false;
        File.Delete(Atalho);
        Registry.LocalMachine.DeleteSubKey(Desinstalar, throwOnMissingSubKey: false);
        // Um programa não consegue se apagar enquanto roda; o cmd espera uns segundos e apaga.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"{Pasta}\"")
        {
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
        })?.Dispose();
    }
}

/// <summary>
/// Vale por uma tentativa de instalar. Quem pega primeiro decide: a cópia que roda como administrador, e aí instala, ou
/// quem clicou em Desistir, e aí um "Sim" atrasado não faz nada.
/// </summary>
sealed class Ficha : IDisposable
{
    const string Prefixo = @"Local\ControlePC.ficha.";
    readonly EventWaitHandle _evento;

    public string Id { get; } = Guid.NewGuid().ToString("N");

    public Ficha() => _evento = Sistema.CriarEvento(Prefixo + Id, sinalizado: true);

    public bool Pegar() => _evento.WaitOne(0);

    /// <summary>Do lado do administrador. Falso se já foi usada ou se quem pediu desistiu ou fechou.</summary>
    public static bool Pegar(string id)
    {
        if (!EventWaitHandle.TryOpenExisting(Prefixo + id, out var evento)) return false;
        using (evento) return evento.WaitOne(0);
    }

    public void Dispose() => _evento.Dispose();
}

static class Sistema
{
    /// <summary>
    /// Evento que a cópia que roda como administrador também consegue abrir. Numa conta comum, quem confirma o pedido do
    /// Windows é outra conta, e sem isto ela seria barrada.
    /// </summary>
    public static EventWaitHandle CriarEvento(string nome, bool sinalizado = false)
    {
        using var eu = WindowsIdentity.GetCurrent();
        var acesso = new EventWaitHandleSecurity();
        acesso.AddAccessRule(new(eu.User!, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        acesso.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
        return EventWaitHandleAcl.Create(sinalizado, EventResetMode.AutoReset, nome, out _, acesso);
    }

    static readonly TimeSpan Limite = TimeSpan.FromMinutes(1);

    public static int Rodar(string programa, params string[] argumentos)
    {
        var inicio = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, programa)) { CreateNoWindow = true };
        foreach (var a in argumentos) inicio.ArgumentList.Add(a);
        using var p = Process.Start(inicio)!;
        if (!p.WaitForExit(Limite)) // a janela de quem espera não fecha no meio da instalação
        {
            p.Kill();
            throw new InvalidOperationException($"Uma etapa do Windows demorou demais e foi interrompida ({programa} {argumentos[0]}).");
        }
        return p.ExitCode;
    }

    public static void Exigir(string programa, params string[] argumentos)
    {
        if (Rodar(programa, argumentos) is not 0 and var codigo)
            throw new InvalidOperationException($"O Windows recusou uma etapa ({programa} {argumentos[0]}, erro {codigo}).");
    }

    /// <summary>
    /// Roda outra cópia deste programa como administrador e espera ela terminar. Falso se o usuário recusar ou se der erro.
    /// Quem tem janela chama por <see cref="Espera"/>, para ela não congelar.
    /// </summary>
    /// <param name="janela">Quem pede. Sem isso, o Windows pode deixar o pedido só piscando na barra de tarefas.</param>
    public static bool Elevar(string argumentos, nint janela = 0)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, argumentos)
            {
                Verb = "runas",
                UseShellExecute = true,
                ErrorDialog = janela != 0, // o .NET só informa a janela ao Windows com isto ligado
                ErrorDialogParentHandle = janela,
            });
            p?.WaitForExit();
            // Com 1, a outra cópia já mostrou o motivo. Qualquer outro código é ela ter quebrado sem dizer nada.
            if (p?.ExitCode is not (null or 0 or 1) and var codigo)
                throw new InvalidOperationException($"O programa parou no meio e nada foi concluído (erro 0x{codigo:X8}).");
            return p?.ExitCode == 0;
        }
        catch (Win32Exception) { return false; }
    }
}
