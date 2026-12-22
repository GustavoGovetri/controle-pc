package com.controlepc.app

import kotlin.math.abs
import kotlin.math.exp
import kotlin.math.hypot

const val LEFT = "left"
const val RIGHT = "right"
const val MIDDLE = "middle"

interface PadOutput {
    fun move(x: Int, y: Int)
    fun scroll(x: Int, y: Int)
    fun click(button: String)
    fun down(button: String)
    fun up(button: String)
}

/** Dedo encostado no touchpad, com a posição em dp. */
data class Finger(val id: Long, val x: Float, val y: Float)

/** Guarda a fração que não coube em um número inteiro, para o movimento lento não se perder. */
class Remainder {
    private var x = 0f
    private var y = 0f

    fun add(dx: Float, dy: Float, emit: (Int, Int) -> Unit) {
        x += dx
        y += dy
        val wholeX = x.toInt()
        val wholeY = y.toInt()
        x -= wholeX
        y -= wholeY
        if (wholeX != 0 || wholeY != 0) emit(wholeX, wholeY)
    }
}

/**
 * Quanto mais rápido o dedo, mais o cursor anda. A conta usa a velocidade em dp por segundo, com um filtro no tempo,
 * e por isso dá o mesmo resultado em telas de 60, 90 ou 120 Hz.
 */
class Acceleration {
    private var speed = -1f

    fun reset() {
        speed = -1f
    }

    /** Pixels do PC por dp do dedo. */
    fun gain(dx: Float, dy: Float, elapsedMs: Long): Float {
        if (elapsedMs > 0) {
            // Um dedo que ficou parado não manda eventos; o limite evita que o recomeço pareça lento demais.
            val seconds = minOf(elapsedMs, 40) / 1000f
            val now = hypot(dx, dy) / seconds
            speed = if (speed < 0) now else speed + (now - speed) * (1 - exp(-seconds / 0.025f))
        }
        val v = maxOf(speed, 0f)
        return SLOW + (FAST - SLOW) * v / (v + 600f)
    }

    private companion object {
        const val SLOW = 0.9f
        const val FAST = 4.2f
    }
}

/**
 * Transforma toques em mouse:
 * 1 dedo move, toque clica, tocar e logo arrastar segura o botão; 2 dedos rolam, toque de 2 dedos é o botão direito;
 * toque de 3 dedos é o botão do meio.
 */
class PadGestures(private val out: PadOutput) {
    var pointerSpeed = 1f
    var scrollSpeed = 1f
    var invertScroll = false

    /** Um botão da tela está pressionado: o touchpad só move, sem cliques nem rolagem. */
    var buttonHeld = false

    private enum class Mode { Idle, Pending, Move, Scroll, Drag, Ignore }

    private var mode = Mode.Idle
    private var fingers = emptyList<Finger>()
    private val origins = HashMap<Long, Finger>()
    private var maxFingers = 0
    private var startedAt = 0L
    private var lastEventAt = 0L
    private var lastTapAt = NEVER
    private var dragArmed = false

    // Movimento guardado enquanto ainda pode ser só um toque, ou até saber o eixo da rolagem.
    private var heldX = 0f
    private var heldY = 0f

    private var scrollVertical: Boolean? = null
    private val acceleration = Acceleration()
    private val moveRest = Remainder()
    private val scrollRest = Remainder()

    /** Recebe todos os dedos encostados a cada evento; lista vazia quando o último sai. */
    fun onFingers(now: Long, pressed: List<Finger>) {
        val before = fingers
        fingers = pressed
        if (before.isEmpty() && pressed.isNotEmpty()) begin(now)
        if (mode == Mode.Idle) return

        pressed.forEach { origins.putIfAbsent(it.id, it) }
        if (pressed.size > maxFingers) fingerAdded(pressed.size)

        var dx = 0f
        var dy = 0f
        var count = 0
        for (finger in pressed) {
            val old = before.find { it.id == finger.id } ?: continue
            dx += finger.x - old.x
            dy += finger.y - old.y
            count++
        }
        if (count > 0) travel(now, dx / count, dy / count)
        lastEventAt = now
        if (pressed.isEmpty()) finish(now)
    }

    /** O Android interrompeu o gesto (notificação, troca de tela, rotação). */
    fun cancel() {
        if (mode == Mode.Drag) out.up(LEFT)
        reset()
    }

    private fun begin(now: Long) {
        mode = if (buttonHeld) Mode.Move else Mode.Pending
        startedAt = now
        lastEventAt = now
        dragArmed = !buttonHeld && now - lastTapAt <= DRAG_WINDOW_MS
        maxFingers = 0
        heldX = 0f
        heldY = 0f
        scrollVertical = null
        acceleration.reset()
    }

    private fun fingerAdded(count: Int) {
        maxFingers = count
        heldX = 0f
        heldY = 0f
        if (count == 1 || buttonHeld) return
        dragArmed = false
        if (mode == Mode.Move || mode == Mode.Scroll) mode = if (count == 2) Mode.Scroll else Mode.Ignore
    }

    private fun travel(now: Long, dx: Float, dy: Float) {
        val gain = acceleration.gain(dx, dy, now - lastEventAt) * pointerSpeed
        when (mode) {
            Mode.Move, Mode.Drag -> moveRest.add(dx * gain, dy * gain, out::move)
            Mode.Scroll -> if (fingers.size == 2) scroll(dx, dy)
            Mode.Pending -> {
                heldX += dx
                heldY += dy
                decide(now, gain)
            }
            Mode.Idle, Mode.Ignore -> Unit
        }
    }

    /** Sai de "pode ser um toque" quando o dedo anda ou demora demais. */
    private fun decide(now: Long, gain: Float) {
        val moved = fingers.any { finger ->
            origins[finger.id]?.let { hypot(finger.x - it.x, finger.y - it.y) > SLOP_DP } == true
        }
        val late = now - startedAt > tapLimit()
        when {
            dragArmed -> if (moved) startDrag(now, gain)
            !moved && !late -> Unit
            maxFingers == 1 -> {
                mode = Mode.Move
                moveRest.add(heldX * gain, heldY * gain, out::move)
            }
            maxFingers == 2 && fingers.size == 2 -> {
                mode = Mode.Scroll
                scroll(0f, 0f)
            }
            else -> mode = Mode.Ignore
        }
    }

    /**
     * O toque anterior já foi enviado como clique. Se o botão descesse no mesmo ponto, o PC veria um clique duplo
     * (abriria o arquivo, maximizaria a janela). Andar alguns pixels antes de segurar evita isso.
     */
    private fun startDrag(now: Long, gain: Float) {
        mode = Mode.Drag
        val x = heldX * gain
        val y = heldY * gain
        val first = if (now - lastTapAt > DOUBLE_CLICK_MS) 0f else minOf(1f, DRAG_NUDGE_PX / maxOf(hypot(x, y), 0.01f))
        moveRest.add(x * first, y * first, out::move)
        out.down(LEFT)
        moveRest.add(x * (1 - first), y * (1 - first), out::move)
    }

    /** O conteúdo acompanha os dedos, como na tela do celular; a opção de inverter troca o sentido. */
    private fun scroll(dx: Float, dy: Float) {
        heldX += dx
        heldY += dy
        // Fica no eixo principal do gesto: uma rolagem vertical nunca sai perfeitamente reta.
        val vertical = scrollVertical ?: run {
            if (hypot(heldX, heldY) < AXIS_DP) return
            (abs(heldY) >= abs(heldX)).also { scrollVertical = it }
        }
        val units = UNITS_PER_DP * scrollSpeed * if (invertScroll) -1 else 1
        scrollRest.add(if (vertical) 0f else -heldX * units, if (vertical) heldY * units else 0f, out::scroll)
        heldX = 0f
        heldY = 0f
    }

    private fun finish(now: Long) {
        if (mode == Mode.Drag) out.up(LEFT)
        if (mode == Mode.Pending && !buttonHeld && now - startedAt <= tapLimit()) {
            when (maxFingers) {
                1 -> out.click(LEFT)
                2 -> out.click(RIGHT)
                3 -> out.click(MIDDLE)
            }
            lastTapAt = if (maxFingers == 1) now else NEVER
        }
        reset()
    }

    private fun reset() {
        mode = Mode.Idle
        fingers = emptyList()
        origins.clear()
    }

    private fun tapLimit() = if (maxFingers > 1) MULTI_TAP_MS else TAP_MS

    private companion object {
        const val NEVER = -1_000_000L
        const val TAP_MS = 220L
        const val MULTI_TAP_MS = 350L
        const val DRAG_WINDOW_MS = 220L
        const val DOUBLE_CLICK_MS = 700L
        const val DRAG_NUDGE_PX = 8f
        const val SLOP_DP = 6f
        const val AXIS_DP = 3f
        const val UNITS_PER_DP = 5f // 24 dp = um passo da roda (120)
    }
}
