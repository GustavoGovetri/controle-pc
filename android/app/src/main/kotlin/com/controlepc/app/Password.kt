package com.controlepc.app

import java.util.Base64
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

// As contas da entrada, como em PROTOCOLO.md. A senha nunca é guardada nem passa pela rede.

const val MIN_PASSWORD = 6
/** Um servidor falso pediria poucas iterações, para descobrir a senha mais rápido a partir da prova. */
const val MIN_ITERATIONS = 10_000
const val MAX_ITERATIONS = 1_000_000

/** Chaves já calculadas, cada uma pelo `salt`: Windows e Linux podem dividir o mesmo computador e o mesmo IP. */
interface PasswordKeys {
    fun key(salt: String): ByteArray?
    fun saveKey(salt: String, key: ByteArray)
    fun forgetKey(salt: String)
}

/**
 * PBKDF2-HMAC-SHA256 com um único bloco de 32 bytes. Feito em cima do HMAC porque em PBEKeySpec o que acontece com os
 * acentos da senha depende do provedor. Demora: não é para a thread principal.
 */
fun deriveKey(password: String, salt: ByteArray, iterations: Int): ByteArray {
    val mac = hmac(password.toByteArray())
    mac.update(salt)
    var block = mac.doFinal(byteArrayOf(0, 0, 0, 1))
    val key = block.copyOf()
    repeat(iterations - 1) {
        block = mac.doFinal(block)
        for (i in key.indices) key[i] = (key[i].toInt() xor block[i].toInt()).toByte()
    }
    return key
}

/** A resposta ao desafio do servidor, em base64. */
fun proof(key: ByteArray, nonce: ByteArray, deviceId: String): String {
    val mac = hmac(key)
    mac.update(nonce)
    return Base64.getEncoder().encodeToString(mac.doFinal(deviceId.toByteArray()))
}

private fun hmac(key: ByteArray) = Mac.getInstance("HmacSHA256").apply { init(SecretKeySpec(key, "HmacSHA256")) }
