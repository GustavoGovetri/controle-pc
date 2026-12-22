package com.controlepc.app

import org.junit.Assert.assertEquals
import org.junit.Test
import java.util.Base64

class PasswordTest {
    /** Os exemplos da tabela do PROTOCOLO.md, conferidos também nos testes do servidor. */
    private fun check(password: String, key: String, proof: String) {
        val salt = Base64.getDecoder().decode("AAECAwQFBgcICQoLDA0ODw==")
        val nonce = Base64.getDecoder().decode("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=")
        val derived = deriveKey(password, salt, 100_000)
        assertEquals(key, Base64.getEncoder().encodeToString(derived))
        assertEquals(proof, proof(derived, nonce, "3f2b8c1e-0d4a-4b7e-9a55-1c2d3e4f5a6b"))
    }

    @Test
    fun `senha comum`() = check(
        "k7m2xq9p",
        key = "ZCBbmtqL8CTRwRNy5+W3ngpfsxFREBYTWk+EdU7LBCQ=",
        proof = "WfX2pjpE+J6dUvZOSGgELu3KIAFKkGs74a2g+zXApGM=",
    )

    @Test
    fun `senha com acentos`() = check(
        "maçã-2026",
        key = "qv+HpNpTagn0myj9gbh2NwUfxqAc4d2QDn/Z8zqRITk=",
        proof = "naljHACr5+walO4eyXa2F/ixNuHNnNO+Y1Mm8jU3MFs=",
    )
}
