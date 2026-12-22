package com.controlepc.app

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.HapticFeedbackConstants
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import kotlinx.coroutines.flow.collectLatest

class MainActivity : ComponentActivity() {
    private val model: AppViewModel by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        // Com estado salvo, o intent é o mesmo da abertura anterior e já foi atendido.
        model.start(intent.dataString.takeIf { savedInstanceState == null })
        setContent {
            val settings by model.store.settings.collectAsStateWithLifecycle()
            val dark = when (settings.theme) {
                ThemeChoice.Dark -> true
                ThemeChoice.Light -> false
                ThemeChoice.System -> isSystemInDarkTheme()
            }
            LaunchedEffect(dark) {
                val bars = SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT) { dark }
                enableEdgeToEdge(bars, bars)
            }
            AppTheme(dark) { App(model) }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        intent.dataString?.let(model::openPairingLink)
    }

    override fun onStart() {
        super.onStart()
        model.onForeground()
    }

    override fun onStop() {
        super.onStop()
        if (!isChangingConfigurations) model.onBackground()
    }
}

@Composable
private fun App(model: AppViewModel) {
    val state by model.link.state.collectAsStateWithLifecycle()
    val snackbar = remember { SnackbarHostState() }
    val view = LocalView.current
    LaunchedEffect(Unit) { model.notices.collectLatest { snackbar.showSnackbar(it) } }
    LaunchedEffect(view) {
        model.ticks.collect { view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP) }
    }

    Surface(Modifier.fillMaxSize()) {
        // safeDrawing inclui o teclado do celular.
        Box(Modifier.windowInsetsPadding(WindowInsets.safeDrawing)) {
            val pc = when (val now = state) {
                is LinkState.Online -> now.pc
                is LinkState.Retrying -> now.pc
                else -> null
            }
            // Uma chamada só para os dois casos: uma queda da conexão não fecha o teclado nem troca de aba.
            if (pc != null) MainScreen(model, pc, online = state is LinkState.Online) else ConnectScreen(model, state)
            // No alto, para não cobrir os botões do mouse e as teclas.
            SnackbarHost(snackbar, Modifier.align(Alignment.TopCenter).padding(top = 48.dp))
        }
    }
}
