package com.controlepc.app

import android.os.SystemClock
import android.system.ErrnoException
import android.system.OsConstants
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import java.io.BufferedReader
import java.io.EOFException
import java.io.IOException
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.UnknownHostException
import java.util.Base64

sealed interface LinkState {
    data object Idle : LinkState
    data class Connecting(val pc: Pc) : LinkState

    /** O PC pediu uma senha que o app não tem. [note] diz o que houve, se não for a primeira vez. */
    data class NeedsPassword(val pc: Pc, val note: String? = null) : LinkState

    /** Senha certa; falta alguém clicar em Permitir no PC. */
    data class Pending(val pc: Pc) : LinkState

    /** [answered]: o servidor respondeu e não deixou entrar, e só o usuário pode tentar de novo. */
    data class Failed(val pc: Pc, val error: String, val answered: Boolean = false) : LinkState
    data class Online(val pc: Pc) : LinkState

    /** Já esteve conectado e a conexão caiu; tenta de novo sozinho. */
    data class Retrying(val pc: Pc) : LinkState
}

private const val CONNECT_TIMEOUT_MS = 4_000
private const val HELLO_TIMEOUT_MS = 5_000
private const val IDLE_TIMEOUT_MS = 15_000
private const val PING_MS = 5_000L

/**
 * A conexão com o PC: um socket, um leitor e um único escritor. As funções públicas e o [scope] são da thread principal;
 * [bind] escolhe a rede do socket antes de conectar.
 */
class Link(
    private val scope: CoroutineScope,
    private val bind: (Socket, InetAddress) -> Unit,
    private val deviceName: String,
    private val deviceId: String,
    private val keys: PasswordKeys,
    private val onOnline: (Pc) -> Unit,
) {
    private val _state = MutableStateFlow<LinkState>(LinkState.Idle)
    private val _controls = MutableStateFlow<List<Control>>(emptyList())
    private val _errors = MutableSharedFlow<String>(extraBufferCapacity = 8, onBufferOverflow = BufferOverflow.DROP_OLDEST)

    val state: StateFlow<LinkState> = _state.asStateFlow()
    val controls: StateFlow<List<Control>> = _controls.asStateFlow()

    /** Mensagens `error` do servidor. */
    val errors: SharedFlow<String> = _errors.asSharedFlow()

    private val mainThread = scope.coroutineContext.minusKey(Job)
    private val outbox = Outbox()
    private val outboxSignal = Channel<Unit>(Channel.CONFLATED)
    private val retryNow = Channel<Unit>(Channel.CONFLATED)
    private val foreground = MutableStateFlow(true)
    private var job: Job? = null

    @Volatile
    private var lastReceivedAt = 0L

    /** [password] só é usada se o PC pedir uma senha que o app ainda não conhece. */
    fun connect(pc: Pc, password: String? = null) = start(pc, LinkState.Connecting(pc), password)

    fun disconnect() {
        job?.cancel()
        _state.value = LinkState.Idle
    }

    fun send(line: String) = enqueue { put(line) }

    fun motion(type: String, x: Int, y: Int) = enqueue { motion(type, x, y) }

    private inline fun enqueue(action: Outbox.() -> Unit) {
        if (_state.value !is LinkState.Online) return
        outbox.action()
        outboxSignal.trySend(Unit)
    }

    /** O Wi-Fi voltou: não espera o resto do intervalo. */
    fun retrySoon() {
        retryNow.trySend(Unit)
    }

    /** Em segundo plano uma conexão que caiu fica como está até o app voltar. */
    fun onBackground() {
        foreground.value = false
    }

    /** Muito tempo em segundo plano: fecha a conexão, mas lembra do PC para [onForeground]. */
    fun suspendInBackground() {
        val pc = (_state.value as? LinkState.Online)?.pc ?: return
        job?.cancel()
        _state.value = LinkState.Retrying(pc)
    }

    fun onForeground() {
        foreground.value = true
        when (val now = _state.value) {
            is LinkState.Retrying -> if (job?.isActive == true) retrySoon() else start(now.pc, now)
            // O celular dormiu e a conexão pode ter morrido sem aviso.
            is LinkState.Online -> if (SystemClock.elapsedRealtime() - lastReceivedAt > 2 * PING_MS) {
                start(now.pc, LinkState.Retrying(now.pc))
            }
            else -> Unit
        }
    }

    private fun start(target: Pc, initial: LinkState, password: String? = null) {
        val previous = job
        previous?.cancel()
        _state.value = initial
        job = scope.launch {
            previous?.cancelAndJoin()
            _state.value = initial
            var pc = target
            var onlineSince = 0L
            var failures = 0
            while (true) {
                val error = try {
                    session(pc, password) { welcome ->
                        pc = pc.copy(name = welcome.name.ifBlank { pc.name }, os = welcome.os)
                        onlineSince = SystemClock.elapsedRealtime()
                        _controls.value = welcome.controls
                        _state.value = LinkState.Online(pc)
                        onOnline(pc)
                    }
                    IOException()
                } catch (e: IOException) {
                    ensureActive() // desconectar também fecha o socket e chega aqui como erro de leitura
                    e
                }
                val end = when {
                    error is EntryStopped -> error.state
                    _state.value is LinkState.Pending ->
                        LinkState.Failed(pc, "A conexão caiu antes de alguém clicar em Permitir no computador.")
                    _state.value is LinkState.Connecting -> LinkState.Failed(pc, connectionError(pc, error))
                    else -> null // já esteve conectado
                }
                if (end != null) {
                    _state.value = end
                    return@launch
                }
                _state.value = LinkState.Retrying(pc)
                foreground.first { it }
                // Depois de uma conexão estável tenta quase na hora; em seguida 1, 2, 4 e 8 segundos.
                if (SystemClock.elapsedRealtime() - onlineSince > IDLE_TIMEOUT_MS && onlineSince > 0) {
                    failures = 0
                    onlineSince = 0
                }
                val wait = if (failures == 0) 200L else 1000L shl minOf(failures - 1, 3)
                failures++
                retryNow.tryReceive() // descarta um aviso antigo
                withTimeoutOrNull(wait) { retryNow.receive() }
            }
        }
    }

    /** Só termina com exceção: [IOException] quando a conexão cai, ou cancelamento. */
    private suspend fun session(
        pc: Pc,
        password: String?,
        onWelcome: (ServerMessage.Welcome) -> Unit,
    ) = withContext(Dispatchers.IO) {
        val socket = Socket()
        // Fechar o socket é o único jeito de destravar connect(), readLine() e write() quando a corrotina termina.
        launch(start = CoroutineStart.UNDISPATCHED) {
            try {
                awaitCancellation()
            } finally {
                socket.close()
            }
        }
        val address = InetAddress.getByName(pc.host)
        bind(socket, address)
        socket.tcpNoDelay = true
        // Fila pequena no sistema: com a rede travada, os movimentos esperam somados no Outbox.
        socket.sendBufferSize = 16 * 1024
        socket.connect(InetSocketAddress(address, pc.port), CONNECT_TIMEOUT_MS)

        val output = socket.getOutputStream()
        val input = socket.getInputStream().bufferedReader()
        output.writeLine(ClientMessage.hello(deviceName, deviceId))
        socket.soTimeout = HELLO_TIMEOUT_MS
        val auth = readAuth(pc, input)
        val key = keyFor(pc, auth, password)
        output.writeLine(ClientMessage.auth(proof(key, Base64.getDecoder().decode(auth.nonce), deviceId)))

        socket.soTimeout = IDLE_TIMEOUT_MS
        outbox.clear()
        launch { writeLoop(output) }
        launch {
            while (true) {
                delay(PING_MS)
                outbox.put(ClientMessage.PING) // sem passar por send(), que só vale depois do welcome
                outboxSignal.trySend(Unit)
            }
        }
        var reply = readEntry(pc, input, auth.salt)
        keys.saveKey(auth.salt, key) // só aqui: sem `denied`, a senha estava certa
        while (reply !is ServerMessage.Welcome) {
            if (reply is ServerMessage.Pending) withContext(mainThread) { _state.value = LinkState.Pending(pc) }
            reply = readEntry(pc, input)
        }
        val welcome = reply
        withContext(mainThread) { onWelcome(welcome) }
        while (true) {
            val line = input.readLine() ?: throw IOException("O servidor fechou a conexão")
            lastReceivedAt = SystemClock.elapsedRealtime()
            when (val message = parseServerMessage(line)) {
                is ServerMessage.Controls -> _controls.value = message.controls
                is ServerMessage.Error -> _errors.tryEmit(message.message)
                else -> Unit
            }
        }
    }

    private fun readAuth(pc: Pc, input: BufferedReader): ServerMessage.Auth {
        val message = try {
            readEntry(pc, input)
        } catch (_: EOFException) {
            null
        } catch (_: SocketTimeoutException) {
            null // alguém aceitou a conexão e ficou mudo
        }
        return when (message) {
            is ServerMessage.Auth ->
                if (message.valid) message
                else refused(pc, "Este app não entendeu o pedido de senha do computador. Atualize o Controle PC nos dois.")
            // Sem pedir senha, é um servidor da versão 1.
            is ServerMessage.Welcome -> refused(pc, "Atualize o Controle PC no computador.")
            else -> throw NotOurServerException()
        }
    }

    /** A próxima mensagem da entrada. `denied` e `error` encerram a tentativa; [salt] é o da senha já enviada. */
    private fun readEntry(pc: Pc, input: BufferedReader, salt: String? = null): ServerMessage {
        while (true) {
            val line = input.readLine() ?: throw EOFException()
            lastReceivedAt = SystemClock.elapsedRealtime()
            when (val message = parseServerMessage(line)) {
                null -> Unit
                is ServerMessage.Error -> refused(pc, message.message)
                is ServerMessage.Denied -> when (message.reason) {
                    "password" -> {
                        salt?.let(keys::forgetKey)
                        throw EntryStopped(LinkState.NeedsPassword(pc, "Senha errada. Confira e tente de novo."))
                    }
                    "wait" -> refused(pc, "Muitas senhas erradas. Tente de novo em 1 minuto.")
                    else -> refused(pc, "O acesso foi recusado no computador.")
                }
                else -> return message
            }
        }
    }

    private fun refused(pc: Pc, error: String): Nothing =
        throw EntryStopped(LinkState.Failed(pc, error, answered = true))

    /** A chave guardada para o `salt` ou, na falta dela, a de [password]. */
    private fun keyFor(pc: Pc, auth: ServerMessage.Auth, password: String?): ByteArray {
        keys.key(auth.salt)?.let { return it }
        val reconnecting = _state.value is LinkState.Retrying
        if (password == null || reconnecting) {
            val note = "O computador pediu a senha de novo.".takeIf { reconnecting }
            throw EntryStopped(LinkState.NeedsPassword(pc, note))
        }
        return deriveKey(password, Base64.getDecoder().decode(auth.salt), auth.iterations.toInt())
    }

    private suspend fun writeLoop(output: OutputStream) {
        while (true) {
            when (val next = outbox.next(System.nanoTime())) {
                is Outbox.Next.Send -> output.writeLine(next.line)
                is Outbox.Next.Wait -> delay(next.nanos / 1_000_000 + 1)
                Outbox.Next.Empty -> outboxSignal.receive()
            }
        }
    }

    private fun OutputStream.writeLine(line: String) = write("$line\n".toByteArray())
}

private class NotOurServerException : IOException()

/** A entrada acabou sem acesso, e insistir sozinho não adianta: o app fica em [state] até o usuário agir. */
private class EntryStopped(val state: LinkState) : IOException()

private fun connectionError(pc: Pc, error: IOException): String {
    val errno = generateSequence<Throwable>(error) { it.cause }.filterIsInstance<ErrnoException>().firstOrNull()?.errno
    return when {
        error is NotOurServerException ->
            "Algo respondeu nesse endereço, mas não é o Controle PC. Confira o IP e a porta."
        error is UnknownHostException ->
            "Endereço não encontrado. Confira o que foi digitado ou use o IP mostrado na janela do servidor."
        errno == OsConstants.ECONNREFUSED ->
            "O PC está ligado, mas o servidor não respondeu. Abra o Controle PC no computador e confira a porta."
        pc.viaTailscale ->
            "O PC não respondeu pelo Tailscale. Confira se ele está ligado no celular e no PC, com a mesma conta, " +
                "e se o Controle PC está aberto no computador."
        errno == OsConstants.ENETUNREACH || errno == OsConstants.EHOSTUNREACH ->
            "O celular não achou caminho até o PC. Ligue o Wi-Fi na mesma rede do computador."
        else ->
            "O PC não respondeu. Confira se o celular está no mesmo Wi-Fi, se o servidor está aberto no PC " +
                "e se o firewall do computador permite o Controle PC."
    }
}
