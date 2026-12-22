package com.controlepc.app

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.json.JSONArray
import org.json.JSONObject
import java.util.Base64
import java.util.UUID

enum class ThemeChoice(val label: String) { Dark("Escuro"), Light("Claro"), System("Do celular") }

data class Settings(
    val pointerSpeed: Float = 1f,
    val scrollSpeed: Float = 1f,
    val invertScroll: Boolean = false,
    val haptics: Boolean = true,
    val keepScreenOn: Boolean = true,
    val theme: ThemeChoice = ThemeChoice.Dark,
)

/** Preferências, PCs já usados e o que serve para entrar neles, gravados no celular. */
class Store(context: Context) : PasswordKeys {
    private val prefs = context.getSharedPreferences("controlepc", Context.MODE_PRIVATE)

    /** Em um arquivo separado, que res/xml/data_extraction_rules.xml não deixa copiar para outro celular. */
    private val access = context.getSharedPreferences("acesso", Context.MODE_PRIVATE)
    private val _settings = MutableStateFlow(readSettings())
    private val _pcs = MutableStateFlow(readPcs())

    val settings: StateFlow<Settings> = _settings.asStateFlow()

    /** O usado por último vem primeiro. */
    val pcs: StateFlow<List<Pc>> = _pcs.asStateFlow()

    /** Identifica este celular na lista de aprovados de cada PC. */
    val deviceId: String = access.getString("id", null)
        ?: UUID.randomUUID().toString().also { access.edit { putString("id", it) } }

    override fun key(salt: String): ByteArray? =
        access.getString(keyName(salt), null)?.let { Base64.getDecoder().decode(it) }

    override fun saveKey(salt: String, key: ByteArray) =
        access.edit { putString(keyName(salt), Base64.getEncoder().encodeToString(key)) }

    override fun forgetKey(salt: String) = access.edit { remove(keyName(salt)) }

    private fun keyName(salt: String) = "chave $salt"

    fun update(change: (Settings) -> Settings) {
        val new = change(_settings.value)
        _settings.value = new
        prefs.edit {
            putFloat("pointerSpeed", new.pointerSpeed)
            putFloat("scrollSpeed", new.scrollSpeed)
            putBoolean("invertScroll", new.invertScroll)
            putBoolean("haptics", new.haptics)
            putBoolean("keepScreenOn", new.keepScreenOn)
            putString("theme", new.theme.name)
        }
    }

    fun remember(pc: Pc) = savePcs(listOf(pc) + _pcs.value.filterNot { it.sameAddress(pc) || it.name == pc.name })

    fun forget(pc: Pc) = savePcs(_pcs.value - pc)

    /** O PC trocou de IP: atualiza o endereço sem mudar a ordem. */
    fun updateAddress(found: Pc) = savePcs(_pcs.value.map { if (it.name == found.name) found else it })

    private fun savePcs(pcs: List<Pc>) {
        if (pcs == _pcs.value) return
        _pcs.value = pcs
        val json = JSONArray(pcs.map { JSONObject().put("name", it.name).put("host", it.host).put("port", it.port) })
        prefs.edit { putString("pcs", json.toString()) }
    }

    private fun readPcs(): List<Pc> = runCatching {
        val array = JSONArray(prefs.getString("pcs", "[]"))
        List(array.length()) {
            val pc = array.getJSONObject(it)
            Pc(pc.getString("name"), pc.getString("host"), pc.getInt("port"))
        }
    }.getOrDefault(emptyList())

    private fun readSettings(): Settings {
        val default = Settings()
        return Settings(
            pointerSpeed = prefs.getFloat("pointerSpeed", default.pointerSpeed),
            scrollSpeed = prefs.getFloat("scrollSpeed", default.scrollSpeed),
            invertScroll = prefs.getBoolean("invertScroll", default.invertScroll),
            haptics = prefs.getBoolean("haptics", default.haptics),
            keepScreenOn = prefs.getBoolean("keepScreenOn", default.keepScreenOn),
            theme = ThemeChoice.entries.find { it.name == prefs.getString("theme", null) } ?: default.theme,
        )
    }
}
