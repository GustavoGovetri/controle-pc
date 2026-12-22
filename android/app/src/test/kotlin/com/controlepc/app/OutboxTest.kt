package com.controlepc.app

import com.controlepc.app.Outbox.Next
import org.junit.Assert.assertEquals
import org.junit.Test

class OutboxTest {
    private val ms = 1_000_000L
    private val outbox = Outbox()

    private fun drain(now: Long) = generateSequence { (outbox.next(now) as? Next.Send)?.line }.toList()

    @Test
    fun `no maximo um movimento a cada 8 ms, com a soma dos deltas`() {
        outbox.motion("move", 1, 1)
        assertEquals(Next.Send(ClientMessage.motion("move", 1, 1)), outbox.next(0))
        outbox.motion("move", 2, 0)
        outbox.motion("move", 3, -5)
        assertEquals(Next.Wait(5 * ms), outbox.next(3 * ms))
        assertEquals(Next.Send(ClientMessage.motion("move", 5, -5)), outbox.next(8 * ms))
        assertEquals(Next.Empty, outbox.next(9 * ms))
    }

    @Test
    fun `rede travada vira um unico salto`() {
        repeat(1000) { outbox.motion("move", 1, -1) }
        assertEquals(listOf(ClientMessage.motion("move", 1000, -1000)), drain(0))
    }

    @Test
    fun `clique nao passa na frente do movimento nem espera por ele`() {
        outbox.motion("move", 1, 0)
        drain(0)
        outbox.motion("move", 4, 0)
        outbox.put("clique")
        outbox.motion("move", 9, 0)
        assertEquals(listOf(ClientMessage.motion("move", 4, 0), "clique"), drain(1 * ms))
        assertEquals(listOf(ClientMessage.motion("move", 9, 0)), drain(20 * ms))
    }

    @Test
    fun `movimento e rolagem nao se misturam e soma zero nao e enviada`() {
        outbox.motion("move", 1, 0)
        outbox.motion("scroll", 0, 30)
        outbox.motion("scroll", 0, 30)
        assertEquals(listOf(ClientMessage.motion("move", 1, 0)), drain(0))
        assertEquals(listOf(ClientMessage.motion("scroll", 0, 60)), drain(8 * ms))
        outbox.motion("move", 2, 0)
        outbox.motion("move", -2, 0)
        assertEquals(Next.Empty, outbox.next(30 * ms))
    }
}
