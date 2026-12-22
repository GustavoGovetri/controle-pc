package com.controlepc.app

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs

class PadGesturesTest {
    private val log = mutableListOf<String>()
    private var movedX = 0
    private var movedY = 0
    private var scrolledX = 0
    private var scrolledY = 0

    private val pad = PadGestures(object : PadOutput {
        override fun move(x: Int, y: Int) {
            movedX += x
            movedY += y
            if (log.lastOrNull() != "move") log += "move"
        }

        override fun scroll(x: Int, y: Int) {
            scrolledX += x
            scrolledY += y
            if (log.lastOrNull() != "scroll") log += "scroll"
        }

        override fun click(button: String) { log += "click $button" }
        override fun down(button: String) { log += "down $button" }
        override fun up(button: String) { log += "up $button" }
    })

    private fun fingers(vararg positions: Pair<Float, Float>) =
        positions.mapIndexed { id, (x, y) -> Finger(id.toLong(), x, y) }

    private fun tap(at: Long, count: Int = 1, holdMs: Long = 60) {
        val down = fingers(*Array(count) { 100f + 60 * it to 100f })
        pad.onFingers(at, down)
        pad.onFingers(at + holdMs, emptyList())
    }

    /** Arrasta [count] dedos em linha reta, com um evento a cada [stepMs]. */
    private fun drag(at: Long, dx: Float, dy: Float, ms: Long, stepMs: Long = 8, count: Int = 1, lift: Boolean = true) {
        for (t in 0..ms step stepMs) {
            val part = t.toFloat() / ms
            pad.onFingers(at + t, fingers(*Array(count) { 100f + 60 * it + dx * part to 100f + dy * part }))
        }
        if (lift) pad.onFingers(at + ms + stepMs, emptyList())
    }

    @Test
    fun `toques de 1, 2 e 3 dedos`() {
        tap(0)
        tap(1000, count = 2)
        tap(2000, count = 3)
        tap(3000, count = 4)
        assertEquals(listOf("click left", "click right", "click middle"), log)
    }

    @Test
    fun `dois toques rapidos sao dois cliques sem mexer o cursor`() {
        pad.onFingers(0, fingers(100f to 100f))
        pad.onFingers(30, fingers(102f to 101f)) // o dedo sempre treme um pouco
        pad.onFingers(60, emptyList())
        assertEquals(listOf("click left"), log) // o primeiro sai na hora
        tap(150)
        assertEquals(listOf("click left", "click left"), log)
    }

    @Test
    fun `toque demorado nao clica`() {
        tap(0, holdMs = 600)
        tap(2000, count = 2, holdMs = 600)
        assertEquals(emptyList<String>(), log)
    }

    @Test
    fun `tocar e arrastar segura o botao, depois de sair do ponto do clique`() {
        tap(0)
        drag(150, 80f, 0f, 200)
        assertEquals(listOf("click left", "move", "down left", "move", "up left"), log)
        assertTrue(movedX > 80)
    }

    @Test
    fun `gesto interrompido solta o botao`() {
        tap(0)
        drag(150, 80f, 0f, 200, lift = false)
        pad.cancel()
        pad.cancel()
        assertEquals("up left", log.last())
        assertEquals(1, log.count { it == "up left" })
        log.clear()
        drag(5000, 80f, 0f, 200)
        assertEquals(listOf("move"), log)
    }

    @Test
    fun `movimento lento nao se perde`() {
        // 30 dp em 6 segundos: 0,04 dp por evento, bem menos que um pixel.
        drag(0, 30f, -30f, 6000)
        assertTrue("$movedX", movedX in 25..32)
        assertTrue("$movedY", movedY in -32..-25)
    }

    @Test
    fun `aceleracao nao depende da taxa de quadros`() {
        fun distance(stepMs: Long): Int {
            movedX = 0
            drag(0, 200f, 0f, 304, stepMs)
            return movedX
        }
        val fast = distance(4)
        val slow = distance(16)
        assertTrue("$fast e $slow", abs(fast - slow) < fast * 0.03)
    }

    @Test
    fun `dedo rapido anda mais que dedo lento`() {
        drag(0, 200f, 0f, 2000)
        val slow = movedX
        movedX = 0
        drag(5000, 200f, 0f, 120)
        assertTrue("$slow e $movedX", movedX > slow * 1.8)
    }

    @Test
    fun `dois dedos rolam no eixo principal, com o conteudo seguindo os dedos`() {
        drag(0, 6f, 96f, 400, count = 2)
        assertEquals(listOf("scroll"), log)
        assertEquals(0, scrolledX)
        assertTrue("$scrolledY", scrolledY in 460..480)

        scrolledY = 0
        pad.invertScroll = true
        drag(2000, -96f, 6f, 400, count = 2)
        assertEquals(0, scrolledY)
        assertTrue("$scrolledX", scrolledX in -480..-460)
    }

    @Test
    fun `dedo que sobra depois da rolagem nao mexe o cursor`() {
        drag(0, 0f, 50f, 200, count = 2, lift = false)
        pad.onFingers(210, fingers(100f to 150f))
        pad.onFingers(220, fingers(150f to 150f))
        pad.onFingers(230, emptyList())
        assertEquals(listOf("scroll"), log)
    }

    @Test
    fun `com um botao da tela pressionado o touchpad so move`() {
        pad.buttonHeld = true
        tap(0)
        tap(100, count = 2)
        drag(1000, 60f, 0f, 200)
        assertEquals(listOf("move"), log)
    }
}
