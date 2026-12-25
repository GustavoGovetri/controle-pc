package com.controlepc.app

import android.app.Application
import android.os.Build
import android.provider.Settings.Global
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.onEach
import kotlinx.coroutines.flow.receiveAsFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

/** Um toque prende o modificador para a próxima tecla; outro toque o trava até ser desligado. */
enum class Sticky { Once, Locked }

private const val BACKGROUND_LIMIT_MS = 60_000L

/** Sobrevive à rotação da tela, e com ela a conexão. */
class AppViewModel(app: Application) : AndroidViewModel(app), PadOutput {
    private val network = LocalNetwork(app)
    val store = Store(app)
    val link = Link(viewModelScope, network::bind, deviceName(app), store.deviceId, store, store::remember)
    val pad = PadGestures(this)

    private val noticeQueue = Channel<String>(8, BufferOverflow.DROP_OLDEST)

    /** Avisos curtos na tela. */
    val notices = noticeQueue.receiveAsFlow()

    /** Pedidos de vibração curta; quem vibra é a tela. */
    val ticks = MutableSharedFlow<Unit>(extraBufferCapacity = 1, onBufferOverflow = BufferOverflow.DROP_OLDEST)

    val modifiers = mutableStateMapOf<String, Sticky>()

    /** Controle aberto na aba Controles; nulo mostra a lista. */
    var openControl by mutableStateOf<Control?>(null)

    /** Só procura enquanto a tela de conexão está aberta. */
    val discovered: StateFlow<List<Pc>> = network.discover()
        .onEach { it.forEach(::onDiscovered) }
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(1_000), emptyList())

    private val heldButtons = mutableSetOf<String>()
    private var started = false
    private var backgroundTimer: Job? = null
    private val networkWatch = network.onAvailable(link::retrySoon)

    init {
        viewModelScope.launch { link.errors.collect(::notify) }
        viewModelScope.launch {
            store.settings.collect {
                pad.pointerSpeed = it.pointerSpeed
                pad.scrollSpeed = it.scrollSpeed
                pad.invertScroll = it.invertScroll
            }
        }
    }

    override fun onCleared() = networkWatch.close()

    // Conexão

    /** Ao abrir o app: o link do QR code, se veio de um, ou o último PC usado. */
    fun start(pairingLink: String?) {
        if (started) return
        started = true
        if (pairingLink != null) openPairingLink(pairingLink) else store.pcs.value.firstOrNull()?.let(link::connect)
    }

    fun openPairingLink(text: String) {
        val pairing = parsePairingLink(text)
        if (pairing != null) link.connect(pairing.pc, pairing.password) else notify("Este QR code não é do Controle PC.")
    }

    /** O roteador deu outro IP a um PC conhecido: guarda o novo e, se a tentativa estava no antigo, troca. */
    private fun onDiscovered(pc: Pc) {
        val old = pc.outdatedIn(store.pcs.value) ?: return
        if (!network.isOnLocalNetwork(pc.host)) return
        val trying = when (val state = link.state.value) {
            is LinkState.Connecting -> state.pc
            is LinkState.Failed -> state.pc.takeUnless { state.answered }
            else -> null
        }
        store.updateAddress(pc)
        if (trying?.sameAddress(old) == true) link.connect(pc)
    }

    /** Volta para a tela de conexão e fica nela até o usuário escolher um PC. */
    fun disconnect() {
        openControl = null
        modifiers.clear()
        link.disconnect()
    }

    fun onForeground() {
        backgroundTimer?.cancel()
        link.onForeground()
    }

    fun onBackground() {
        link.onBackground()
        backgroundTimer?.cancel()
        backgroundTimer = viewModelScope.launch {
            delay(BACKGROUND_LIMIT_MS)
            link.suspendInBackground()
        }
    }

    // Mouse

    override fun move(x: Int, y: Int) = link.motion("move", x, y)
    override fun scroll(x: Int, y: Int) = link.motion("scroll", x, y)

    override fun click(button: String) {
        tick()
        link.send(ClientMessage.click(button))
    }

    override fun down(button: String) {
        tick()
        link.send(ClientMessage.down(button))
    }

    override fun up(button: String) = link.send(ClientMessage.up(button))

    fun holdButton(button: String) {
        heldButtons += button
        pad.buttonHeld = true
        down(button)
    }

    fun releaseButton(button: String) {
        heldButtons -= button
        pad.buttonHeld = heldButtons.isNotEmpty()
        up(button)
    }

    // Teclado

    fun toggleModifier(name: String) {
        tick()
        when (modifiers[name]) {
            null -> modifiers[name] = Sticky.Once
            Sticky.Once -> modifiers[name] = Sticky.Locked
            Sticky.Locked -> modifiers.remove(name)
        }
    }

    /** Modificadores para a próxima tecla, na ordem de apertar. Solta os que valiam só para ela. */
    fun takeModifiers(): List<String> {
        val active = Keys.modifierNames.filter { it in modifiers }
        active.forEach { if (modifiers[it] == Sticky.Once) modifiers.remove(it) }
        return active
    }

    fun press(keys: List<String>) = link.send(ClientMessage.key(keys.distinct()))

    /** Repete no PC uma mudança do campo de texto. Verdadeiro se virou atalho, e o campo deve esquecer a letra. */
    fun type(edit: Edit): Boolean {
        val oneKey = when {
            modifiers.isEmpty() -> null
            edit.backspaces == 1 && edit.text.isEmpty() -> listOf("backspace")
            edit.backspaces == 0 && edit.text.length == 1 -> keysFor(edit.text[0])
            else -> null
        }
        if (oneKey != null) {
            press(takeModifiers() + oneKey)
            return true
        }
        repeat(edit.backspaces) { press(listOf("backspace")) }
        ClientMessage.text(edit.text).forEach(link::send)
        return false
    }

    fun runControl(control: String, button: String) = link.send(ClientMessage.run(control, button))

    fun notify(text: String) {
        noticeQueue.trySend(text)
    }

    fun tick() {
        if (store.settings.value.haptics) ticks.tryEmit(Unit)
    }

    private fun deviceName(app: Application): String =
        Global.getString(app.contentResolver, Global.DEVICE_NAME)?.ifBlank { null } ?: Build.MODEL
}
