package com.controlepc.app

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class AddressTest {
    @Test
    fun `ip digitado`() {
        assertEquals(Pc("192.168.0.10", "192.168.0.10", 9600), parseAddress(" 192.168.0.10 "))
        assertEquals(Pc("192.168.0.10", "192.168.0.10", 9700), parseAddress("192.168.0.10:9700"))
        assertEquals(Pc("192.168.0.10", "192.168.0.10", 9600), parseAddress("192.168.000.010"))
        assertEquals(Pc("pc-sala.local", "pc-sala.local", 9600), parseAddress("pc-sala.local"))
    }

    @Test
    fun `endereco errado e recusado`() {
        val wrong = listOf(
            "", " ", ":", "192.168.0", "192.168.0.256", "192.168.0.10.5", "192.168.0.10:", "192.168.0.10:0",
            "192.168.0.10:70000", "192.168.0.10:abc", "192.168..10", "192 168 0 10", "-pc", "99999999999.1.1.1",
        )
        for (text in wrong) assertNull(text, parseAddress(text))
    }

    @Test
    fun `reconhece endereco do tailscale`() {
        for (host in listOf("100.64.0.1", "100.100.1.2", "100.127.255.254", "pc-sala.exemplo.ts.net")) {
            assertTrue(host, Pc("PC", host).viaTailscale)
        }
        for (host in listOf("192.168.0.10", "100.63.0.1", "100.128.0.1", "10.100.64.1", "100.64", "pc-sala")) {
            assertFalse(host, Pc("PC", host).viaTailscale)
        }
    }

    @Test
    fun `mesmo pc fica guardado pela rede de casa e pelo tailscale`() {
        val home = Pc("PC-SALA", "192.168.0.10")
        val tailscale = Pc("PC-SALA", "100.100.1.2")
        val other = Pc("PC-QUARTO", "192.168.0.20")
        assertEquals(listOf(tailscale, home, other), tailscale.rememberedIn(listOf(home, other)))
        assertEquals(listOf(home, tailscale), home.rememberedIn(listOf(tailscale, home)))

        // O roteador deu outro IP: muda só o da rede de casa.
        val moved = Pc("PC-SALA", "192.168.0.11")
        assertEquals(home, moved.outdatedIn(listOf(tailscale, home)))
        assertEquals(listOf(tailscale, moved), moved.updatedIn(listOf(tailscale, home)))
        assertEquals(listOf(moved, tailscale), moved.rememberedIn(listOf(tailscale, home)))
        assertNull(moved.outdatedIn(listOf(tailscale)))
    }

    @Test
    fun `qr code do servidor`() {
        fun read(link: String) = parsePairingLink(link)?.pc
        assertEquals(Pc("PC-SALA", "192.168.0.10", 9600), read("controlepc://192.168.0.10:9600?name=PC-SALA"))
        assertEquals(Pc("PC da Júlia", "10.0.0.2", 9601), read("CONTROLEPC://10.0.0.2:9601/?x=1&name=PC%20da%20J%C3%BAlia"))
        assertEquals(Pc("A+B", "10.0.0.2", 9600), read("controlepc://10.0.0.2?name=A%2BB"))
        assertEquals(Pc("10.0.0.2", "10.0.0.2", 9600), read("controlepc://10.0.0.2"))
        assertEquals(Pc("50%", "10.0.0.2", 9600), read("controlepc://10.0.0.2?name=50%"))
    }

    @Test
    fun `senha no qr code`() {
        fun password(query: String) = parsePairingLink("controlepc://10.0.0.2:9600$query")!!.password
        assertEquals("k7m2xq9p", password("?name=PC-SALA&senha=k7m2xq9p"))
        assertEquals("k7m2xq9p", password("?senha=k7m2xq9p&name=PC-SALA"))
        assertEquals("maçã-2026", password("?name=PC&senha=ma%C3%A7%C3%A3-2026"))
        assertEquals("a&b=c#d+e f%?/😀", password("?name=PC&senha=a%26b%3Dc%23d%2Be%20f%25%3F%2F%F0%9F%98%80"))
        for (query in listOf("", "?name=PC", "?name=PC&senha=", "?name=senha=x")) assertNull(query, password(query))
    }

    @Test
    fun `senha do qr code nao aparece em textos`() {
        val pairing = parsePairingLink("controlepc://10.0.0.2?senha=k7m2xq9p")!!
        assertEquals(Pc("10.0.0.2", "10.0.0.2", 9600), pairing.pc)
        assertFalse("k7m2xq9p" in "$pairing ${pairing.pc}")
    }

    @Test
    fun `qr code de outra coisa e recusado`() {
        for (text in listOf("", "https://exemplo.com", "192.168.0.10", "controlepc://", "controlepc://?name=x")) {
            assertNull(text, parsePairingLink(text))
        }
    }
}
