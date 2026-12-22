package com.controlepc.app

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.indication
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.PressInteraction
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.AwaitPointerEventScope
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/**
 * Botão das teclas e dos controles. Com [repeat], dispara ao encostar, espera 400 ms e repete a cada 100 ms;
 * [onPress] recebe verdadeiro só no primeiro disparo.
 */
@Composable
fun Tile(
    onPress: (first: Boolean) -> Unit,
    modifier: Modifier = Modifier,
    repeat: Boolean = false,
    color: Color = MaterialTheme.colorScheme.surfaceContainerHigh,
    contentColor: Color = MaterialTheme.colorScheme.onSurface,
    content: @Composable BoxScope.() -> Unit,
) {
    val interaction = remember { MutableInteractionSource() }
    val currentPress by rememberUpdatedState(onPress)
    val touch = if (repeat) {
        Modifier
            .indication(interaction, ripple())
            .pointerInput(Unit) { repeatWhileHeld(interaction) { currentPress(it) } }
            .semantics {
                role = Role.Button
                onClick { currentPress(true); true }
            }
    } else {
        Modifier.clickable(interaction, ripple(), role = Role.Button) { currentPress(true) }
    }
    Box(
        modifier.defaultMinSize(48.dp, 48.dp).clip(TileShape).background(color).then(touch),
        contentAlignment = Alignment.Center,
    ) {
        CompositionLocalProvider(LocalContentColor provides contentColor) { content() }
    }
}

private suspend fun androidx.compose.ui.input.pointer.PointerInputScope.repeatWhileHeld(
    interaction: MutableInteractionSource,
    fire: (first: Boolean) -> Unit,
) = awaitEachGesture {
    val down = awaitFirstDown()
    val press = PressInteraction.Press(down.position)
    interaction.tryEmit(press)
    try {
        // Um instante para saber se o dedo quer rolar a lista em vez de apertar.
        var lifted = false
        val decided = withTimeoutOrNull(80) {
            lifted = waitForUpOrCancellation() != null
            true
        }
        if (decided == null || lifted) fire(true)
        if (decided == null) {
            var wait = 400L
            while (withTimeoutOrNull(wait) { awaitRelease(down.id); true } == null) {
                fire(false)
                wait = 100
            }
        }
    } finally {
        interaction.tryEmit(PressInteraction.Release(press))
    }
}

/** Espera o dedo sair, consumindo o movimento para a lista não rolar enquanto o botão repete. */
suspend fun AwaitPointerEventScope.awaitRelease(id: PointerId) {
    while (true) {
        val change = awaitPointerEvent().changes.find { it.id == id } ?: return
        if (!change.pressed) return
        change.consume()
    }
}

@Composable
fun TileLabel(label: String, hint: String? = null) {
    Column(Modifier.padding(horizontal = 6.dp, vertical = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Text(
            label,
            style = MaterialTheme.typography.labelLarge,
            textAlign = TextAlign.Center,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
        if (hint != null) {
            Text(
                hint,
                style = MaterialTheme.typography.labelSmall,
                color = LocalContentColor.current.copy(alpha = 0.72f),
                textAlign = TextAlign.Center,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis,
            )
        }
    }
}

@Composable
fun ConfirmDialog(question: String, action: String, onConfirm: () -> Unit, onDismiss: () -> Unit) = AlertDialog(
    onDismissRequest = onDismiss,
    text = { Text(question, style = MaterialTheme.typography.bodyLarge) },
    confirmButton = {
        TextButton({
            onDismiss()
            onConfirm()
        }) { Text(action) }
    },
    dismissButton = { TextButton(onDismiss) { Text("Cancelar") } },
)
