package com.controlepc.app

import android.content.res.Configuration
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Apps
import androidx.compose.material.icons.rounded.Mouse
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.SwapHoriz
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationRail
import androidx.compose.material3.NavigationRailItem
import androidx.compose.material3.ShortNavigationBar
import androidx.compose.material3.ShortNavigationBarItem
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle

private enum class Tab(val label: String, val icon: ImageVector) {
    Pad("Touchpad", Icons.Rounded.Mouse),
    Controls("Controles", Icons.Rounded.Apps),
    Settings("Ajustes", Icons.Rounded.Settings),
}

@Composable
fun MainScreen(model: AppViewModel, pc: Pc, online: Boolean) {
    var tab by rememberSaveable { mutableStateOf(Tab.Pad) }
    val landscape = LocalConfiguration.current.orientation == Configuration.ORIENTATION_LANDSCAPE
    val typing = isKeyboardVisible()

    val settings by model.store.settings.collectAsStateWithLifecycle()
    KeepScreenOn(settings.keepScreenOn)

    val status = @Composable { StatusBar(pc, online, compact = landscape && typing, model::switchPc) }
    val content = @Composable { modifier: Modifier ->
        when (tab) {
            Tab.Pad -> PadScreen(model, Keys.of(pc.os), landscape, modifier)
            Tab.Controls -> ControlsScreen(model, modifier)
            Tab.Settings -> SettingsScreen(model, pc, modifier)
        }
    }
    if (landscape) {
        Row(Modifier.fillMaxSize()) {
            // Com o teclado aberto sobra pouca altura; as abas voltam quando ele fecha.
            if (!typing) {
                NavigationRail(containerColor = Color.Transparent, windowInsets = WindowInsets(0)) {
                    Tab.entries.forEach {
                        NavigationRailItem(tab == it, { tab = it }, { Icon(it.icon, null) }, label = { Text(it.label) })
                    }
                }
            }
            Column(Modifier.weight(1f)) {
                status()
                content(Modifier.weight(1f))
            }
        }
    } else {
        Column(Modifier.fillMaxSize()) {
            status()
            content(Modifier.weight(1f))
            if (!typing) {
                ShortNavigationBar(containerColor = Color.Transparent, windowInsets = WindowInsets(0)) {
                    Tab.entries.forEach {
                        ShortNavigationBarItem(tab == it, { tab = it }, { Icon(it.icon, null) }, { Text(it.label) })
                    }
                }
            }
        }
    }
}

@Composable
private fun StatusBar(pc: Pc, online: Boolean, compact: Boolean, onSwitch: () -> Unit) = Row(
    Modifier.fillMaxWidth().height(if (compact) 24.dp else 48.dp).padding(start = 16.dp, end = 4.dp),
    horizontalArrangement = Arrangement.spacedBy(10.dp),
    verticalAlignment = Alignment.CenterVertically,
) {
    StatusDot(if (online) Color(0xFF3FBF7F) else Color(0xFFE5A03A))
    Text(
        if (online) pc.name else "Reconectando a ${pc.name}…",
        Modifier.weight(1f).semantics { liveRegion = LiveRegionMode.Polite },
        style = MaterialTheme.typography.titleSmall,
        maxLines = 1,
        overflow = TextOverflow.Ellipsis,
    )
    if (!compact) {
        IconButton(onSwitch, Modifier.size(48.dp)) { Icon(Icons.Rounded.SwapHoriz, "Desconectar e trocar de PC") }
    }
}

@Composable
fun KeepScreenOn(on: Boolean) {
    val view = LocalView.current
    DisposableEffect(on) {
        view.keepScreenOn = on
        onDispose { view.keepScreenOn = false }
    }
}

@Composable
fun isKeyboardVisible(): Boolean {
    val ime = WindowInsets.ime
    val density = LocalDensity.current
    val visible by remember(ime, density) { derivedStateOf { ime.getBottom(density) > 0 } }
    return visible
}
