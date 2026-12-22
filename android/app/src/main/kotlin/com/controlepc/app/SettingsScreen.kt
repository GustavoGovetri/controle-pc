package com.controlepc.app

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Slider
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import java.util.Locale

private val gestures = listOf(
    "Arrastar com 1 dedo" to "move o cursor",
    "Toque" to "clique; dois toques rápidos, clique duplo",
    "Tocar e logo arrastar" to "arrasta com o botão pressionado",
    "Toque com 2 dedos" to "botão direito",
    "Arrastar com 2 dedos" to "rola a página",
    "Toque com 3 dedos" to "botão do meio",
)

@Composable
fun SettingsScreen(model: AppViewModel, pc: Pc, modifier: Modifier = Modifier) {
    val settings by model.store.settings.collectAsStateWithLifecycle()
    val update = model.store::update
    Column(
        modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 8.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Column(Modifier.widthIn(max = 560.dp)) {
            SpeedSlider("Velocidade do cursor", settings.pointerSpeed) { v -> update { it.copy(pointerSpeed = v) } }
            SpeedSlider("Velocidade da rolagem", settings.scrollSpeed) { v -> update { it.copy(scrollSpeed = v) } }
            Toggle("Inverter a rolagem", settings.invertScroll) { v -> update { it.copy(invertScroll = v) } }
            Toggle("Vibrar ao tocar", settings.haptics) { v -> update { it.copy(haptics = v) } }
            Toggle("Manter a tela ligada", settings.keepScreenOn) { v -> update { it.copy(keepScreenOn = v) } }

            Text("Cores", Modifier.padding(top = 12.dp, bottom = 8.dp), style = MaterialTheme.typography.bodyLarge)
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                ThemeChoice.entries.forEachIndexed { index, choice ->
                    SegmentedButton(
                        selected = settings.theme == choice,
                        onClick = { update { it.copy(theme = choice) } },
                        shape = SegmentedButtonDefaults.itemShape(index, ThemeChoice.entries.size),
                        modifier = Modifier.heightIn(min = 48.dp),
                    ) { Text(choice.label) }
                }
            }

            SectionTitle("Gestos no touchpad", Modifier.padding(top = 16.dp, bottom = 4.dp))
            gestures.forEach { (gesture, effect) ->
                Column(Modifier.padding(vertical = 5.dp)) {
                    Text(gesture, style = MaterialTheme.typography.bodyLarge)
                    Text(
                        effect,
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
            Text(
                "Conectado a ${pc.name}, em ${pc.host}:${pc.port}",
                Modifier.padding(vertical = 20.dp),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Composable
private fun SpeedSlider(label: String, value: Float, onChange: (Float) -> Unit) = Column(Modifier.padding(top = 8.dp)) {
    Row(horizontalArrangement = Arrangement.SpaceBetween, modifier = Modifier.fillMaxWidth()) {
        Text(label, style = MaterialTheme.typography.bodyLarge)
        Text("%.1f×".format(Locale.ROOT, value).replace('.', ','), color = MaterialTheme.colorScheme.primary)
    }
    Slider(value, onChange, Modifier.heightIn(min = 48.dp).semantics { contentDescription = label }, valueRange = 0.3f..3f)
}

@Composable
private fun Toggle(label: String, checked: Boolean, onChange: (Boolean) -> Unit) = Row(
    Modifier
        .fillMaxWidth()
        .heightIn(min = 56.dp)
        .toggleable(checked, role = Role.Switch, onValueChange = onChange),
    verticalAlignment = Alignment.CenterVertically,
) {
    Text(label, Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
    Switch(checked, onCheckedChange = null)
}
