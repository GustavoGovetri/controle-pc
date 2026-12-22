package com.controlepc.app

import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.unit.dp

private val Dark = darkColorScheme(
    primary = Color(0xFF7FD8C8),
    onPrimary = Color(0xFF00382F),
    primaryContainer = Color(0xFF14504A),
    onPrimaryContainer = Color(0xFFB9F2E6),
    secondary = Color(0xFFB2CCC6),
    onSecondary = Color(0xFF1D3531),
    secondaryContainer = Color(0xFF29433F),
    onSecondaryContainer = Color(0xFFCDE8E1),
    error = Color(0xFFFFB4A9),
    onError = Color(0xFF680003),
    errorContainer = Color(0xFF5C1A16),
    onErrorContainer = Color(0xFFFFDAD4),
    background = Color(0xFF0E1214),
    onBackground = Color(0xFFDFE4E6),
    surface = Color(0xFF0E1214),
    onSurface = Color(0xFFDFE4E6),
    surfaceVariant = Color(0xFF283033),
    onSurfaceVariant = Color(0xFFAAB5B9),
    surfaceContainerLowest = Color(0xFF090C0E),
    surfaceContainerLow = Color(0xFF13191B),
    surfaceContainer = Color(0xFF171E21),
    surfaceContainerHigh = Color(0xFF1F282B),
    surfaceContainerHighest = Color(0xFF283236),
    outline = Color(0xFF748186),
    outlineVariant = Color(0xFF364145),
)

private val Light = lightColorScheme(
    primary = Color(0xFF006A5F),
    onPrimary = Color.White,
    primaryContainer = Color(0xFFA5EFE1),
    onPrimaryContainer = Color(0xFF00201B),
    secondary = Color(0xFF49635E),
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFCBE8E1),
    onSecondaryContainer = Color(0xFF05201B),
    background = Color(0xFFF6F9FA),
    onBackground = Color(0xFF171D1F),
    surface = Color(0xFFF6F9FA),
    onSurface = Color(0xFF171D1F),
    surfaceVariant = Color(0xFFD9E2E5),
    onSurfaceVariant = Color(0xFF475357),
    surfaceContainerLowest = Color.White,
    surfaceContainerLow = Color(0xFFF0F4F5),
    surfaceContainer = Color(0xFFE8EEF0),
    surfaceContainerHigh = Color(0xFFDFE7EA),
    surfaceContainerHighest = Color(0xFFD5DFE2),
    outline = Color(0xFF6D7A7E),
    outlineVariant = Color(0xFFBCC8CC),
)

val TileShape = RoundedCornerShape(12.dp)

@Composable
fun AppTheme(dark: Boolean, content: @Composable () -> Unit) =
    MaterialTheme(colorScheme = if (dark) Dark else Light, content = content)

/** Preto ou branco, o que tiver mais contraste com o fundo. */
fun readableOn(background: Color): Color {
    val light = background.luminance()
    return if ((light + 0.05f) * (light + 0.05f) > 1.05f * 0.05f) Color.Black else Color.White
}
