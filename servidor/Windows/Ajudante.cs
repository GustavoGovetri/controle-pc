using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;

namespace ControlePC;

/* O pedido de administrador (UAC) e a tela de bloqueio ficam numa área de trabalho protegida, que só um programa da
   conta SYSTEM alcança. São três peças, todas neste mesmo .exe:
     - o programa normal, que fala com o celular e continua sem privilégio nenhum;
     - o serviço, que o programa liga quando abre; ele só cria o ajudante na sessão certa e termina;
     - o ajudante, que recebe do programa movimentos e teclas (nada além disso) e sai quando o programa fecha. */

/// <summary>O que passa pelo canal entre o programa e o ajudante.</summary>
static class Canal
{
    public const byte Mover = 1, Rolar = 2, Botao = 3, Texto = 4, Teclas = 5;
    public static string Nome(int sessao) => $"ControlePC.ajudante.{sessao}";
}

/// <summary>Lado do programa: manda para o ajudante, se ele estiver instalado.</summary>
/// <param name="ligarServico">Faz nascer o ajudante da sessão dada.</param>
/// <param name="canal">Só os testes mudam, para não disputar o canal com o programa instalado.</param>
sealed class LigacaoComAjudante(Action<int> ligarServico, string? canal = null) : IDisposable
{
    readonly Lock _trava = new();
    readonly CancellationTokenSource _fim = new();
    readonly AutoResetEvent _caiu = new(true);
    BinaryWriter? _saida;

    public bool Ligado { get { lock (_trava) return _saida is not null; } }
    public event Action? Mudou;

    public void Iniciar() => new Thread(Manter) { IsBackground = true, Name = "Ajudante" }.Start();

    void Manter()
    {
        while (!_fim.IsCancellationRequested)
        {
            _caiu.WaitOne();
            for (var espera = 1; !_fim.IsCancellationRequested && !Ligar(); espera = Math.Min(espera * 2, 60))
                if (_fim.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(espera))) return;
            Mudou?.Invoke();
        }
    }

    bool Ligar()
    {
        NamedPipeClientStream? cano = null;
        try
        {
            var sessao = Process.GetCurrentProcess().SessionId;
            ligarServico(sessao);
            cano = new(".", canal ?? Canal.Nome(sessao), PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            cano.Connect(5000);
            lock (_trava) _saida = new(new BufferedStream(cano));
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or System.TimeoutException or IOException or UnauthorizedAccessException)
        {
            cano?.Dispose();
            return false;
        }
    }

    /// <summary>Falso quando não há ajudante; aí o próprio programa executa.</summary>
    public bool Enviar(Action<BinaryWriter> escrever)
    {
        lock (_trava)
        {
            if (_saida is null) return false;
            try
            {
                escrever(_saida);
                _saida.Flush();
                return true;
            }
            catch (IOException)
            {
                Largar();
                _caiu.Set();
                return false;
            }
        }
    }

    void Largar()
    {
        try { _saida?.Dispose(); }
        catch (IOException) { }
        _saida = null;
    }

    public void Dispose()
    {
        _fim.Cancel();
        _caiu.Set();
        lock (_trava) Largar();
    }
}

/// <summary>Lado do ajudante, que roda como SYSTEM.</summary>
static class Ajudante
{
    static readonly TimeSpan PrazoParaLigar = TimeSpan.FromSeconds(20);

    public static void Rodar(string? canal = null)
    {
        SetProcessDpiAwarenessContext(-4); // coordenadas em pixels de verdade, como no programa
        var acesso = new PipeSecurity();
        acesso.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        acesso.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        acesso.AddAccessRule(new(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        // Se já houver um ajudante nesta sessão, FirstPipeInstance faz este falhar; Programa trata o erro.
        using var cano = NamedPipeServerStreamAcl.Create(canal ?? Canal.Nome(Process.GetCurrentProcess().SessionId), PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, acesso);

        using (var prazo = new CancellationTokenSource(PrazoParaLigar))
            try { cano.WaitForConnectionAsync(prazo.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { return; }
        if (DoProprioPrograma(cano)) Atender(cano, new Entrada { SeguirAreaProtegida = true });
    }

    /// <summary>Só o Controle PC instalado, que um programa comum não consegue alterar, pode mandar comandos.</summary>
    static bool DoProprioPrograma(NamedPipeServerStream cano)
    {
        if (!GetNamedPipeClientProcessId(cano.SafePipeHandle, out var pid)) return false;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return string.Equals(p.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    public static void Atender(Stream origem, Entrada entrada)
    {
        var pressionados = new HashSet<string>();
        using var leitor = new BinaryReader(new BufferedStream(origem));
        try
        {
            while (true)
                switch (leitor.ReadByte())
                {
                    case Canal.Mover: entrada.Mover(leitor.ReadInt32(), leitor.ReadInt32()); break;
                    case Canal.Rolar: entrada.Rolar(leitor.ReadInt32(), leitor.ReadInt32()); break;
                    case Canal.Botao:
                        var (botao, apertar) = (leitor.ReadString(), leitor.ReadBoolean());
                        if (apertar) pressionados.Add(botao);
                        else pressionados.Remove(botao);
                        entrada.Botao(botao, apertar);
                        break;
                    case Canal.Texto: entrada.Texto(leitor.ReadString()); break;
                    case Canal.Teclas:
                        var codigos = new ushort[leitor.ReadByte()];
                        for (var i = 0; i < codigos.Length; i++) codigos[i] = leitor.ReadUInt16();
                        entrada.Teclas(codigos);
                        break;
                    default: return;
                }
        }
        catch (IOException) { /* o programa fechou */ }
        finally { foreach (var botao in pressionados) entrada.Botao(botao, false); }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint contexto);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle cano, out uint pid);
}

/// <summary>Liga, cria o ajudante na sessão de quem pediu e termina.</summary>
sealed class Servico : ServiceBase
{
    public const string Nome = "ControlePC";

    public Servico() => ServiceName = Nome;

    /// <summary>Chamado pelo programa normal; o serviço foi instalado de modo a permitir isso a quem usa o PC.</summary>
    public static void Ligar(int sessao)
    {
        using var servico = new ServiceController(Nome);
        if (servico.Status == ServiceControllerStatus.Stopped) servico.Start([sessao.ToString()]);
    }

    protected override void OnStart(string[] args)
    {
        if (args is [var texto] && uint.TryParse(texto, out var sessao) && sessao > 0) CriarAjudante(sessao);
        // Parar já aqui confundiria o Windows, que ainda espera o aviso de "ligado".
        Task.Delay(1000).ContinueWith(_ => Stop());
    }

    static void CriarAjudante(uint sessao)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ALL_ACCESS, out var meu)) return;
        nint copia = 0;
        try
        {
            if (!DuplicateTokenEx(meu, TOKEN_ALL_ACCESS, 0, 2, 1, out copia)) return;
            if (!SetTokenInformation(copia, TokenSessionId, ref sessao, sizeof(uint))) return;
            var inicio = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var comando = $"\"{Environment.ProcessPath}\" --ajudante\0".ToCharArray();
            if (!CreateProcessAsUser(copia, Environment.ProcessPath!, comando, 0, 0, false, CREATE_NO_WINDOW, 0,
                    Path.GetDirectoryName(Environment.ProcessPath), ref inicio, out var processo)) return;
            CloseHandle(processo.hThread);
            CloseHandle(processo.hProcess);
        }
        finally
        {
            if (copia != 0) CloseHandle(copia);
            CloseHandle(meu);
        }
    }

    const uint TOKEN_ALL_ACCESS = 0xF01FF, CREATE_NO_WINDOW = 0x08000000;
    const int TokenSessionId = 12;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public nint hProcess, hThread; public uint dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(nint processo, uint acesso, out nint token);
    [DllImport("advapi32.dll")] static extern bool DuplicateTokenEx(nint token, uint acesso, nint atributos, int nivel, int tipo, out nint novo);
    [DllImport("advapi32.dll")] static extern bool SetTokenInformation(nint token, int classe, ref uint valor, int tamanho);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern bool CreateProcessAsUser(nint token, string programa, char[] comando, nint a1, nint a2, bool herdar, uint opcoes,
        nint ambiente, string? pasta, ref STARTUPINFO inicio, out PROCESS_INFORMATION processo);
}
