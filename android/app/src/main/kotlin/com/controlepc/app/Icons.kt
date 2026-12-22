package com.controlepc.app

import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.InsertDriveFile
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.automirrored.rounded.Logout
import androidx.compose.material.icons.automirrored.rounded.Redo
import androidx.compose.material.icons.automirrored.rounded.Undo
import androidx.compose.material.icons.automirrored.rounded.VolumeDown
import androidx.compose.material.icons.automirrored.rounded.VolumeOff
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Apps
import androidx.compose.material.icons.rounded.Bedtime
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.ContentCut
import androidx.compose.material.icons.rounded.ContentPaste
import androidx.compose.material.icons.rounded.FastForward
import androidx.compose.material.icons.rounded.FastRewind
import androidx.compose.material.icons.rounded.Folder
import androidx.compose.material.icons.rounded.Fullscreen
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.Keyboard
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.MicOff
import androidx.compose.material.icons.rounded.Monitor
import androidx.compose.material.icons.rounded.Mouse
import androidx.compose.material.icons.rounded.MusicNote
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PhotoCamera
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.PowerSettingsNew
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.RestartAlt
import androidx.compose.material.icons.rounded.Save
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.SkipNext
import androidx.compose.material.icons.rounded.SkipPrevious
import androidx.compose.material.icons.rounded.Slideshow
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material.icons.rounded.Tv
import androidx.compose.material.icons.rounded.Window
import androidx.compose.ui.graphics.vector.ImageVector

/** Ícones do PROTOCOLO.md. Nulo para um nome desconhecido. */
fun protocolIcon(name: String?): ImageVector? = when (name) {
    "music" -> Icons.Rounded.MusicNote
    "play" -> Icons.Rounded.PlayArrow
    "pause" -> Icons.Rounded.Pause
    "stop" -> Icons.Rounded.Stop
    "next" -> Icons.Rounded.SkipNext
    "previous" -> Icons.Rounded.SkipPrevious
    "forward" -> Icons.Rounded.FastForward
    "rewind" -> Icons.Rounded.FastRewind
    "volume_up" -> Icons.AutoMirrored.Rounded.VolumeUp
    "volume_down" -> Icons.AutoMirrored.Rounded.VolumeDown
    "volume_mute" -> Icons.AutoMirrored.Rounded.VolumeOff
    "power" -> Icons.Rounded.PowerSettingsNew
    "restart" -> Icons.Rounded.RestartAlt
    "sleep" -> Icons.Rounded.Bedtime
    "lock" -> Icons.Rounded.Lock
    "logout" -> Icons.AutoMirrored.Rounded.Logout
    "display" -> Icons.Rounded.Monitor
    "keyboard" -> Icons.Rounded.Keyboard
    "mouse" -> Icons.Rounded.Mouse
    "up" -> Icons.Rounded.KeyboardArrowUp
    "down" -> Icons.Rounded.KeyboardArrowDown
    "left" -> Icons.AutoMirrored.Rounded.KeyboardArrowLeft
    "right" -> Icons.AutoMirrored.Rounded.KeyboardArrowRight
    "home" -> Icons.Rounded.Home
    "back" -> Icons.AutoMirrored.Rounded.ArrowBack
    "refresh" -> Icons.Rounded.Refresh
    "search" -> Icons.Rounded.Search
    "add" -> Icons.Rounded.Add
    "close" -> Icons.Rounded.Close
    "check" -> Icons.Rounded.Check
    "folder" -> Icons.Rounded.Folder
    "file" -> Icons.AutoMirrored.Rounded.InsertDriveFile
    "web" -> Icons.Rounded.Language
    "slideshow" -> Icons.Rounded.Slideshow
    "fullscreen" -> Icons.Rounded.Fullscreen
    "tv" -> Icons.Rounded.Tv
    "game" -> Icons.Rounded.SportsEsports
    "camera" -> Icons.Rounded.PhotoCamera
    "mic" -> Icons.Rounded.Mic
    "mic_off" -> Icons.Rounded.MicOff
    "settings" -> Icons.Rounded.Settings
    "star" -> Icons.Rounded.Star
    "copy" -> Icons.Rounded.ContentCopy
    "paste" -> Icons.Rounded.ContentPaste
    "cut" -> Icons.Rounded.ContentCut
    "undo" -> Icons.AutoMirrored.Rounded.Undo
    "redo" -> Icons.AutoMirrored.Rounded.Redo
    "save" -> Icons.Rounded.Save
    "window" -> Icons.Rounded.Window
    "apps" -> Icons.Rounded.Apps
    else -> null
}
